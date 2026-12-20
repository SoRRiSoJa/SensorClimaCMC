-- =====================================================================================
-- Sensor Clima CMC — Script de banco de dados (PostgreSQL 18+; validado no 19)
-- Arquivo: database/Tabelas_novo.sql   (evolução de database/legacy/Tabelas.sql)
--
-- * IDEMPOTENTE: pode ser executado várias vezes; também atualiza um banco criado pelo
--   script original (Tabelas.sql), preservando os dados.
-- * Executado automaticamente:
--     1) pelo container postgres na primeira subida (/docker-entrypoint-initdb.d);
--     2) pelo DatabaseMigrator da API/Worker (embedded resource V0001__Tabelas_novo.sql).
-- * Convenção de nomes mantida do script original: identificadores PascalCase entre aspas.
-- * Datas sempre em UTC (TIMESTAMPTZ).
-- =====================================================================================

SET client_min_messages = WARNING;

-- =====================================================================================
-- 1. CATÁLOGO DE TIPOS DE LEITURA (espelha o campo "type" do firmware RemoteSensor)
-- =====================================================================================
CREATE TABLE IF NOT EXISTS "ReadingTypes" (
    "Id"          INTEGER       PRIMARY KEY,
    "Code"        VARCHAR(30)   NOT NULL,
    "Name"        VARCHAR(60)   NOT NULL,
    "Unit"        VARCHAR(10)   NOT NULL,
    "Decimals"    INTEGER       NOT NULL DEFAULT 1,
    "ScaleMin"    NUMERIC(18,4) NOT NULL,      -- faixa do mostrador (gauge)
    "ScaleMax"    NUMERIC(18,4) NOT NULL,
    "WarningLow"  NUMERIC(18,4) NULL,          -- abaixo disso: atenção
    "WarningHigh" NUMERIC(18,4) NULL,          -- acima disso: atenção
    CONSTRAINT "UQ_ReadingTypes_Code" UNIQUE ("Code"),
    CONSTRAINT "CK_ReadingTypes_Scale" CHECK ("ScaleMax" > "ScaleMin")
);

INSERT INTO "ReadingTypes" ("Id", "Code", "Name", "Unit", "Decimals", "ScaleMin", "ScaleMax", "WarningLow", "WarningHigh") VALUES
    (1, 'TEMPERATURE', 'Temperatura',      '°C',  1,  -10,   50,   15,   30),
    (2, 'HUMIDITY',    'Umidade relativa', '%',   0,    0,  100,   30,   70),
    (3, 'PRESSURE',    'Pressão',          'hPa', 1,  900, 1060, NULL, NULL),
    (4, 'ALTITUDE',    'Altitude',         'm',   0, -100, 1500, NULL, NULL),
    (6, 'ECO2',        'eCO2',             'ppm', 0,  400, 2500, NULL, 1000),
    (7, 'ETVOC',       'eTVOC',            'ppb', 0,    0, 1200, NULL,  220)
ON CONFLICT ("Id") DO UPDATE SET
    "Code"        = EXCLUDED."Code",
    "Name"        = EXCLUDED."Name",
    "Unit"        = EXCLUDED."Unit",
    "Decimals"    = EXCLUDED."Decimals",
    "ScaleMin"    = EXCLUDED."ScaleMin",
    "ScaleMax"    = EXCLUDED."ScaleMax",
    "WarningLow"  = EXCLUDED."WarningLow",
    "WarningHigh" = EXCLUDED."WarningHigh";

-- =====================================================================================
-- 2. SENSORS — um registro por "Description" publicado pelo ESP32 (ex.: "BME280 - ESCRITORIO")
-- =====================================================================================
CREATE TABLE IF NOT EXISTS "Sensors" (
    "Id"        UUID         DEFAULT uuidv7() PRIMARY KEY,
    "Name"      VARCHAR(200) NOT NULL,
    "CreatedAt" TIMESTAMPTZ  NOT NULL DEFAULT now()
);

-- Colunas novas (ADD IF NOT EXISTS → também atualiza bancos do script antigo)
ALTER TABLE "Sensors" ADD COLUMN IF NOT EXISTS "Model"         VARCHAR(50)  NULL;   -- BME280 | HDC1080 | CCS811
ALTER TABLE "Sensors" ADD COLUMN IF NOT EXISTS "Location"      VARCHAR(100) NULL;   -- ESCRITORIO
ALTER TABLE "Sensors" ADD COLUMN IF NOT EXISTS "DeviceId"      VARCHAR(100) NULL;   -- ESP32_001 (futuro)
ALTER TABLE "Sensors" ADD COLUMN IF NOT EXISTS "IsActive"      BOOLEAN      NOT NULL DEFAULT TRUE;
ALTER TABLE "Sensors" ADD COLUMN IF NOT EXISTS "UpdatedAt"     TIMESTAMPTZ  NULL;
ALTER TABLE "Sensors" ADD COLUMN IF NOT EXISTS "LastReadingAt" TIMESTAMPTZ  NULL;

