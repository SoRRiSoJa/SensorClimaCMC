# Aba Tempo — estação meteorológica com sensores combinados

A aba **Tempo** (`/weather`) mostra a estação como um painel meteorológico. Os valores medidos vêm dos **seus sensores**,
combinados entre si. Duas fontes públicas complementam o que os sensores não medem: a **condição do céu e a previsão**
(Open-Meteo) e um **mapa de nuvens por satélite** (NASA GIBS, GOES-East).

![Aba Tempo](images/tempo.png)

| Cartão | Conteúdo | Origem |
|--------|----------|--------|
| **Agora** | Ícone e condição do céu, temperatura combinada, sensação térmica, temperatura da região e previsão de 5 dias (máx/mín e chance de chuva) | Sensores + Open-Meteo |
| **Temperaturas** | Temperatura, sensação térmica, ponto de orvalho e umidade absoluta; gráfico de temperatura × ponto de orvalho com mínima e máxima marcadas; peso de cada sensor | Sensores |
| **Nuvens agora** | Imagem de satélite GeoColor (nuvens de dia, nuvens e luzes das cidades à noite) com fronteiras, nomes e o marcador da estação com os valores atuais. Botão **Animar** e controle deslizante para as últimas ~3 h (quadros de 10 min) | NASA GIBS + sensores |
| **Qualidade do ar** | eCO2 (com a classificação "ar bom… ventilar agora"), eTVOC e gráfico do eCO2. Ocupa o lugar do cartão de vento, pois a estação não mede vento | CCS811 |
| **Pressão** | Pressão da estação, tendência em 3 h (estável / subindo / caindo / rápido), pressão ao nível do mar e gráfico | BME280 |
| **Umidade** | Umidade relativa, ponto de orvalho, umidade absoluta e gráfico | BME280 + HDC1080 |
| **Chuva** | Chuva de hoje, intensidade atual e barras por hora. Sem pluviômetro: chuva prevista para hoje | Pluviômetro (ou Open-Meteo) |

Os gráficos têm janela de **6 h, 24 h ou 7 dias**. O "agora" é recalculado quando chega uma leitura nova (no máximo a cada
5 s), os gráficos e a chuva a cada 60 s, a previsão a cada 15 min e os quadros do satélite a cada 5 min.

Se o **pluviômetro** está registrando chuva, a condição do cartão "Agora" passa a ser a chuva medida ("Chuva moderada agora"),
mesmo que o modelo regional diga céu limpo: o sensor local prevalece.

---

## 1. Combinação dos sensores (fusão)

Temperatura, umidade, pressão, eCO2 e eTVOC podem vir de mais de um sensor (ex.: BME280 e HDC1080 medem temperatura e
umidade). A aba mostra **um valor por grandeza**, calculado por `SensorFusion` (`Domain/Services/SensorFusion.cs`):

1. **Entram** somente sensores **ativos** com leitura nos últimos `Weather:StaleAfterMinutes` (10 min). Opcionalmente, só os
   de um local (`?location=`).
2. **Discrepantes** (só com 3 ou mais sensores): descarta o sensor cujo valor se afasta da mediana mais que
   `máx(3 × 1,4826 × MAD, 3σ do sensor)`. O MAD (desvio absoluto mediano) é robusto: um sensor quebrado não contamina o limite.
   Com 2 sensores não há como saber qual está errado, e nenhum é descartado.
3. **Média ponderada pelo inverso da variância**: `x̂ = Σ(xᵢ/σᵢ²) / Σ(1/σᵢ²)`, com σ = exatidão típica do datasheet.
   É o estimador de mínima variância para medições independentes: o sensor mais exato pesa mais.

| Modelo | Temperatura σ | Umidade σ | Pressão σ |
|--------|---------------|-----------|-----------|
| HDC1080 | 0,2 °C | 2 %UR | — |
| BME280 | 0,5 °C | 3 %UR | 1 hPa |
| Desconhecido | 0,75 °C | 4,5 %UR | 1,5 hPa |

Exemplo: BME280 = 20,0 °C e HDC1080 = 21,0 °C → pesos 4 e 25 → **20,86 °C** (HDC1080 com 86 %).
A resposta traz também a **incerteza** combinada `√(1/Σ 1/σᵢ²)` e a **diferença** entre o maior e o menor sensor aceito,
que ajuda a perceber um sensor descalibrado. O cartão mostra o peso de cada sensor.

Nas **séries** (gráficos), a mesma fusão é aplicada a cada intervalo, sobre a média de cada sensor no intervalo
(calculada no PostgreSQL com `date_bin`).

## 2. Grandezas derivadas

Calculadas sobre os valores já combinados (`Domain/Services/Psychrometrics.cs`):

