$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
  docker compose up -d postgres
  dotnet run --project .\src\CFS.Admin.Api\CFS.Admin.Api.csproj
}
finally { Pop-Location }
