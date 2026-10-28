#Requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('linux-x64', 'linux-arm64')][string]$Runtime = 'linux-x64',
    [ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9_-]{0,70}$')]
    [string]$ReleaseId = ([DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ')),
    [string]$TelegramAppUrl = '',
    [string]$SupportUrl = '',
    [string]$MapTileUrl = 'https://tile.openstreetmap.org/{z}/{x}/{y}.png',
    [switch]$RunTests
)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$releaseRoot = Join-Path $repo '.local/production'
$stage = Join-Path $releaseRoot $ReleaseId
$frontendWork = Join-Path $repo ".local/production-build/$ReleaseId/frontend"
if (Test-Path -LiteralPath $stage) { throw 'Release directory already exists. Choose a new ReleaseId; nothing was overwritten.' }
foreach ($url in @($TelegramAppUrl, $SupportUrl, $MapTileUrl)) {
    if ($url -and ($url -notmatch '^https://' -or $url -match '[\r\n]')) { throw 'Public build URLs must use HTTPS.' }
}
$public = @('VITE_TELEGRAM_APP_URL', 'VITE_SUPPORT_URL', 'VITE_MAP_TILE_URL', 'VITE_DEV_PREVIEW')
if (Get-ChildItem Env: | Where-Object { $_.Name -like 'VITE_*' -and $_.Name -notin $public }) {
    throw 'Unexpected VITE_ environment variable. Remove it before publishing; browser configuration must contain only public values.'
}
function Invoke-Checked([string]$Command, [string[]]$Arguments) {
    & $Command @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Command failed (exit $LASTEXITCODE). No deployment was performed." }
}
$overrides = @{
    ASPNETCORE_ENVIRONMENT='Production'; DOTNET_ENVIRONMENT='Production'
    # Design-time SQL generation never connects to this deliberately unusable database.
    ConnectionStrings__DefaultConnection='Host=127.0.0.1;Port=1;Database=publish_only;Username=unused;Timeout=1'
    PODOROZI_PRODUCTION_BUILD='1'; VITE_DEV_PREVIEW='0'
    VITE_TELEGRAM_APP_URL=$TelegramAppUrl; VITE_SUPPORT_URL=$SupportUrl; VITE_MAP_TILE_URL=$MapTileUrl
}
$previous = @{}
New-Item -ItemType Directory -Path $stage -Force | Out-Null
foreach ($name in $overrides.Keys) {
    $previous[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
    [Environment]::SetEnvironmentVariable($name, $overrides[$name], 'Process')
}
Push-Location $repo
try {
    Invoke-Checked dotnet @('tool','restore')
    if ($RunTests) { Invoke-Checked dotnet @('test','PoDorozi/PoDorozi.Tests','--configuration','Release') }
    Invoke-Checked dotnet @('publish','PoDorozi/PoDorozi.Api/PoDorozi.Api.csproj','--configuration','Release','--runtime',$Runtime,'--self-contained','false','-p:UseAppHost=false','--output',"$stage/api")
    $ef = @('--project','PoDorozi/PoDorozi.Infrastructure','--startup-project','PoDorozi/PoDorozi.Api','--configuration','Release')
    Invoke-Checked dotnet (@('ef','migrations','has-pending-model-changes') + $ef)
    Invoke-Checked dotnet (@('ef','migrations','script','0','--idempotent','--output',"$stage/migrations.sql") + $ef)
    $migrations = @(Get-ChildItem 'PoDorozi/PoDorozi.Infrastructure/Persistence/Migrations/*.cs' |
        Where-Object { $_.BaseName -match '^\d{14}_' -and $_.Name -notlike '*.Designer.cs' } |
        Sort-Object Name | ForEach-Object BaseName)
    [IO.File]::WriteAllText("$stage/MIGRATIONS.txt", ($migrations -join "`n") + "`n", [Text.UTF8Encoding]::new($false))
    # Do not run npm ci in the active developer checkout: Windows locks native Vite modules.
    New-Item -ItemType Directory -Path $frontendWork -Force | Out-Null
    Copy-Item frontend/package.json,frontend/package-lock.json,frontend/index.html,frontend/tsconfig.json,frontend/vite.config.ts $frontendWork
    Copy-Item frontend/src,frontend/public $frontendWork -Recurse
    Push-Location $frontendWork
    try {
        Invoke-Checked npm.cmd @('ci','--no-audit','--no-fund')
        if ($RunTests) { Invoke-Checked npm.cmd @('test') }
        Invoke-Checked npm.cmd @('run','build')
    } finally { Pop-Location }
    Copy-Item "$frontendWork/dist" "$stage/web" -Recurse
    Copy-Item deploy/native "$stage/ops" -Recurse
    New-Item -ItemType Directory "$stage/docs" | Out-Null
    Copy-Item docs/production-ubuntu.md,docs/account-deletion.md,docs/osrm-operations.md,docs/telegram-auth-audit.md,docs/driver-offer-sprint.md "$stage/docs"
    foreach ($file in Get-ChildItem "$stage/api" -Recurse -File) {
        if ($file.Name -match '^(appsettings\.Development\.json|secrets\.json|\.env.*|key-.*\.xml)$|\.(pfx|pem|key)$') {
            throw 'Unexpected development/secret file in API publish output. Artifact was not packaged.'
        }
        if ($file.Name -like 'appsettings*.json') {
            $settings = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json -AsHashtable
            if (($settings.ConnectionStrings -and @($settings.ConnectionStrings.Values | Where-Object { $_ }).Count) -or $settings.Telegram.BotToken) {
                throw 'Connection strings or Telegram tokens must not be published in JSON configuration.'
            }
        }
    }
    $revision = (& git rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Cannot determine source revision.' }
    $dirty = [bool](& git status --porcelain)
    $metadata = [ordered]@{releaseId=$ReleaseId; runtime=$Runtime; frameworkDependent=$true; gitRevision=$revision; dirty=$dirty; targetMigration=$migrations[-1]; createdUtc=[DateTime]::UtcNow.ToString('O')}
    [IO.File]::WriteAllText("$stage/release.json", ($metadata | ConvertTo-Json) + "`n", [Text.UTF8Encoding]::new($false))
    $manifest = foreach ($file in Get-ChildItem $stage -Recurse -File | Sort-Object FullName) {
        $relative = [IO.Path]::GetRelativePath($stage, $file.FullName).Replace('\','/')
        '{0}  {1}' -f (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $relative
    }
    [IO.File]::WriteAllText("$stage/SHA256SUMS", ($manifest -join "`n") + "`n", [Text.UTF8Encoding]::new($false))
    $archive = Join-Path $releaseRoot "$ReleaseId.tar.gz"
    Invoke-Checked tar.exe @('-czf',$archive,'-C',$stage,'.')
    $checksum = '{0}  {1}.tar.gz' -f (Get-FileHash $archive -Algorithm SHA256).Hash.ToLowerInvariant(), $ReleaseId
    [IO.File]::WriteAllText("$archive.sha256", $checksum + "`n", [Text.UTF8Encoding]::new($false))
    Write-Host "Release: $ReleaseId ($Runtime); source dirty: $dirty"
    Write-Host "Archive: $archive"
    Write-Host "SHA256: $($checksum.Split(' ')[0])"
    Write-Host "Tests requested: $($RunTests.IsPresent). Review migrations.sql before applying it. Publishing never contacts the VPS or copies a database."
} finally {
    Pop-Location
    foreach ($name in $overrides.Keys) { [Environment]::SetEnvironmentVariable($name, $previous[$name], 'Process') }
}
