$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
  dotnet --info
  dotnet restore .\CFS.Admin.sln
  dotnet build .\CFS.Admin.sln -c Release --no-restore
  dotnet test .\tests\CFS.Admin.Tests\CFS.Admin.Tests.csproj -c Release --no-build
  Write-Host 'CFS.Admin validation completed successfully.' -ForegroundColor Green
}
finally { Pop-Location }