-- Upgrade do script antigo: TIMESTAMP (sem fuso) → TIMESTAMPTZ (assumindo UTC), NOT NULL e uuidv7
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.columns
               WHERE table_schema = current_schema() AND table_name = 'Sensors'
                 AND column_name = 'CreatedAt' AND data_type = 'timestamp without time zone') THEN
        ALTER TABLE "Sensors" ALTER COLUMN "CreatedAt" TYPE TIMESTAMPTZ USING "CreatedAt" AT TIME ZONE 'UTC';
    END IF;
END $$;
UPDATE "Sensors" SET "CreatedAt" = now() WHERE "CreatedAt" IS NULL;
ALTER TABLE "Sensors" ALTER COLUMN "CreatedAt" SET DEFAULT now();
ALTER TABLE "Sensors" ALTER COLUMN "CreatedAt" SET NOT NULL;
ALTER TABLE "Sensors" ALTER COLUMN "Id" SET DEFAULT uuidv7();

-- Índices antigos substituídos pelo índice único case-insensitive
DROP INDEX IF EXISTS "IX_Sensors_Name";
DROP INDEX IF EXISTS "IX_Sensors_Name_CreatedAt";
DROP INDEX IF EXISTS "IX_Sensors_Name_Lower";
CREATE UNIQUE INDEX IF NOT EXISTS "UX_Sensors_Name_Lower" ON "Sensors" (LOWER("Name"));

-- =====================================================================================
-- 3. INBOX — toda mensagem recebida do RabbitMQ é gravada aqui ANTES do ack (idempotência)
--    Status: 0 = Pending | 1 = Processed | 2 = Failed (erro de validação, sem retry) | 3 = DeadLetter
-- =====================================================================================
CREATE TABLE IF NOT EXISTS "InboxMessages" (
    "Id"            UUID         DEFAULT uuidv7() PRIMARY KEY,
    "MessageId"     VARCHAR(200) NOT NULL,
    "Source"        VARCHAR(200) NOT NULL,           -- fila de origem
    "Topic"         VARCHAR(300) NOT NULL,           -- routing key / tópico MQTT
    "Payload"       TEXT         NOT NULL,           -- payload cru (pode ser JSON inválido)
    "Status"        INTEGER      NOT NULL DEFAULT 0,
    "Attempts"      INTEGER      NOT NULL DEFAULT 0,
    "LastError"     TEXT         NULL,
    "ReceivedAt"    TIMESTAMPTZ  NOT NULL DEFAULT now(),
    "NextAttemptAt" TIMESTAMPTZ  NOT NULL DEFAULT now(),
    "ProcessedAt"   TIMESTAMPTZ  NULL,
    CONSTRAINT "UQ_InboxMessages_MessageId" UNIQUE ("MessageId"),
    CONSTRAINT "CK_InboxMessages_Status" CHECK ("Status" IN (0, 1, 2, 3))
);

CREATE INDEX IF NOT EXISTS "IX_InboxMessages_Pending"
    ON "InboxMessages" ("NextAttemptAt", "ReceivedAt") WHERE "Status" = 0;
CREATE INDEX IF NOT EXISTS "IX_InboxMessages_Status_ReceivedAt"
    ON "InboxMessages" ("Status", "ReceivedAt" DESC);

-- =====================================================================================
-- 4. READINGS — série temporal das leituras
-- =====================================================================================
CREATE TABLE IF NOT EXISTS "Readings" (
    "Id"           UUID          DEFAULT uuidv7() PRIMARY KEY,
    "SensorId"     UUID          NOT NULL,
    "Description"  VARCHAR(500)  NOT NULL,
    "Type"         INTEGER       NOT NULL,
    "Value"        NUMERIC(18,4) NOT NULL,
    "RegisterDate" TIMESTAMPTZ   NOT NULL DEFAULT now(),
    CONSTRAINT "FK_Readings_Sensors_SensorId"
        FOREIGN KEY ("SensorId") REFERENCES "Sensors"("Id") ON DELETE CASCADE
);

ALTER TABLE "Readings" ADD COLUMN IF NOT EXISTS "RawValue"       NUMERIC(18,4) NULL;  -- valor original (ex.: pressão em Pa)
ALTER TABLE "Readings" ADD COLUMN IF NOT EXISTS "InboxMessageId" UUID          NULL;  -- rastreabilidade

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.columns
               WHERE table_schema = current_schema() AND table_name = 'Readings'
                 AND column_name = 'RegisterDate' AND data_type = 'timestamp without time zone') THEN
        ALTER TABLE "Readings" ALTER COLUMN "RegisterDate" TYPE TIMESTAMPTZ USING "RegisterDate" AT TIME ZONE 'UTC';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_Readings_ReadingTypes_Type') THEN
        -- NOT VALID: não bloqueia bancos antigos com tipos desconhecidos; novas linhas são validadas
        ALTER TABLE "Readings" ADD CONSTRAINT "FK_Readings_ReadingTypes_Type"
            FOREIGN KEY ("Type") REFERENCES "ReadingTypes"("Id") NOT VALID;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_Readings_InboxMessages_InboxMessageId') THEN
        ALTER TABLE "Readings" ADD CONSTRAINT "FK_Readings_InboxMessages_InboxMessageId"
            FOREIGN KEY ("InboxMessageId") REFERENCES "InboxMessages"("Id") ON DELETE SET NULL;
    END IF;
