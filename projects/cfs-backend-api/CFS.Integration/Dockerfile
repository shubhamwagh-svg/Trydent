FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY Directory.Build.props .
COPY Directory.Packages.props .
COPY CFS.Integration.sln .
COPY src/CFS.Integration.Domain/CFS.Integration.Domain.csproj src/CFS.Integration.Domain/
COPY src/CFS.Integration.Application/CFS.Integration.Application.csproj src/CFS.Integration.Application/
COPY src/CFS.Integration.Infrastructure/CFS.Integration.Infrastructure.csproj src/CFS.Integration.Infrastructure/
COPY src/CFS.Integration.Api/CFS.Integration.Api.csproj src/CFS.Integration.Api/
RUN dotnet restore src/CFS.Integration.Api/CFS.Integration.Api.csproj

COPY src ./src
RUN dotnet publish src/CFS.Integration.Api/CFS.Integration.Api.csproj \
    -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
ENV DOTNET_EnableDiagnostics=0
EXPOSE 8080
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "CFS.Integration.Api.dll"]
