param(
  [switch]$Watch = $false,
  [switch]$SkipVerify = $false
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$ModRoot = Join-Path $RepoRoot "ui-packs\alpha-modular"
$OutHtml = Join-Path $RepoRoot "ui-packs\clubos-ui-alpha-locker-wall.html"
$DevIndex = Join-Path $ModRoot "index.html"

function Resolve-OrderedPlugins {
  param(
    [array]$Files,
    [object]$PluginCfg
  )
  $autoDiscover = $true
  if ($null -ne $PluginCfg -and $null -ne $PluginCfg.autoDiscover) {
    $autoDiscover = [bool]$PluginCfg.autoDiscover
  }
  $disabled = @()
  if ($null -ne $PluginCfg -and $null -ne $PluginCfg.disabled) {
    $disabled = @($PluginCfg.disabled | ForEach-Object { [string]$_ })
  }
  $order = @()
  if ($null -ne $PluginCfg -and $null -ne $PluginCfg.order) {
    $order = @($PluginCfg.order | ForEach-Object { [string]$_ })
  }

  $byId = @{}
  foreach ($f in $Files) {
    $id = [System.IO.Path]::GetFileNameWithoutExtension($f.Name)
    $byId[$id] = $f
  }

  $selected = New-Object System.Collections.Generic.List[object]
  $seen = New-Object System.Collections.Generic.HashSet[string]

  $isOff = {
    param($id)
    if ($disabled -contains $id) { return $true }
    if ($null -ne $PluginCfg -and $null -ne $PluginCfg.plugins) {
      $pProp = $PluginCfg.plugins.PSObject.Properties[$id]
      if ($null -ne $pProp -and $null -ne $pProp.Value -and $pProp.Value.enabled -eq $false) {
        return $true
      }
    }
    return $false
  }

  foreach ($id in $order) {
    if ($byId.ContainsKey($id) -and -not (& $isOff $id)) {
      $selected.Add($byId[$id])
      [void]$seen.Add($id)
    }
  }

  if ($autoDiscover) {
    foreach ($f in ($Files | Sort-Object Name)) {
      $id = [System.IO.Path]::GetFileNameWithoutExtension($f.Name)
      if (-not $seen.Contains($id) -and -not (& $isOff $id)) {
        $selected.Add($f)
        [void]$seen.Add($id)
      }
    }
  }

  return $selected.ToArray()
}

function Invoke-AlphaBuild {
  $sw = [System.Diagnostics.Stopwatch]::StartNew()
  $manifestPath = Join-Path $ModRoot "manifest.json"
  if (-not (Test-Path $manifestPath)) { throw "Missing $manifestPath" }

  $manifestRaw = [System.IO.File]::ReadAllText($manifestPath, [System.Text.Encoding]::UTF8)
  $manifest = $manifestRaw | ConvertFrom-Json
  $shell = [System.IO.File]::ReadAllText((Join-Path $ModRoot $manifest.build.shell), [System.Text.Encoding]::UTF8)

  # Load optional plugins/plugins.json registry
  $pluginsDir = Join-Path $ModRoot $manifest.build.pluginsDir
  $pluginCfgPath = Join-Path $pluginsDir "plugins.json"
  $pluginCfg = $null
  if (Test-Path $pluginCfgPath) {
    $pluginCfgRaw = [System.IO.File]::ReadAllText($pluginCfgPath, [System.Text.Encoding]::UTF8)
    $pluginCfg = $pluginCfgRaw | ConvertFrom-Json
  }

  # Clean manifest (without internal "build" section) + runtime plugins config
  $cleanManifestObj = [ordered]@{}
  foreach ($prop in $manifest.PSObject.Properties) {
    if ($prop.Name -ne "build") { $cleanManifestObj[$prop.Name] = $prop.Value }
  }
  if ($null -ne $pluginCfg) {
    $cleanManifestObj["plugins"] = $pluginCfg
  }
  $cleanManifestJson = $cleanManifestObj | ConvertTo-Json -Depth 12

  # Collect styles
  $cssSb = New-Object System.Text.StringBuilder
  $devStyleTags = New-Object System.Text.StringBuilder
  foreach ($rel in $manifest.build.styles) {
    $full = Join-Path $ModRoot ($rel -replace '/', '\')
    if (-not (Test-Path $full)) { throw "Missing style file: $full" }
    [void]$cssSb.AppendLine("/* === $rel === */")
    [void]$cssSb.AppendLine([System.IO.File]::ReadAllText($full, [System.Text.Encoding]::UTF8).Trim())
    [void]$devStyleTags.AppendLine("<link rel=""stylesheet"" href=""./$rel"">")
  }

  # Optional plugin CSS & JS (filtered & ordered via plugins.json)
  $pluginCss = @()
  $pluginJs = @()
  if (Test-Path $pluginsDir) {
    $rawCss = @(Get-ChildItem -Path $pluginsDir -Filter "*.css" -File | Sort-Object Name)
    $rawJs = @(Get-ChildItem -Path $pluginsDir -Filter "*.js" -File | Sort-Object Name)
    $pluginCss = Resolve-OrderedPlugins -Files $rawCss -PluginCfg $pluginCfg
    $pluginJs = Resolve-OrderedPlugins -Files $rawJs -PluginCfg $pluginCfg
    foreach ($pf in $pluginCss) {
      [void]$cssSb.AppendLine("/* === plugins/$($pf.Name) === */")
      [void]$cssSb.AppendLine([System.IO.File]::ReadAllText($pf.FullName, [System.Text.Encoding]::UTF8).Trim())
      [void]$devStyleTags.AppendLine("<link rel=""stylesheet"" href=""./plugins/$($pf.Name)"">")
    }
  }

  # Collect modules (boot runs AFTER plugins; plugin-api runs in both bundle and dev index.html)
  $scriptSb = New-Object System.Text.StringBuilder
  $bootSb = New-Object System.Text.StringBuilder
  $devScriptTags = New-Object System.Text.StringBuilder
  $devBootTags = New-Object System.Text.StringBuilder

  foreach ($mod in $manifest.build.scripts) {
    $full = Join-Path $ModRoot ($mod.file -replace '/', '\')
    if (-not (Test-Path $full)) { throw "Missing module file: $full" }
    if (-not $SkipVerify) {
      node --check $full
      if ($LASTEXITCODE -ne 0) { throw "JS syntax check failed: $($mod.file)" }
    }
    $code = [System.IO.File]::ReadAllText($full, [System.Text.Encoding]::UTF8).Trim()
    if ($mod.id -eq "boot") {
      [void]$bootSb.AppendLine("<script data-module=""boot"">")
      [void]$bootSb.AppendLine($code)
      [void]$bootSb.AppendLine("window.dispatchEvent(new CustomEvent('clubos:ready', { detail: window.ClubOS }));")
      [void]$bootSb.AppendLine("</script>")
      [void]$devBootTags.AppendLine("<script src=""./$($mod.file)"" defer></script>")
    } else {
      [void]$scriptSb.AppendLine("<script data-module=""$($mod.id)"">")
      [void]$scriptSb.AppendLine($code)
      [void]$scriptSb.AppendLine("</script>")
      [void]$devScriptTags.AppendLine("<script src=""./$($mod.file)"" defer></script>")
    }
  }

  # Bundle plugins with error-isolation wrapper
  $pluginSb = New-Object System.Text.StringBuilder
  $devPluginTags = New-Object System.Text.StringBuilder
  foreach ($pf in $pluginJs) {
    if (-not $SkipVerify) {
      node --check $pf.FullName
      if ($LASTEXITCODE -ne 0) { throw "Plugin JS syntax check failed: plugins/$($pf.Name)" }
    }
    $pName = [System.IO.Path]::GetFileNameWithoutExtension($pf.Name)
    $pEsc = $pName.Replace("'", "\'")
    $pCode = [System.IO.File]::ReadAllText($pf.FullName, [System.Text.Encoding]::UTF8).Trim()
    [void]$pluginSb.AppendLine("<script data-plugin=""$pName"">")
    [void]$pluginSb.AppendLine("(function(){try{")
    [void]$pluginSb.AppendLine($pCode)
    [void]$pluginSb.AppendLine("}catch(e){if(window.ClubOS&&window.ClubOS._recordPluginError)window.ClubOS._recordPluginError('$pEsc',e);else console.error('[ClubOS:plugin:$pEsc]',e);}})();")
    [void]$pluginSb.AppendLine("</script>")
    [void]$devPluginTags.AppendLine("<script src=""./plugins/$($pf.Name)"" defer></script>")
  }

  $manifestTag = "<script type=""application/json"" id=""clubos-ui-manifest"">`n$cleanManifestJson`n</script>"

  # Build single-file bundle
  $bundle = $shell.Replace("<!--CLUBOS_STYLES-->", "<style>`n$($cssSb.ToString().TrimEnd())`n</style>")
  $bundle = $bundle.Replace("<!--CLUBOS_MANIFEST-->", $manifestTag)
  $bundle = $bundle.Replace("<!--CLUBOS_SCRIPTS-->", $scriptSb.ToString().TrimEnd())
  $bundle = $bundle.Replace("<!--CLUBOS_PLUGINS-->", $pluginSb.ToString().TrimEnd())
  $bundle = $bundle.Replace("<!--CLUBOS_BOOT-->", $bootSb.ToString().TrimEnd())
  [System.IO.File]::WriteAllText($OutHtml, $bundle, [System.Text.Encoding]::UTF8)

  # Build modular dev index.html
  $devHtml = $shell.Replace("<!--CLUBOS_STYLES-->", $devStyleTags.ToString().TrimEnd())
  $devHtml = $devHtml.Replace("<!--CLUBOS_MANIFEST-->", $manifestTag)
  $devHtml = $devHtml.Replace("<!--CLUBOS_SCRIPTS-->", $devScriptTags.ToString().TrimEnd())
  $devHtml = $devHtml.Replace("<!--CLUBOS_PLUGINS-->", $devPluginTags.ToString().TrimEnd())
  $devHtml = $devHtml.Replace("<!--CLUBOS_BOOT-->", $devBootTags.ToString().TrimEnd())
  [System.IO.File]::WriteAllText($DevIndex, $devHtml, [System.Text.Encoding]::UTF8)

  # Mirror bundle byte-for-byte
  $targets = @(
    (Join-Path $RepoRoot "ui-packs\active.html"),
    (Join-Path $RepoRoot "publish\ClubOS-App\ui-packs\clubos-ui-alpha-locker-wall.html"),
    (Join-Path $RepoRoot "publish\ClubOS-App\ui-packs\active.html"),
    "C:\ALPHA-ClubOS\ui-packs\clubos-ui-alpha-locker-wall.html",
    "C:\ALPHA-ClubOS\ui-packs\active.html",
    (Join-Path $RepoRoot "src\ClubOS.Desktop\bin\Debug\net8.0-windows\ui-packs\clubos-ui-alpha-locker-wall.html"),
    (Join-Path $RepoRoot "src\ClubOS.Desktop\bin\Debug\net8.0-windows\ui-packs\active.html")
  )
  foreach ($t in $targets) {
    $parent = Split-Path -Parent $t
    if (Test-Path $parent) {
      Copy-Item -Path $OutHtml -Destination $t -Force
    }
  }

  $sw.Stop()
  $hash = (Get-FileHash $OutHtml -Algorithm SHA256).Hash
  Write-Host "[Build-AlphaWall] OK in $($sw.ElapsedMilliseconds)ms | modules=$($manifest.build.scripts.Count) plugins=$($pluginJs.Count) | SHA256=$hash" -ForegroundColor Green
}

Invoke-AlphaBuild

if ($Watch) {
  Write-Host "[Build-AlphaWall] Watching $ModRoot for changes (Ctrl+C to stop)..." -ForegroundColor Cyan
  $fsw = New-Object System.IO.FileSystemWatcher $ModRoot
  $fsw.IncludeSubdirectories = $true
  $fsw.EnableRaisingEvents = $true
  $lastBuild = [DateTime]::MinValue
  while ($true) {
    $res = $fsw.WaitForChanged([System.IO.WatcherChangeTypes]::All, 1000)
    if ($res.TimedOut) { continue }
    if ($res.Name -eq "index.html") { continue }
    if (([DateTime]::UtcNow - $lastBuild).TotalMilliseconds -lt 250) { continue }
    Start-Sleep -Milliseconds 150
    try {
      Invoke-AlphaBuild
    } catch {
      Write-Host "[Build-AlphaWall] ERROR: $($_.Exception.Message)" -ForegroundColor Red
    }
    $lastBuild = [DateTime]::UtcNow
  }
}
