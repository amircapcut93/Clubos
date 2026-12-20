<#
.SYNOPSIS
    ClubOS Q19 — Consolidates duplicate root React folders into archive/ so src/ClubOS.WebUI/
    becomes the single canonical React UI source of truth.
.DESCRIPTION
    Safely moves legacy duplicate directories (src/pages, src/api, src/styles, src/types, src/components)
    into archive/legacy-root-react-duplicate/ without deleting any files.
#>
param(
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$ArchiveDir = Join-Path $RepoRoot "archive\legacy-root-react-duplicate"
$DuplicateDirs = @("src\pages", "src\api", "src\styles", "src\types", "src\components")

Write-Host "ClubOS React Single-Source Consolidation (Q19)" -ForegroundColor Cyan
Write-Host "Canonical UI Source: src\ClubOS.WebUI\" -ForegroundColor Green

foreach ($rel in $DuplicateDirs) {
    $full = Join-Path $RepoRoot $rel
    if (Test-Path $full) {
        $dest = Join-Path $ArchiveDir (Split-Path $rel -Leaf)
        if ($DryRun) {
            Write-Host "[DRY-RUN] Would move: $rel -> archive\legacy-root-react-duplicate\$(Split-Path $rel -Leaf)" -ForegroundColor Yellow
        } else {
            New-Item -ItemType Directory -Force -Path $ArchiveDir | Out-Null
            Move-Item -Path $full -Destination $dest -Force
            Write-Host "[MOVED] $rel -> $dest" -ForegroundColor Green
        }
    } else {
        Write-Host "[SKIP] Not found (already clean): $rel" -ForegroundColor DarkGray
    }
}

Write-Host "Done! Build React exclusively from src\ClubOS.WebUI (npm run build)." -ForegroundColor Cyan
