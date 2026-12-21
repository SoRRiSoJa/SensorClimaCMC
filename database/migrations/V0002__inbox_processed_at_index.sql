-- Índice para "última mensagem processada" (painel Sistema / GET /api/system/messaging).
-- Antes o valor vinha de MAX(Sensors.LastReadingAt) e ficava nulo quando os sensores eram removidos.
CREATE INDEX IF NOT EXISTS "IX_InboxMessages_ProcessedAt"
    ON "InboxMessages" ("ProcessedAt" DESC) WHERE "Status" = 1;
