# Pluviômetro de báscula — montagem, firmware, calibração e central

Pluviômetro de báscula (tipping bucket) com reed switch, ligado ao ESP32 através do módulo KY-025 (LM393).
O reed original do módulo foi substituído pelos fios do reed do pluviômetro.

## 1. Como a medição funciona

1. A chuva enche um lado da báscula. Quando ela vira, um ímã passa pelo reed switch e gera **um pulso**.
2. O ESP32 conta os pulsos por **interrupção**. Cada basculada vale 1 (só uma borda é contada) e há um
   bloqueio (*debounce*) de 300 ms contra os repiques do reed e do comparador.
3. O total acumulado fica gravado na **NVS** do ESP32. Ele sobrevive a reset, queda de energia e regravação do sketch.
4. O ESP32 publica o **total acumulado**, não a chuva do intervalo, no tópico `sensors/readings/8`:
   ```json
   {"Description":"PLUVIOMETRO - QUINTAL","Type":8,"Value":1234}
   ```
   A publicação ocorre quando o total muda (até 2 s depois da basculada) e a cada 60 s mesmo sem chuva (*heartbeat*).
5. A central calcula a chuva pela **diferença entre totais consecutivos × calibração** (mm por basculada).
   - Mensagem MQTT perdida (QoS 0) ou Wi-Fi fora do ar **não perdem chuva**: o próximo total recupera tudo.
   - Se o contador do ESP32 voltar a zero (NVS apagada), a queda é detectada e o novo valor conta inteiro.
   - A calibração fica na central, por sensor. Alterá-la **recalcula todo o histórico**.

Por que não converter para mm no ESP32? Porque um único pacote perdido sumiria com a chuva daquele intervalo,
e uma recalibração exigiria regravar o firmware sem corrigir o passado.

## 2. Ligações

| KY-025 | ESP32 | Observação |
|---|---|---|
| VCC | **3V3** | **Não use 5 V**: o DO tem pull-up para VCC e o GPIO do ESP32 não tolera 5 V |
| GND | GND | |
| DO | GPIO 27 | Configurável em `sensors.rain_gauge.pin` |
| AO | — | Não usado |

- **Potenciômetro do módulo:** ajuste até o LED de sinal (DO) acender quando a báscula para com o ímã sobre o reed
  e apagar quando o ímã sai. Com reed, a tensão vai de um extremo ao outro, então qualquer posição intermediária funciona.
- **Sem o módulo** (também funciona e é mais simples): reed entre o GPIO 27 e o GND. O firmware liga o pull-up interno.
  Para cabos longos, use par trançado e um capacitor de 100 nF entre o GPIO e o GND, perto do ESP32.
- **Evite** os GPIO 34–39 (sem pull-up interno) e os pinos de *strapping* (0, 2, 5, 12, 15).

## 3. Configuração do firmware (`data/config.json`, enviado ao LittleFS)

```json
"sensors": {
  "rain_gauge": {
    "enabled": true,
    "debug": true,
    "location": "QUINTAL",
    "pin": 27,
    "edge": "FALLING",
    "debounce_ms": 300,
    "publish_interval_ms": 60000,
    "persist_interval_ms": 5000
  }
}
```

| Chave | Padrão | Significado |
|---|---|---|
| `location` | QUINTAL | Vira a descrição `PLUVIOMETRO - QUINTAL` (identifica o sensor na central) |
| `pin` | 27 | GPIO do DO do KY-025 (ou do reed direto) |
| `edge` | FALLING | Borda contada. Qualquer uma conta 1 por basculada; troque se o LED do módulo estiver invertido e a contagem falhar |
| `debounce_ms` | 300 | Bloqueio após cada basculada. Chuva extrema (300 mm/h a 0,25 mm) dá ~1 basculada a cada 3 s |
| `publish_interval_ms` | 60000 | Heartbeat: publica o total mesmo sem chuva (a central mostra "ao vivo") |
| `persist_interval_ms` | 5000 | Intervalo mínimo entre gravações na NVS. Em queda de energia perde-se no máximo esse intervalo de contagem |

Depois de alterar o `config.json`, envie-o ao LittleFS. Com `debug: true`, a Serial (115200) mostra a cada ciclo:

```
🌧 Pluviômetro - total: 1234 basculadas | descartados (debounce): 3 | pino agora: repouso
```

### Teste de bancada

Vire a báscula à mão 10 vezes, devagar. O total na Serial deve subir **exatamente 10**.
- Subiu 20: o pulso está gerando duas bordas válidas. Aumente `debounce_ms` (ex.: 500) ou troque `edge`.
- Subiu menos de 10 e há muitos "descartados": diminua `debounce_ms`.
- Não subiu: confira a alimentação em 3V3, o pino e o potenciômetro (o LED do DO precisa piscar a cada basculada).

## 4. Calibração (mm por basculada)

O padrão da central é **0,25 mm por basculada**. Cada modelo é diferente: pelo artigo da UsinaInfo,
o modelo *Maker* tem 6 ml = 1 mm em 2 basculadas, ou seja, **0,5 mm por basculada**. Meça o seu:

1. Meça o **diâmetro interno da boca do funil**, D (cm). A área é `A = π × D² / 4` (cm²).
2. Com uma seringa ou proveta, despeje **devagar** (vários minutos, como chuva) um volume conhecido V (ml), por exemplo 100 ml.
3. Anote quantas basculadas N contaram (diferença do total na Serial ou na central).
4. Calcule:

   ```
   mm por basculada = (V / N) / A × 10
   ```

   (1 ml sobre 1 cm² = 1 cm = 10 mm de lâmina d'água.)
5. Repita 3 vezes e use a média.

**Exemplo:** D = 11 cm → A = 95,0 cm². Com 100 ml e 42 basculadas: (100 / 42) / 95,0 × 10 = **0,2506 mm**.

Grave o valor na página **Sensores** da central, na coluna *Calibração* da linha do pluviômetro.
A alteração vale para todo o histórico.

## 5. Na central

| Onde | O que aparece |
|---|---|
| **Painel** | Chuva hoje, última hora, últimas 24 h, intensidade dos últimos 15 min (mm/h + classificação), última basculada, barras por hora de hoje e por dia nos últimos 30 dias |
| **Panorama** | Indicador "Chuva hoje" e cartão compacto do pluviômetro |
| **Sensor** (`/sensors/{id}`) | Barras por intervalo em 6 h, 24 h, 7 dias e 30 dias, com total, maior intervalo e tabela |
| **API** | `GET /api/rain/series?sensorId=&from=&to=&bucketSeconds=&origin=` (mm por intervalo, totais e intensidade) |
| **Histórico** | As leituras brutas (Type 8 = total acumulado de basculadas) |

Intensidade: fraca abaixo de 2,5 mm/h, moderada de 2,5 a 10, forte de 10 a 50 e muito forte a partir de 50 mm/h.

Nas barras, um traço na base significa que o pluviômetro reportou e não choveu. Intervalo vazio significa que não houve relato.

## 6. Instalação física

- Instale em área aberta, longe de muros, árvores e beirais (distância de pelo menos 2× a altura do obstáculo), com a boca nivelada.
- Limpe o funil e a báscula periodicamente: folhas e insetos causam subcontagem.