END $$;
UPDATE "Readings" SET "RegisterDate" = now() WHERE "RegisterDate" IS NULL;
ALTER TABLE "Readings" ALTER COLUMN "RegisterDate" SET DEFAULT now();
ALTER TABLE "Readings" ALTER COLUMN "RegisterDate" SET NOT NULL;
ALTER TABLE "Readings" ALTER COLUMN "Id" SET DEFAULT uuidv7();

-- Índices: remove redundantes do script antigo
DROP INDEX IF EXISTS "IX_Readings_SensorId";       -- coberto pelos compostos abaixo
DROP INDEX IF EXISTS "IX_Readings_Type";           -- baixa seletividade (6 valores)
DROP INDEX IF EXISTS "IX_Readings_RegisterDate";   -- substituído por BRIN

-- Histórico de um sensor (todas as grandezas) por data
CREATE INDEX IF NOT EXISTS "IX_Readings_SensorId_RegisterDate"
    ON "Readings" ("SensorId", "RegisterDate" DESC);
-- Painel / séries: última leitura e série por sensor + tipo
CREATE INDEX IF NOT EXISTS "IX_Readings_SensorId_Type_RegisterDate"
    ON "Readings" ("SensorId", "Type", "RegisterDate" DESC) INCLUDE ("Value");
-- Varreduras por período em tabela append-only: BRIN é ordens de grandeza menor que B-tree
CREATE INDEX IF NOT EXISTS "BRIN_Readings_RegisterDate"
    ON "Readings" USING BRIN ("RegisterDate") WITH (pages_per_range = 32);
-- Idempotência no nível do banco: uma mensagem da inbox gera no máximo uma leitura
CREATE UNIQUE INDEX IF NOT EXISTS "UX_Readings_InboxMessageId"
    ON "Readings" ("InboxMessageId") WHERE "InboxMessageId" IS NOT NULL;

-- =====================================================================================
-- 5. OUTBOX — eventos de integração gravados na mesma transação da leitura
--    Status: 0 = Pending | 1 = Processed | 2 = DeadLetter
-- =====================================================================================
CREATE TABLE IF NOT EXISTS "OutboxMessages" (
    "Id"            UUID         DEFAULT uuidv7() PRIMARY KEY,
    "Type"          VARCHAR(200) NOT NULL,           -- ex.: reading.registered
    "RoutingKey"    VARCHAR(200) NOT NULL,
    "Payload"       JSONB        NOT NULL,
    "Status"        INTEGER      NOT NULL DEFAULT 0,
    "Attempts"      INTEGER      NOT NULL DEFAULT 0,
    "LastError"     TEXT         NULL,
    "OccurredAt"    TIMESTAMPTZ  NOT NULL DEFAULT now(),
    "NextAttemptAt" TIMESTAMPTZ  NOT NULL DEFAULT now(),
    "ProcessedAt"   TIMESTAMPTZ  NULL,
    CONSTRAINT "CK_OutboxMessages_Status" CHECK ("Status" IN (0, 1, 2))
);

CREATE INDEX IF NOT EXISTS "IX_OutboxMessages_Pending"
    ON "OutboxMessages" ("NextAttemptAt", "OccurredAt") WHERE "Status" = 0;
CREATE INDEX IF NOT EXISTS "IX_OutboxMessages_Status_OccurredAt"
    ON "OutboxMessages" ("Status", "OccurredAt" DESC);

-- =====================================================================================
-- 6. VIEW — última leitura de cada sensor/tipo (usa o índice via LATERAL; não varre a tabela)
-- =====================================================================================
CREATE OR REPLACE VIEW "vw_LatestReadings" AS
SELECT
    s."Id"            AS "SensorId",
    s."Name"          AS "SensorName",
    s."Model"         AS "SensorModel",
    s."Location"      AS "SensorLocation",
    t."Id"            AS "Type",
    t."Name"          AS "TypeName",
    t."Unit"          AS "Unit",
    r."Id"            AS "ReadingId",
    r."Value"         AS "Value",
    r."RegisterDate"  AS "RegisterDate"
FROM "Sensors" s
CROSS JOIN "ReadingTypes" t
CROSS JOIN LATERAL (
    SELECT x."Id", x."Value", x."RegisterDate"
    FROM "Readings" x
    WHERE x."SensorId" = s."Id" AND x."Type" = t."Id"
    ORDER BY x."RegisterDate" DESC
    LIMIT 1
) r;

-- =====================================================================================
-- 7. VERIFICAÇÃO (somente leitura)
-- =====================================================================================
SELECT tablename, indexname
FROM pg_indexes
WHERE schemaname = current_schema()
  AND tablename IN ('ReadingTypes', 'Sensors', 'Readings', 'InboxMessages', 'OutboxMessages')
ORDER BY tablename, indexname;
