[CmdletBinding()]
param([Parameter(Mandatory)][string]$DatasetDirectory,[switch]$CheckLoadedImage)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($DatasetDirectory)
$manifest=Get-Content -LiteralPath (Join-Path $root 'manifest.json') -Raw | ConvertFrom-Json
if($manifest.Algorithm -ne 'MLD' -or !$manifest.Files -or !$manifest.MeasuredCgroupPeaks){throw 'Missing measured MLD acceptance manifest.'}
if($manifest.InputBytes -gt 64MB -or $manifest.OutputBytes -gt 2GB){throw 'Dataset exceeds the reviewed small-VPS budget.'}
$bounds=$manifest.VerifiedBounds
if($bounds.Count -ne 4 -or $bounds[0] -gt 23.35 -or $bounds[1] -gt 49.40 -or $bounds[2] -lt 24.60 -or $bounds[3] -lt 50.30 -or ($bounds[2]-$bounds[0])*($bounds[3]-$bounds[1]) -gt 2.5){throw 'Unverified regional coverage.'}
if(!$manifest.OsmDataTimestamp -or [DateTimeOffset]::Parse($manifest.OsmDataTimestamp) -lt [DateTimeOffset]::UtcNow.AddDays(-45)){throw 'Regional source snapshot is missing or older than 45 days. Build a fresh version.'}
if(!$manifest.SampledDiskPeaks){throw 'Missing sampled intermediate disk peaks.'}
foreach($entry in $manifest.SampledDiskPeaks.PSObject.Properties){if([long]$entry.Value -gt 4GB){throw 'Preprocessing exceeded the reviewed disk budget.'}}
foreach($field in @('extract-cgroup-peak-bytes','partition-cgroup-peak-bytes','customize-cgroup-peak-bytes','runtime-cgroup-peak-bytes')){
    $value=$manifest.MeasuredCgroupPeaks.$field
    $cap=if($field -eq 'runtime-cgroup-peak-bytes'){640MB}else{3GB}
    if(!$value -or [long]$value -gt $cap){throw "Unverified or over-budget peak: $field"}
}
foreach($file in $manifest.Files){
    if($file.Name -notmatch '^lviv\.osrm(?:\.[A-Za-z0-9_-]+)?$'){throw 'Unsafe or unexpected dataset filename.'}
    $path=Join-Path $root $file.Name
    if(!(Test-Path -LiteralPath $path -PathType Leaf) -or (Get-Item -LiteralPath $path).Length -ne $file.Bytes -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $file.Sha256){throw "Dataset integrity check failed: $($file.Name)"}
}
if($CheckLoadedImage){$image=& docker image inspect --format '{{.Id}}' podorozi-osrm:pinned-20261027;if($LASTEXITCODE -ne 0 -or $image.Trim() -ne $manifest.RuntimeImageId.Trim()){throw 'Load the EXACT matching runtime image from the preparation machine; do not mix graph/image versions or CPU architectures.'}}
'Artifact hashes and recorded preparation measurements pass. This does not replace mixed-load/OOM acceptance on the destination VPS.'
