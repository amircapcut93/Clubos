<#
.SYNOPSIS
  تنظیم یک‌باره دسترسی امن شبکه (وای‌فای داخلی + Tailscale) برای اپلیکیشن موبایل ClubOS روی پورت 43880.
  نیاز به اجرا با Run as Administrator دارد.
#>
param(
  [int]$Port = 43880
)

$ErrorActionPreference = "Stop"

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
  Write-Host "[!] این اسکریپت باید با دسترسی Administrator اجرا شود." -ForegroundColor Yellow
  Write-Host "    روی PowerShell راست‌کلیک کنید -> Run as Administrator و دوباره اجرا کنید." -ForegroundColor Cyan
  exit 1
}

Write-Host "==> [1/3] ثبت URLACL برای http://+:$Port/" -ForegroundColor Cyan
$existingAcl = netsh http show urlacl url="http://+:$Port/" 2>&1
if ($existingAcl -match "http://\+:$Port/") {
  Write-Host "    URLACL از قبل ثبت شده است." -ForegroundColor Green
} else {
  netsh http add urlacl url="http://+:$Port/" user=Everyone | Out-Null
  Write-Host "    URLACL ثبت شد." -ForegroundColor Green
}

Write-Host "==> [2/3] تنظیم قاعده فایروال ویندوز (فقط شبکه خصوصی / Tailscale)" -ForegroundColor Cyan
$ruleName = "ClubOS Mobile Server (TCP $Port - Private/Tailscale)"
Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue | Remove-NetFirewallRule -ErrorAction SilentlyContinue
New-NetFirewallRule -DisplayName $ruleName -Direction Inbound -Action Allow -Protocol TCP -LocalPort $Port -Profile Private | Out-Null
Write-Host "    قاعده فایروال ایجاد شد: $ruleName" -ForegroundColor Green

Write-Host "==> [3/3] بررسی آدرس‌های شبکه و وضعیت Tailscale" -ForegroundColor Cyan
Get-NetIPAddress -AddressFamily IPv4 | Where-Object {
  $_.IPAddress -notlike "127.*" -and $_.IPAddress -notlike "169.254.*"
} | ForEach-Object {
  $kind = if ($_.IPAddress -match "^100\.(6[4-9]|[7-9]\d|1[01]\d|12[0-7])\.") { "Tailscale" } else { "LAN" }
  Write-Host ("    [{0,-9}] {1,-16} -> http://{2}:{3}" -f $kind, $_.InterfaceAlias, $_.IPAddress, $Port)
}

$ts = Get-Command tailscale -ErrorAction SilentlyContinue
if ($ts) {
  Write-Host "    Tailscale نصب است:" -ForegroundColor Green
  & tailscale status 2>&1 | Select-Object -First 6
} else {
  Write-Host "    [راهنما] برای دسترسی از بیرون باشگاه، Tailscale را از https://tailscale.com/download روی لپ‌تاپ و گوشی نصب کنید و با یک حساب وارد شوید." -ForegroundColor Yellow
}

Write-Host "`n[OK] تنظیمات شبکه موبایل تکمیل شد. برنامه ClubOS را یک بار ببندید و دوباره باز کنید." -ForegroundColor Green
