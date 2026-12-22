-- =====================================================================================
-- V0003 — Pluviômetro de báscula (reed switch) publicado pelo ESP32 como "PLUVIOMETRO - <LOCAL>", Type 8.
-- O firmware envia o TOTAL ACUMULADO de basculadas (contador persistido em NVS), não a chuva do intervalo:
-- mensagem MQTT perdida ou Wi-Fi fora do ar não perdem chuva — a diferença entre dois totais recupera tudo.
-- A chuva em mm = Σ incrementos do contador × "Sensors"."RainMmPerTip" (calibração editável e retroativa).
-- =====================================================================================

INSERT INTO "ReadingTypes" ("Id", "Code", "Name", "Unit", "Decimals", "ScaleMin", "ScaleMax", "WarningLow", "WarningHigh") VALUES
    (8, 'RAIN_TIPS', 'Pluviômetro (basculadas)', 'basculadas', 0, 0, 100000, NULL, NULL)
ON CONFLICT ("Id") DO UPDATE SET
    "Code"     = EXCLUDED."Code",
    "Name"     = EXCLUDED."Name",
    "Unit"     = EXCLUDED."Unit",
    "Decimals" = EXCLUDED."Decimals",
    "ScaleMin" = EXCLUDED."ScaleMin",
    "ScaleMax" = EXCLUDED."ScaleMax";

-- mm de chuva por basculada; NULL = padrão da aplicação (0,25 mm) até o pluviômetro ser calibrado
ALTER TABLE "Sensors" ADD COLUMN IF NOT EXISTS "RainMmPerTip" NUMERIC(8,4) NULL;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_Sensors_RainMmPerTip') THEN
        ALTER TABLE "Sensors" ADD CONSTRAINT "CK_Sensors_RainMmPerTip"
            CHECK ("RainMmPerTip" IS NULL OR ("RainMmPerTip" > 0 AND "RainMmPerTip" <= 10));
    END IF;
END $$;

COMMENT ON COLUMN "Sensors"."RainMmPerTip" IS 'Pluviômetro: mm de chuva por basculada (calibração). NULL = 0,25 mm.';
