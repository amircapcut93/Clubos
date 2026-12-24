param(
  [switch]$RunLive = $false,
  [string]$AppExe = "C:\ALPHA-ClubOS\ClubOS.Desktop.exe",
  [int]$Port = 43880
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$PackPath = Join-Path $RepoRoot "ui-packs\clubos-ui-alpha-locker-wall.html"
$ActivePath = Join-Path $RepoRoot "ui-packs\active.html"

Write-Host "==> [1] Static Check: UI pack parity, manifest, JS syntax" -ForegroundColor Cyan
if (-not (Test-Path $PackPath)) { throw "Missing $PackPath" }
if (-not (Test-Path $ActivePath)) { throw "Missing $ActivePath" }
$h1 = (Get-FileHash $PackPath -Algorithm SHA256).Hash
$h2 = (Get-FileHash $ActivePath -Algorithm SHA256).Hash
if ($h1 -ne $h2) { throw "ui-packs/active.html does not match clubos-ui-alpha-locker-wall.html" }

$html = Get-Content $PackPath -Raw -Encoding UTF8
$scripts = [regex]::Matches($html, '(?s)<script\s+data-module="[^"]*">(.*?)</script>') | ForEach-Object { $_.Groups[1].Value }
$tmpJs = Join-Path ([System.IO.Path]::GetTempPath()) "clubos-alpha-wall-syntax.js"
[System.IO.File]::WriteAllText($tmpJs, ($scripts -join "`n;`n"), [System.Text.Encoding]::UTF8)
try {
  node --check $tmpJs
  if ($LASTEXITCODE -ne 0) { throw "JS syntax check failed for alpha-locker-wall" }
  Write-Host "    JS syntax OK ($($scripts.Count) modules), active.html SHA256 parity OK." -ForegroundColor Green
} finally {
  Remove-Item $tmpJs -Force -ErrorAction SilentlyContinue
}

if (-not $RunLive) { exit 0 }

Write-Host "==> [2] Live API & Browser QA against $AppExe --demo-inmemory" -ForegroundColor Cyan
if (-not (Test-Path $AppExe)) { throw "Missing app exe: $AppExe" }
if (Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue) {
  throw "ClubOS is already running on port $Port. Close it first; otherwise this QA writes test members into the real ClubOS_Dev database."
}
$proc = Start-Process -FilePath $AppExe -ArgumentList "--demo-inmemory" -PassThru
try {
  $ready = $false
  for ($i = 0; $i -lt 24; $i++) {
    Start-Sleep -Milliseconds 500
    try {
      $h = Invoke-WebRequest -Uri "http://127.0.0.1:$Port/api/health" -UseBasicParsing -TimeoutSec 2
      if ($h.StatusCode -eq 200) { $ready = $true; break }
    } catch {}
  }
  if (-not $ready) { throw "App did not start on port $Port" }

  $root = Invoke-WebRequest -Uri "http://127.0.0.1:$Port/" -UseBasicParsing
  $m = [regex]::Match($root.Content, 'meta name="clubos-session-token" content="([^"]+)"')
  if (-not $m.Success) { throw "No session token injected into HTML" }
  $token = $m.Groups[1].Value
  $hdrs = @{ "X-ClubOS-Token" = $token }

  # Tunnel guard check
  $tunnelStatus = 0
  try { Invoke-WebRequest -Uri "http://127.0.0.1:$Port/api/ui/snapshot" -Headers @{ "CF-Connecting-IP" = "1.2.3.4"; "X-ClubOS-Token" = $token } -UseBasicParsing | Out-Null } catch { $tunnelStatus = [int]$_.Exception.Response.StatusCode }
  if ($tunnelStatus -ne 403) { throw "Expected Tunnel Guard 403, got $tunnelStatus" }

  # Seed member + active visit on locker 3
  $memBody = '{"d":{"first":"تست","last":"آلفا","phone":"09120001122","nid":"","g":"m","tariff":"1","ins":false,"method":"pos","rest":"debt","fingers":[false,false,false]}}'
  $mem = (Invoke-WebRequest -Uri "http://127.0.0.1:$Port/api/members" -Method POST -Headers $hdrs -ContentType "application/json; charset=utf-8" -Body ([System.Text.Encoding]::UTF8.GetBytes($memBody)) -UseBasicParsing).Content | ConvertFrom-Json
  $null = Invoke-WebRequest -Uri "http://127.0.0.1:$Port/api/visits" -Method POST -Headers $hdrs -ContentType "application/json" -Body ("{""m"":$($mem.id),""l"":3}") -UseBasicParsing

  # Verify real payments & visits appear in snapshot
  $snap = (Invoke-WebRequest -Uri "http://127.0.0.1:$Port/api/ui/snapshot" -Headers $hdrs -UseBasicParsing).Content | ConvertFrom-Json
  if ($snap.boards.Count -ne 6 -or $snap.lockers.Count -ne 84) { throw "Invalid topology: $($snap.boards.Count) boards / $($snap.lockers.Count) lockers" }
  if ($snap.payments.Count -lt 1 -or $snap.visits.Count -lt 1) { throw "Expected real payments and visits in snapshot" }
  Write-Host "    Snapshot OK: boards=6 lockers=84 payments=$($snap.payments.Count) visits=$($snap.visits.Count)" -ForegroundColor Green

  # Verify client-error logging writes logs/ui-*.log
  $errBody = '{"part":"qa-smoke","route":"desk","message":"smoke test log entry","stack":"test"}'
  $null = Invoke-WebRequest -Uri "http://127.0.0.1:$Port/api/ui/client-error" -Method POST -Headers $hdrs -ContentType "application/json" -Body $errBody -UseBasicParsing
  $appDir = Split-Path -Parent $AppExe
  $logFile = Join-Path $appDir "logs\ui-$(Get-Date -Format 'yyyy-MM-dd').log"
  if (-not (Test-Path $logFile)) {
    # AppContext.BaseDirectory uses UTC date
    $logFile = Join-Path $appDir "logs\ui-$((Get-Date).ToUniversalTime().ToString('yyyy-MM-dd')).log"
  }
  if (-not (Test-Path $logFile)) { throw "Expected client-error log file at $logFile" }
  Write-Host "    Client error telemetry OK: $logFile" -ForegroundColor Green

  # Run Headless Edge QA across all 20 routes + 4 drawer tabs + in-card actions
  $qaScript = Join-Path $RepoRoot "scripts\qa-alpha-wall.mjs"
  node $qaScript "http://127.0.0.1:$Port"
  if ($LASTEXITCODE -ne 0) { throw "Headless browser QA failed" }
  Write-Host "==> ALL ALPHA-LOCKER-WALL QA CHECKS PASSED!" -ForegroundColor Green
} finally {
  if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
}