| Grandeza | Fórmula | Observação |
|----------|---------|------------|
| Ponto de orvalho | Magnus (a = 17,62; b = 243,12 °C) | Válida de −45 a 60 °C |
| Sensação térmica | Índice de calor do NOAA/NWS: Steadman e, acima de 26,7 °C (80 °F), regressão de Rothfusz com ajustes de umidade baixa e alta | Abaixo de ~27 °C fica praticamente igual à temperatura. Sem anemômetro, não há *wind chill* |
| Umidade absoluta | Pressão de vapor (Magnus) × 2,1674 / T(K) | g/m³ |
| Pressão ao nível do mar | Fórmula hipsométrica da Bosch para o BME280: `P₀ = P · (1 − 0,0065h / (T + 0,0065h + 273,15))^−5,257` | Usa `Weather:ElevationMeters` ou, se vazio, a altitude do Open-Meteo. Resultado fora de 870–1090 hPa é descartado (ver abaixo) |
| Tendência da pressão | Pressão combinada agora − há 3 h (intervalos de 10 min) | < 1 hPa: estável; ≥ 3,5 hPa: rápida. Exige histórico das 3 h |

**Pressão ao nível do mar "—"**: o BME280 mede a pressão **da estação** (a 428 m, ~964 hPa). Se o sensor enviar um valor que já
está ao nível do mar (~1013 hPa), reduzi-lo de novo daria um valor impossível, e o resultado é descartado. O mesmo aparece se a
altitude configurada estiver errada. O **simulador** envia a pressão da estação para `ELEVATION_M` (no compose:
`SIMULATOR_ELEVATION_M`, ou `WEATHER_ELEVATION_M` se vazio). Com `ELEVATION_M=0` ele envia a pressão ao nível do mar.

Validação (Presidente Venceslau, 428 m): o simulador enviou 964,2 hPa da estação. A central reduziu para **1013,1 hPa**, e o
Open-Meteo informava **1012,5 hPa** para a cidade no mesmo instante.

## 3. Fontes externas

