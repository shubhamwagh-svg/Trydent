# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:9.0 AS restore

WORKDIR /src

COPY Directory.Build.props ./
COPY Directory.Packages.props ./

COPY src/CFS.Gate.Domain/CFS.Gate.Domain.csproj \
     src/CFS.Gate.Domain/
COPY src/CFS.Gate.Application/CFS.Gate.Application.csproj \
     src/CFS.Gate.Application/
COPY src/CFS.Gate.Infrastructure/CFS.Gate.Infrastructure.csproj \
     src/CFS.Gate.Infrastructure/
COPY src/CFS.Gate.Api/CFS.Gate.Api.csproj \
     src/CFS.Gate.Api/

RUN dotnet restore src/CFS.Gate.Api/CFS.Gate.Api.csproj

FROM restore AS build

COPY src/ src/

RUN dotnet publish \
    src/CFS.Gate.Api/CFS.Gate.Api.csproj \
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

ENTRYPOINT ["dotnet", "CFS.Gate.Api.dll"]
