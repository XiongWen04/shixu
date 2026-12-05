param([string]$PublicConfigPath, [string]$OutputPath)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
if (-not $OutputPath) { $OutputPath = Join-Path $projectRoot 'dist\shixu-web' }
$OutputPath = [IO.Path]::GetFullPath($OutputPath)
if (-not $PublicConfigPath) { $PublicConfigPath = Join-Path $projectRoot '拾序\sync-config.json' }
$config = Get-Content -LiteralPath $PublicConfigPath -Raw -Encoding UTF8 | ConvertFrom-Json
if ($config.projectUrl -notmatch '^https://[a-z0-9]{20}\.supabase\.co/?$' -or $config.publishableKey -notmatch '^sb_publishable_[A-Za-z0-9_-]{20,}$') { throw 'Only a standard Supabase URL and publishable client key may be included.' }
if (Test-Path -LiteralPath $OutputPath) {
    if (@(Get-ChildItem -LiteralPath $OutputPath -Force).Count -gt 0) { throw 'OutputPath must be new or empty. Use a fresh folder.' }
} else { New-Item -ItemType Directory -Path $OutputPath -Force | Out-Null }
$files = @('index.html','style.css','app.mjs','core.mjs','api.mjs','storage.mjs','sw.js','_headers')
foreach ($file in $files) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination (Join-Path $OutputPath $file) }
New-Item -ItemType Directory -Path (Join-Path $OutputPath 'assets') | Out-Null
foreach ($file in @('logo.png','login.png','login-logo.png')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot ('assets\' + $file)) -Destination (Join-Path $OutputPath ('assets\' + $file)) }
$public = [ordered]@{ projectUrl = $config.projectUrl.TrimEnd('/'); publishableKey = $config.publishableKey }
[IO.File]::WriteAllText((Join-Path $OutputPath 'config.json'), ($public | ConvertTo-Json -Compress), (New-Object Text.UTF8Encoding($false)))
Write-Output ('Static site ready: ' + $OutputPath)