| Fonte | Uso | Chave | Cache | Licença / crédito |
|-------|-----|-------|-------|-------------------|
| [Open-Meteo](https://open-meteo.com/en/docs) `GET /v1/forecast` | Condição atual (código WMO), temperatura da região, previsão diária, altitude do ponto | Não | 15 min (+ cópia de reserva de 6 h) | CC BY 4.0 — "Open-Meteo" |
| [NASA GIBS](https://nasa-gibs.github.io/gibs-api-docs/) WMTS `GOES-East_ABI_GeoColor` | Nuvens (10 min, ~30–40 min de atraso) | Não | Lista de quadros: 5 min | Dados NASA/NOAA de uso livre; crédito "NASA GIBS" |
| NASA GIBS `BlueMarble_ShadedRelief_Bathymetry` / `VIIRS_Black_Marble` | Fundo do mapa (tema claro / escuro) | Não | Navegador | NASA |
| NASA GIBS `Reference_Features` / `Reference_Labels` | Fronteiras, litoral e nomes acima das nuvens | Não | Navegador | © colaboradores do OpenStreetMap |
| [Leaflet 1.9.4](https://leafletjs.com) | Mapa no navegador (cópia local em `wwwroot/lib/leaflet`, carregada só nesta aba) | — | — | BSD-2-Clause (`wwwroot/lib/leaflet/LICENSE`) |

Notas:

- As chamadas da **API** às fontes externas usam **Refit 18** (`Infrastructure/External`): `IOpenMeteoApi` e `IGibsApi`. Ambas
  com o *standard resilience handler* (`Microsoft.Extensions.Http.Resilience`: retry com backoff, timeout por tentativa e
  circuit breaker). O Refit 18 gera o cliente em compilação e exige um `JsonSerializerContext` (`ExternalJsonContext`): todo
  tipo novo lido de uma API externa precisa ser listado nele.
- **Previsão fora do ar**: devolve a cópia de reserva marcada `stale: true` ("cópia em cache" no cartão). Sem cópia, a
  resposta é **HTTP 503** (`Weather.ForecastUnavailable`) e o restante da aba continua funcionando.
- **GIBS fora do ar**: o mapa abre com a imagem mais recente (URL sem horário) e sem animação.
- As **imagens do mapa** são baixadas pelo **navegador** diretamente do GIBS: o computador que abre o painel precisa de
  internet. O servidor só consulta a lista de quadros (DescribeDomains).
- A **condição do céu** é a do modelo do Open-Meteo para o ponto configurado, não uma medição local. O mapa de satélite é a
  observação real. A **temperatura principal** é sempre a dos seus sensores; a "Região" é a do modelo.
- Os basemaps da CARTO deixaram de funcionar sem chave (os tiles saem com "API KEY REQUIRED"), por isso tudo usa o GIBS.
  As camadas `Reference_*_15m` do GIBS em EPSG:3857 vêm vazias; as camadas sem `_15m` funcionam.

## 4. API

Todas sob `/api/weather`. Datas em UTC.

| Método | Rota | Descrição |
|--------|------|-----------|
| GET | `/now?location=` | Valores combinados (`temperature`, `humidity`, `pressure`, `ecO2`, `etvoc`: valor, unidade, incerteza, diferença e peso de cada sensor), `dewPoint`, `heatIndex`, `absoluteHumidity`, `seaLevelPressure`, `pressureTrend3h`, `elevationMeters`, `lastReadingAt` |
| GET | `/series?quantities=&from=&to=&bucketSeconds=&location=` | Séries combinadas. `quantities` separadas por vírgula: `temperature`, `humidity`, `pressure`, `sealevelpressure`, `dewpoint`, `heatindex`, `absolutehumidity`, `eco2`, `etvoc`. Padrão: últimas 24 h em ~144 pontos; máximo de 31 dias. Grandeza desconhecida → 400 |
| GET | `/forecast` | Condição atual (`weatherCode`, `condition`, `icon`, `isDay`, `cloudCover`…) e previsão diária. 503 se o Open-Meteo estiver fora e não houver cópia |
| GET | `/map` | Centro e zoom, camadas (modelos de URL e créditos), modelo da camada de satélite com `{time}` e `frames` (instantes disponíveis) |

```bash
curl -s "http://localhost:5080/api/weather/now" | jq '.temperature'
curl -s "http://localhost:5080/api/weather/series?quantities=temperature,dewpoint&bucketSeconds=900" | jq '.[0].points[-1]'
curl -s "http://localhost:5080/api/weather/forecast" | jq '.current.condition, .daily[0]'
```

Ícones (`icon`): `clear`, `partly`, `cloudy`, `fog`, `drizzle`, `rain`, `showers`, `storm`, `snow`. Os dois primeiros
recebem o sufixo `-night` à noite (código WMO → texto em `Application/Features/Weather/WmoWeatherCode.cs`).

## 5. Configuração — **ajuste as coordenadas da sua estação**

O padrão é o **centro de São Paulo**, só para a aba funcionar de saída. Use as coordenadas reais da estação:

| Chave (`Weather:`) | Padrão | Descrição |
|--------------------|--------|-----------|
| `Latitude` / `Longitude` | −23.5505 / −46.6333 | Graus decimais (sul e oeste negativos) |
| `LocationName` | `Minha estação` | Nome no marcador do mapa e no cabeçalho |
| `ElevationMeters` | vazio | Altitude da estação (m) para a pressão ao nível do mar. Vazio = altitude do Open-Meteo |
| `ForecastDays` | 5 | Dias de previsão (1–16) |
| `ForecastCacheMinutes` | 15 | Validade da previsão em cache |
| `StaleAfterMinutes` | 10 | Sensor sem leitura há mais que isso fica fora do "agora" |
| `SatelliteHours` | 3 | Horas de quadros para a animação |
| `MapZoom` | 6 | Zoom inicial do mapa (cerca de 2.000 km de largura no painel) |
| `SatelliteLayer` / `SatelliteTileMatrixSet` | `GOES-East_ABI_GeoColor` / `GoogleMapsCompatible_Level7` | Camada do GIBS. Outras opções: `GOES-East_ABI_Band13_Clean_Infrared` (`…_Level6`), que mostra nuvens de dia e de noite |

O repositório é **público**: não grave a sua localização em `appsettings.json`.

- **Containers** (`docker compose`): no `.env`:
  ```bash
  WEATHER_LATITUDE=-22.9056
  WEATHER_LONGITUDE=-47.0608
  WEATHER_LOCATION_NAME=Quintal
  WEATHER_ELEVATION_M=685
  ```
  Depois rode `docker compose up -d api` para aplicar.
- **Desenvolvimento** (Rider / `dotnet run`): nos user secrets compartilhados:
  ```bash
  dotnet user-secrets --id sensorclima-cmc set "Weather:Latitude" "-22.9056"
  dotnet user-secrets --id sensorclima-cmc set "Weather:Longitude" "-47.0608"
  ```

Para achar as coordenadas, clique com o botão direito no ponto, no OpenStreetMap ou no Google Maps. A altitude aparece em
`GET /api/weather/forecast` (`elevation`, do modelo de terreno do Open-Meteo, ~90 m de resolução) ou num GPS.

## 6. Código

| Camada | Arquivos |
|--------|----------|
| Domain | `Services/SensorFusion.cs`, `Services/Psychrometrics.cs`, `ErrorType.Unavailable` (→ HTTP 503), `DomainErrors.Weather` |
| Application | `Features/Weather/` (`WeatherQueries.cs`: now/series/forecast/map; `WeatherFusion.cs`; `WmoWeatherCode.cs`), `Abstractions/External/WeatherProviders.cs`, `Options/WeatherOptions.cs`, `IReadingRepository.GetBucketsBySensorAsync` |
| Infrastructure | `External/OpenMeteo/` e `External/Gibs/` (Refit + cache), `External/ExternalJsonContext.cs`, registro em `DependencyInjection.cs` |
| API | `Controllers/WeatherController.cs` |
| Contracts | `Weather/WeatherDtos.cs` |
| Web | `Pages/Weather.razor`, `Shared/WeatherMap.razor` + `wwwroot/js/weatherMap.js` (Leaflet via JS interop), `Gauges/CardChart.razor` (linhas com mín/máx rotulados), `Gauges/WeatherIcon.razor` (ícones SVG próprios) |
| Testes | `Domain/WeatherMathTests.cs`, `Application/WeatherTests.cs`, `Integration/WeatherTests.cs` |
