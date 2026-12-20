-- ============================================
-- 1. CRIAR TABELA SENSORS
-- ============================================
CREATE TABLE "Sensors" (
    "Id" UUID DEFAULT gen_random_uuid() PRIMARY KEY,
    "Name" VARCHAR(200) NOT NULL,
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP
);

-- Índice para consultas por nome (busca exata e LIKE)
CREATE INDEX "IX_Sensors_Name" ON "Sensors"("Name");

-- Índice composto para consultas comuns (opcional, mas útil)
CREATE INDEX "IX_Sensors_Name_CreatedAt" ON "Sensors"("Name", "CreatedAt" DESC);

-- ============================================
-- 2. CRIAR TABELA READINGS
-- ============================================
CREATE TABLE "Readings" (
    "Id" UUID DEFAULT gen_random_uuid() PRIMARY KEY,
    "SensorId" UUID NOT NULL,
    "Description" VARCHAR(500) NOT NULL,
    "Type" INTEGER NOT NULL,
    "Value" DECIMAL(18,4) NOT NULL,
    "RegisterDate" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT "FK_Readings_Sensors_SensorId" 
        FOREIGN KEY ("SensorId") REFERENCES "Sensors"("Id") ON DELETE CASCADE
);

-- Índices para Readings
CREATE INDEX "IX_Readings_SensorId" ON "Readings"("SensorId");
CREATE INDEX "IX_Readings_RegisterDate" ON "Readings"("RegisterDate");

-- Índice composto para consultas mais comuns (SensorId + Data)
CREATE INDEX "IX_Readings_SensorId_RegisterDate" 
ON "Readings"("SensorId", "RegisterDate" DESC);

-- Índice para buscas por Tipo (se for comum filtrar por tipo)
CREATE INDEX "IX_Readings_Type" ON "Readings"("Type");

-- ============================================
-- 3. (OPCIONAL) EXTENSÃO PARA ÍNDICES COM LOWER()
-- Para buscas case-insensitive no Name
-- ============================================
CREATE INDEX "IX_Sensors_Name_Lower" ON "Sensors" (LOWER("Name"));

-- ============================================
-- 4. VERIFICAR ÍNDICES CRIADOS
-- ============================================
SELECT 
    tablename,
    indexname,
    indexdef
FROM pg_indexes
WHERE schemaname = 'public'
ORDER BY tablename, indexname;