# Imagem única e parametrizada para os executáveis da solução.
#   docker build --build-arg PROJECT=SensorClimaCMC.API       --build-arg RUNTIME=aspnet  .
#   docker build --build-arg PROJECT=SensorClimaCMC.Worker    --build-arg RUNTIME=runtime .
# (o docker-compose.yml já passa esses argumentos)
ARG RUNTIME=aspnet
ARG DOTNET_VERSION=11.0

FROM mcr.microsoft.com/dotnet/sdk:${DOTNET_VERSION} AS build
ARG PROJECT
WORKDIR /src

# 1) restore em camada própria (só muda quando um .csproj/props muda)
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY SensorClimaCMC.Domain/SensorClimaCMC.Domain.csproj                 SensorClimaCMC.Domain/
COPY SensorClimaCMC.Contracts/SensorClimaCMC.Contracts.csproj           SensorClimaCMC.Contracts/
COPY SensorClimaCMC.Application/SensorClimaCMC.Application.csproj       SensorClimaCMC.Application/
COPY SensorClimaCMC.Infrastructure/SensorClimaCMC.Infrastructure.csproj SensorClimaCMC.Infrastructure/
COPY SensorClimaCMC.API/SensorClimaCMC.API.csproj                       SensorClimaCMC.API/
COPY SensorClimaCMC.Worker/SensorClimaCMC.Worker.csproj                 SensorClimaCMC.Worker/
COPY SensorClimaCMC.Web/SensorClimaCMC.Web.csproj                       SensorClimaCMC.Web/
COPY SensorClimaCMC.Simulator/SensorClimaCMC.Simulator.csproj           SensorClimaCMC.Simulator/
RUN dotnet restore ${PROJECT}/${PROJECT}.csproj

# 2) código (database/ entra porque o script SQL é embarcado na Infrastructure)
COPY database/ database/
COPY SensorClimaCMC.Domain/         SensorClimaCMC.Domain/
COPY SensorClimaCMC.Contracts/      SensorClimaCMC.Contracts/
COPY SensorClimaCMC.Application/    SensorClimaCMC.Application/
COPY SensorClimaCMC.Infrastructure/ SensorClimaCMC.Infrastructure/
COPY ${PROJECT}/ ${PROJECT}/
# Sem --no-restore: o restore acima só viu os .csproj e, sem os .razor, o SDK não traz o pacote
# Microsoft.AspNetCore.App.Internal.Assets (blazor.web.js) — o Web publicado ficava sem interatividade.
# Este segundo restore usa o cache da camada anterior e só baixa o que faltou.
RUN dotnet publish ${PROJECT}/${PROJECT}.csproj -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/${RUNTIME}:${DOTNET_VERSION} AS final
ARG PROJECT
ENV APP_DLL=${PROJECT}.dll \
    DOTNET_ENVIRONMENT=Production \
    ASPNETCORE_ENVIRONMENT=Production \
    TZ=UTC
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["sh", "-c", "exec dotnet \"$APP_DLL\" \"$@\"", "--"]
