# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:9.0 AS restore

WORKDIR /src

COPY CFS.Admin.sln ./
COPY Directory.Build.props ./

COPY src/CFS.Admin.Domain/CFS.Admin.Domain.csproj \
     src/CFS.Admin.Domain/

COPY src/CFS.Admin.Application/CFS.Admin.Application.csproj \
     src/CFS.Admin.Application/

COPY src/CFS.Admin.Infrastructure/CFS.Admin.Infrastructure.csproj \
     src/CFS.Admin.Infrastructure/

COPY src/CFS.Admin.Api/CFS.Admin.Api.csproj \
     src/CFS.Admin.Api/

COPY tests/CFS.Admin.Tests/CFS.Admin.Tests.csproj \
     tests/CFS.Admin.Tests/

RUN dotnet restore CFS.Admin.sln


FROM restore AS build

COPY src/ src/

RUN dotnet publish \
    src/CFS.Admin.Api/CFS.Admin.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false


FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final

WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080

EXPOSE 8080

COPY --from=build /app/publish .

USER $APP_UID

ENTRYPOINT ["dotnet", "CFS.Admin.Api.dll"]