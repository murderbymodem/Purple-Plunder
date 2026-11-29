# Downloads the pinned Windows FFmpeg build (packaging/ffmpeg.json): from the mirror release in this repository
# first, then from upstream, verifies its SHA-256 and puts ffmpeg.exe and its license/build information into
# PurplePlunder/Libraries.
#
# Usage (from the repository root):  pwsh scripts/get-ffmpeg.ps1

$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $PSScriptRoot
$Config = Get-Content (Join-Path $Root "packaging/ffmpeg.json") -Raw | ConvertFrom-Json
$Entry = $Config.windows
$Libraries = Join-Path $Root "PurplePlunder/Libraries"
$Stamp = Join-Path $Libraries "ffmpeg-README.txt"

# Already in place from an earlier run (the README records the archive checksum)
if ((Test-Path (Join-Path $Libraries "ffmpeg.exe")) -and (Test-Path $Stamp) -and
    ((Get-Content $Stamp -Raw) -match [regex]::Escape("sha256 $($Entry.sha256)"))) {
    Write-Host "FFmpeg $($Entry.version) is already in $Libraries"
    exit 0
}

$Temp = Join-Path ([System.IO.Path]::GetTempPath()) ("purpleplunder-ffmpeg-" + [guid]::NewGuid())
New-Item -ItemType Directory -Force -Path $Temp, $Libraries | Out-Null
$Archive = Join-Path $Temp $Entry.file

try {
    $Urls = @(
        "https://github.com/$($Config.repository)/releases/download/$($Config.mirrorTag)/$($Entry.file)",
        $Entry.url
    )

    $Downloaded = $false
    foreach ($Url in $Urls) {
        for ($Attempt = 1; $Attempt -le 3 -and -not $Downloaded; $Attempt++) {
            try {
                Write-Host "Downloading $Url"
                Invoke-WebRequest -Uri $Url -OutFile $Archive
                $Actual = (Get-FileHash -Algorithm SHA256 -Path $Archive).Hash.ToLowerInvariant()
                if ($Actual -eq $Entry.sha256) {
                    Write-Host "  checksum OK"
                    $Downloaded = $true
                }
                else {
                    Write-Host "  checksum mismatch: expected $($Entry.sha256), got $Actual"
                    break
                }
            }
            catch {
                Write-Host "  attempt ${Attempt}: $($_.Exception.Message)"
                # Not there: retrying won't help, try the next source
                if ($_.Exception.Response -and [int]$_.Exception.Response.StatusCode -eq 404) { break }
                if ($Attempt -lt 3) { Start-Sleep -Seconds 5 }
            }
        }
        if ($Downloaded) { break }
    }

    if (-not $Downloaded) {
        throw "Could not download FFmpeg $($Entry.version) for Windows with the pinned checksum"
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $Zip = [System.IO.Compression.ZipFile]::OpenRead($Archive)
    try {
        function Extract($Name, $Target) {
            $Item = $Zip.GetEntry($Name)
            if ($null -eq $Item) { throw "$Name is missing in $($Entry.file)" }
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($Item, $Target, $true)
        }

        Extract $Entry.ffmpeg (Join-Path $Libraries "ffmpeg.exe")
        Extract $Entry.license (Join-Path $Libraries "ffmpeg-LICENSE.txt")
        $Readme = Join-Path $Temp "README.txt"
        Extract $Entry.readme $Readme
    }
    finally {
        $Zip.Dispose()
    }

    $Info = "FFmpeg $($Entry.version) for Purple Plunder`n" +
            "Provider: $($Entry.provider)`n" +
            "Archive: $($Entry.file) (sha256 $($Entry.sha256))`n" +
            "Original download: $($Entry.url)`n`n"
    Set-Content -Path $Stamp -Value ($Info + (Get-Content $Readme -Raw)) -NoNewline

    Write-Host "FFmpeg $($Entry.version) is ready in $Libraries"
}
finally {
    Remove-Item -Recurse -Force $Temp -ErrorAction SilentlyContinue
}
