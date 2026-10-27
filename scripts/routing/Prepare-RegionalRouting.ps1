[CmdletBinding()]
param(
    [string]$PbfPath,
    [uri]$SourceUrl,
    [string]$OutputRoot = (Join-Path $PSScriptRoot '../../.local/routing'),
    [switch]$PreflightOnly
)
$ErrorActionPreference = 'Stop'
# This script NEVER runs a full-country download, edits PostgreSQL, or processes
# routing data on a 4 GB shared production host. Prepare on a separate workstation.
$engineText = & docker info --format '{{json .}}' 2>$null
if ($LASTEXITCODE -ne 0) { throw 'Docker Engine is unavailable. Start Docker on a preparation workstation. No data has been processed.' }
$engine = $engineText | ConvertFrom-Json
$root = [IO.Path]::GetFullPath($OutputRoot)
$drive = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($root))
function Convert-RoutingMemory([string]$Text) {
    $match=[regex]::Match($Text.Trim(),'^([0-9.]+)\s*(B|kB|MB|GB|KiB|MiB|GiB)$')
    if(!$match.Success){throw 'Cannot verify current Docker memory usage.'}
    $units=@{B=1;kB=1000;MB=1000000;GB=1000000000;KiB=1024;MiB=1MB;GiB=1GB}
    return [double]::Parse($match.Groups[1].Value,[cultureinfo]::InvariantCulture)*$units[$match.Groups[2].Value]
}
$currentUsage=& docker stats --no-stream --format '{{.MemUsage}}'
if($LASTEXITCODE -ne 0){throw 'Cannot verify current container memory pressure.'}
$otherBytes=0;foreach($usage in $currentUsage){$otherBytes+=Convert-RoutingMemory (($usage -split '/')[0])}
$estimatedAvailable=$engine.MemTotal-$otherBytes-1GB
$summary = [ordered]@{ EngineMemoryGiB = [math]::Round($engine.MemTotal / 1GB, 2); CPUs = $engine.NCPU; OutputFreeGiB = [math]::Round($drive.AvailableFreeSpace / 1GB, 2); PreparationLimitGiB = 3; RuntimeLimitMiB = 640; MeasuredPreprocessingPeak = $null; MeasuredRuntimePeak = $null }
$summary.EstimatedAvailableAfterExistingContainersGiB=[math]::Round($estimatedAvailable/1GB,2)
$summary | ConvertTo-Json
if ($PreflightOnly) { return }
if ($engine.MemTotal -lt 6GB -or $estimatedAvailable -lt 3584MB -or $engine.NCPU -lt 2 -or $drive.AvailableFreeSpace -lt 8GB) { throw 'Prepare off-box: require Docker VM >=6 GiB RAM, >=3.5 GiB estimated headroom, >=2 CPUs and >=8 GiB free staging space. Do not build on the shared 4 GB VPS.' }
if ($IsWindows -and (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory*1KB -lt 4GB) { throw 'The Windows preparation host needs at least 4 GiB of free physical memory.' }
if (!$PbfPath -or !$SourceUrl -or $SourceUrl.Scheme -ne 'https' -or $SourceUrl.UserInfo.Length -gt 0 -or $SourceUrl.Host -notin @('extract.bbbike.org','download.bbbike.org')) { throw 'Supply a locally downloaded, trusted HTTPS BBBike custom regional PBF and its source URL without credentials.' }
$inputFile = Get-Item -LiteralPath $PbfPath
if ($inputFile.PSIsContainer -or $inputFile.Length -gt 64MB -or $inputFile.Length -lt 1KB) { throw 'Only a small regional .osm.pbf (1 KiB–64 MiB) is accepted. Never use the Ukraine dataset.' }
$estimatedPeak = 512MB + 24 * $inputFile.Length
$estimatedDisk = 1GB + 40 * $inputFile.Length
Write-Output ("Conservative estimates before processing: RAM {0:N0} MiB; staging peak {1:N0} MiB. These are estimates, not measurements." -f ($estimatedPeak/1MB),($estimatedDisk/1MB))
if ($estimatedPeak -gt 2560MB) { throw 'Conservative preprocessing estimate exceeds safe preparation headroom. Use a smaller verified regional extract.' }
New-Item -ItemType Directory -Path $root -Force | Out-Null
$staging = Join-Path $root ('build-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $staging | Out-Null
Copy-Item -LiteralPath $inputFile.FullName -Destination (Join-Path $staging 'lviv.osm.pbf')
$dockerContext = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../deploy/routing'))
& docker build --target runtime -t podorozi-osrm:pinned-20261027 $dockerContext
if ($LASTEXITCODE -ne 0) { throw 'Runtime image build failed.' }
& docker build --target prepare -t podorozi-osrm-prepare:pinned-20261027 $dockerContext
if ($LASTEXITCODE -ne 0) { throw 'Preparation image build failed.' }
$vmMemory=& docker run --rm --network none --memory 64m --memory-swap 64m --cpus 0.1 --entrypoint cat podorozi-osrm:pinned-20261027 /proc/meminfo
if($LASTEXITCODE -ne 0){throw 'Cannot measure available Docker host memory.'}
$availableLine=$vmMemory | Where-Object {$_ -match '^MemAvailable:'}
$availableMatch=[regex]::Match(($availableLine -join ''),'\d+')
if(!$availableMatch.Success -or [long]$availableMatch.Value*1KB -lt 3584MB){throw 'Docker host currently lacks 3.5 GiB available memory; stop preparation and use another machine.'}
$checks = & docker run --rm --network none --memory 256m --memory-swap 256m --cpus 1 podorozi-osrm-prepare:pinned-20261027 osrm-routed --help
if ($LASTEXITCODE -ne 0 -or ($checks -join "`n") -notmatch 'disable-feature-dataset') { throw 'Pinned image does not support the required runtime options; do not prepare incompatible data.' }
function Invoke-Stage([string]$Stage, [string]$Memory = '3g', [string]$Cpu = '2') {
    $containerName = 'podorozi-routing-prep-' + [guid]::NewGuid().ToString('N')
    $command = if ($Stage -eq 'acceptance') { '/usr/local/bin/routing-acceptance' } else { '/opt/podorozi/prepare-stage.sh' }
    $arguments = @('run','--name',$containerName,'--network','none','--memory',$Memory,'--memory-swap',$Memory,'--cpus',$Cpu,'--pids-limit','128','--cap-drop','ALL','--security-opt','no-new-privileges:true')
    if ($Stage -eq 'acceptance') {
        $arguments += @('--read-only','--tmpfs','/tmp:size=32m,noexec,nosuid','--mount',"type=bind,source=$staging,target=/data,readonly",'--mount',"type=bind,source=$staging/metrics,target=/metrics",'--entrypoint',$command,'podorozi-osrm:pinned-20261027')
    } else { $arguments += @('--read-only','--tmpfs','/tmp:size=128m,noexec,nosuid','--mount',"type=bind,source=$staging,target=/data",'--entrypoint',$command,'podorozi-osrm-prepare:pinned-20261027',$Stage) }
    try {
        $stageOutput = & docker @arguments 2>&1
        $stageExit = $LASTEXITCODE
        $state = (& docker inspect --format '{{json .State}}' $containerName) | ConvertFrom-Json
        $stageOutput | Set-Content -LiteralPath (Join-Path $staging "metrics/$Stage-container-output.txt") -Encoding utf8
        $state | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $staging "metrics/$Stage-container-state.json") -Encoding utf8
        if ($stageExit -ne 0 -or $state.OOMKilled) { throw "Stage $Stage failed or exceeded its isolated memory cap. Existing deployed data is untouched. See $staging for diagnostics." }
        return $stageOutput
    } finally {
        # Only the exact randomly named container created above is removed. No
        # volume pruning, filesystem recursive deletion or database reset.
        & docker rm $containerName 2>$null | Out-Null
    }
}
$bbox = (Invoke-Stage 'inspect' '256m' '1') -join ''
$numbers = [regex]::Matches($bbox,'-?\d+(?:\.\d+)?') | ForEach-Object { [double]::Parse($_.Value,[cultureinfo]::InvariantCulture) }
if ($numbers.Count -ne 4) { throw 'Cannot verify actual regional bounds from osmium fileinfo.' }
$sourceTimestamp=[DateTimeOffset]::MinValue
$timestampText=(Get-Content -LiteralPath (Join-Path $staging 'metrics/osm-data-timestamp.txt') -Raw).Trim()
if(![DateTimeOffset]::TryParse($timestampText,[ref]$sourceTimestamp) -or $sourceTimestamp -lt [DateTimeOffset]::UtcNow.AddDays(-45) -or $sourceTimestamp -gt [DateTimeOffset]::UtcNow.AddDays(1)){throw 'Cannot verify a recent regional source snapshot (<=45 days). Obtain a fresh extract with OSM timestamps; preparation date alone is not map freshness.'}
$west,$south,$east,$north = $numbers
if ($west -gt 23.35 -or $south -gt 49.40 -or $east -lt 24.60 -or $north -lt 50.30 -or ($east-$west)*($north-$south) -gt 2.5) { throw 'Extract must cover the buffered Lviv region [23.35,49.40,24.60,50.30] without covering a large country. Obtain a proper custom regional extract.' }
Invoke-Stage 'refs' '3g' '1' | Out-Null
foreach ($stage in @('extract','partition','customize')) { Invoke-Stage $stage | Set-Content -LiteralPath (Join-Path $staging "metrics/$stage.log") -Encoding utf8 }
$files = Get-ChildItem -LiteralPath $staging -File -Filter 'lviv.osrm*'
$bytes = ($files | Measure-Object Length -Sum).Sum
if ($bytes -gt 2GB) { throw 'Prepared graph exceeds the regional disk budget. Do not raise the VPS memory cap; reduce the supported region or move OSRM to another host.' }
Invoke-Stage 'acceptance' '640m' '0.75' | Set-Content -LiteralPath (Join-Path $staging 'metrics/acceptance.log') -Encoding utf8
$peakFiles = Get-ChildItem -LiteralPath (Join-Path $staging 'metrics') -Filter '*cgroup-peak-bytes.txt'
if ($peakFiles.Count -lt 5) { throw 'Missing measured memory peaks: dataset is not approved for deployment.' }
$peaks = @{}; foreach ($file in $peakFiles) { $peaks[$file.BaseName] = [long](Get-Content -LiteralPath $file.FullName -Raw).Trim() }
$diskPeaks=@{};foreach($file in Get-ChildItem -LiteralPath (Join-Path $staging 'metrics') -Filter '*-disk-peak-bytes.txt'){$diskPeaks[$file.BaseName]=[long](Get-Content -LiteralPath $file.FullName -Raw).Trim()}
$manifest = [ordered]@{ CreatedUtc = [DateTimeOffset]::UtcNow.ToString('O'); Source = $SourceUrl.GetLeftPart([UriPartial]::Path); InputSha256 = (Get-FileHash -LiteralPath $inputFile.FullName -Algorithm SHA256).Hash; InputBytes = $inputFile.Length; OsmDataTimestamp = $sourceTimestamp.ToString("O"); VerifiedBounds = $numbers; EstimatedPeakBytes = $estimatedPeak; EstimatedDiskPeakBytes = $estimatedDisk; SampledDiskPeaks = $diskPeaks; MeasuredCgroupPeaks = $peaks; OutputBytes = $bytes; Algorithm = 'MLD'; OsrmVersion = (Get-Content -LiteralPath (Join-Path $staging 'metrics/osrm-version.txt') -Raw).Trim(); RuntimeImageId = (& docker image inspect --format '{{.Id}}' podorozi-osrm:pinned-20261027); Files = @($files | ForEach-Object { @{Name=$_.Name;Bytes=$_.Length;Sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash} }); Acceptance = 'Passed regional smoke routes under 640 MiB / 0.75 CPU; load acceptance still required on target VPS' }
$manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $staging 'manifest.json') -Encoding utf8
Write-Output "Accepted preparation directory: $staging"
Write-Output 'Transfer this complete versioned directory and the matching runtime image. Never overwrite a mounted live dataset in place. Benchmark mixed API/PostgreSQL load before rollout.'
