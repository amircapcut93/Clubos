param(
  [switch]$SelfContained = $false,
  [switch]$SkipTests = $false
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path

if (-not $SkipTests) {
  Write-Host "=== [0/3] Pre-build Quality Gate (UI Pack + Unit Tests) ===" -ForegroundColor Cyan
  & (Join-Path $Root "scripts\Verify-AlphaWall.ps1")
  if ($LASTEXITCODE -ne 0) { throw "AlphaWall static check failed." }
  dotnet test (Join-Path $Root "ClubOS.sln") --filter "FullyQualifiedName!~IsolatedSqlServer" --nologo
  if ($LASTEXITCODE -ne 0) { throw "Automated tests failed." }
}

Write-Host "=== [1/3] Building ClubOS.WebUI (Vite -> wwwroot-react) ===" -ForegroundColor Cyan
Push-Location (Join-Path $Root "src\ClubOS.WebUI")
try {
  npx tsc --noEmit
  if ($LASTEXITCODE -ne 0) { throw "TypeScript check failed." }
  npm run build
  if ($LASTEXITCODE -ne 0) { throw "Vite build failed." }
} finally {
  Pop-Location
}

Write-Host "=== [2/3] Publishing Modular .NET 8 App ===" -ForegroundColor Cyan
$PublishDir = Join-Path $Root "publish\ClubOS-App"
if (Test-Path $PublishDir) {
  Remove-Item $PublishDir -Recurse -Force
}

$scFlag = if ($SelfContained) { "true" } else { "false" }
dotnet publish (Join-Path $Root "src\ClubOS.Desktop\ClubOS.Desktop.csproj") `
  -c Release `
  -r win-x64 `
  --self-contained $scFlag `
  -p:PublishSingleFile=false `
  -o $PublishDir `
  --nologo

if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

Write-Host "=== [3/3] Compiling Inno Setup 6 Installer (.exe) ===" -ForegroundColor Cyan
$IsccCandidates = @(
  "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
  "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
  "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
)
$Iscc = $IsccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $Iscc) {
  throw "Inno Setup 6 (ISCC.exe) not found."
}

& $Iscc (Join-Path $Root "installer\ClubOS_Setup.iss")
if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed." }

$OutputExe = Join-Path $Root "installer\Output\ClubOS_AlphaFitness_Setup.exe"
Write-Host ""
Write-Host "SUCCESS! Installer generated at:" -ForegroundColor Green
Write-Host "  $OutputExe" -ForegroundColor Yellow
