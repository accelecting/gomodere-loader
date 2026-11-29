param([string]$Destination = (Join-Path (Get-Location) 'GomodereLoader'))
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$headers = @{ 'User-Agent' = 'GomodereLoader-Downloader/1.0' }
$release = Invoke-RestMethod -Uri 'https://api.github.com/repos/accelecting/gomodere-loader/releases/latest' -Headers $headers
$asset = @($release.assets | Where-Object name -eq 'gomodere-loader-win-x86.zip')
$hashAsset = @($release.assets | Where-Object name -eq 'gomodere-loader-win-x86.zip.sha256')
if ($asset.Count -ne 1 -or $hashAsset.Count -ne 1) { throw 'Release ZIP/checksum is missing.' }
$prefix = 'https://github.com/accelecting/gomodere-loader/releases/download/'
if (-not $asset[0].browser_download_url.StartsWith($prefix) -or -not $hashAsset[0].browser_download_url.StartsWith($prefix)) { throw 'Unexpected asset origin.' }
$checksumResponse = Invoke-WebRequest -UseBasicParsing -Uri $hashAsset[0].browser_download_url -Headers $headers
$checksumText = if ($checksumResponse.Content -is [byte[]]) { [Text.Encoding]::ASCII.GetString($checksumResponse.Content) } else { [string]$checksumResponse.Content }
$checksum = [regex]::Match($checksumText, '^\s*([a-fA-F0-9]{64})\s+gomodere-loader-win-x86\.zip\s*$')
if (-not $checksum.Success) { throw 'Malformed checksum.' }
$expected = $checksum.Groups[1].Value
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$archive = Join-Path $Destination 'gomodere-loader-win-x86.zip'
Invoke-WebRequest -UseBasicParsing -Uri $asset[0].browser_download_url -Headers $headers -OutFile $archive
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected) { throw 'Archive checksum mismatch.' }
Write-Host "Verified download: $archive"
Write-Host 'Extract the archive and open GomodereLoader.exe manually.'
