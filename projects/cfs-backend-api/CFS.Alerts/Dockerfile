# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:9.0 AS restore

WORKDIR /src

COPY Directory.Build.props ./
COPY Directory.Packages.props ./

COPY src/CFS.Alerts.Domain/CFS.Alerts.Domain.csproj \
     src/CFS.Alerts.Domain/
COPY src/CFS.Alerts.Application/CFS.Alerts.Application.csproj \
     src/CFS.Alerts.Application/
COPY src/CFS.Alerts.Infrastructure/CFS.Alerts.Infrastructure.csproj \
     src/CFS.Alerts.Infrastructure/
COPY src/CFS.Alerts.Api/CFS.Alerts.Api.csproj \
     src/CFS.Alerts.Api/

RUN dotnet restore src/CFS.Alerts.Api/CFS.Alerts.Api.csproj

FROM restore AS build

COPY src/ src/

RUN dotnet publish \
    src/CFS.Alerts.Api/CFS.Alerts.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final

WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080
ENV DOTNET_EnableDiagnostics=0

EXPOSE 8080

COPY --from=build /app/publish .

USER $APP_UID

ENTRYPOINT ["dotnet", "CFS.Alerts.Api.dll"]
