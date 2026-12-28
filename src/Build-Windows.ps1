$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

# Locate dotnet CLI (system PATH or local _tools)
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = Join-Path $PSScriptRoot "..\..\_tools\dotnet\dotnet.exe" }
if (-not (Test-Path $dotnet)) { throw "SDK .NET não encontrado. Instale o .NET 10 SDK." }

# Locate NSIS makensis.exe
$nsisCandidates = @(
    (Join-Path $PSScriptRoot "..\..\_tools\nsis\nsis-3.11\makensis.exe"),
    (Join-Path ${env:ProgramFiles(x86)} "NSIS\makensis.exe"),
    (Join-Path $env:ProgramFiles "NSIS\makensis.exe")
)
$makensis = $nsisCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $makensis) { throw "NSIS 3 (makensis.exe) não encontrado." }

Write-Host "[1/5] Limpando binários antigos..." -ForegroundColor Cyan
Remove-Item -LiteralPath ".\IgnitePro.exe" -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath ".\IgnitePro-7.0-Preview3-Setup-x64.exe" -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath ".\bin" -Recurse -Force -ErrorAction SilentlyContinue

Write-Host "[2/5] Executando suíte de testes automatizados (.NET 10)..." -ForegroundColor Cyan
& $dotnet run --project ..\tests\Checks.csproj
if ($LASTEXITCODE -ne 0) { throw "Testes automatizados falharam!" }

Write-Host "[3/5] Compilando IgnitePro WPF x64 (net48 Release)..." -ForegroundColor Cyan
& $dotnet build .\IgnitePro.csproj -c Release
if ($LASTEXITCODE -ne 0) { throw "Compilação WPF falhou!" }

Copy-Item .\bin\Release\net48\IgnitePro.exe .\IgnitePro.exe -Force

Write-Host "[4/5] Empacotando instalador NSIS 3 Unicode x64 (UTF-8)..." -ForegroundColor Cyan
& $makensis /INPUTCHARSET UTF8 .\setup.nsi
if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar instalador NSIS!" }

Write-Host "[5/5] Verificando integridade SHA-256..." -ForegroundColor Cyan
Get-FileHash .\IgnitePro.exe, .\IgnitePro-7.0-Preview3-Setup-x64.exe -Algorithm SHA256 | Format-Table Algorithm, Hash, Path -AutoSize
