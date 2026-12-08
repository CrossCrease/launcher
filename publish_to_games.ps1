# Copies a published launcher release onto the latest release of every game project, so players who
# find a game's release page can download the launcher there too.
#
# For each CrossCrease game repository named in profiles\*.json (package_feed on github.com/CrossCrease), the latest release gets:
#   crosscrease-launcher-<version>-windows-x64.zip   the launcher ZIP, byte for byte as published
#   crosscrease-launcher-windows-x64.zip             the same file under a fixed name, so
#                                                    <repo>/releases/latest/download/crosscrease-launcher-windows-x64.zip
#                                                    is a link that never needs changing
# Older launcher ZIPs on that release are removed, and both files' lines in its SHA256SUMS.txt are replaced.
# The game's own files and feed are not touched.
#
# Run it after publishing launcher release v<version>, and after publishing each game release.
# Needs the GitHub CLI (gh), signed in with write access to the game repositories.
param(
    [string]$Version,
    [string]$Repository = 'CrossCrease/launcher',
    [string[]]$GameRepository
)
$ErrorActionPreference = 'Stop'

if (-not $Version) {
    $source = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'CrossCrease.cs') -Raw
    if ($source -notmatch 'public const string Version = "([^"]+)"') { throw 'BuildInfo.Version not found.' }
    $Version = $Matches[1]
}
if (-not $GameRepository) {
    $GameRepository = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'profiles') -Filter *.json | ForEach-Object {
        $profile = Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json
        # Only CrossCrease's own repositories. A profile may download from a partner's releases (NHL 27: Faceoff by
        # Puck Peak); the launcher is never uploaded there.
        if ($profile.package_feed -match '^https://github\.com/(CrossCrease/[^/]+)/releases/') { $Matches[1] }
    } | Sort-Object -Unique)
}
if (-not $GameRepository) { throw 'No game repository found in profiles\*.json.' }

function Invoke-Gh {
    & gh @args
    if ($LASTEXITCODE -ne 0) { throw "gh $($args -join ' ') failed ($LASTEXITCODE)." }
}

$zipName = "crosscrease-launcher-$Version-windows-x64.zip"
$fixedName = 'crosscrease-launcher-windows-x64.zip'
$work = Join-Path ([IO.Path]::GetTempPath()) ("crosscrease-launcher-copy-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    # Take the published files, not a new build, and check the ZIP against the published checksum.
    Invoke-Gh release download "v$Version" --repo $Repository --pattern $zipName --pattern SHA256SUMS.txt --dir $work
    $zip = Join-Path $work $zipName
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    $published = Get-Content -LiteralPath (Join-Path $work 'SHA256SUMS.txt') | Where-Object { $_ -match [regex]::Escape($zipName) + '$' }
    if (-not $published -or $published.Split(' ')[0].ToLowerInvariant() -ne $hash) { throw "$zipName does not match the SHA256SUMS.txt of launcher release v$Version." }
    $fixed = Join-Path $work $fixedName
    Copy-Item -LiteralPath $zip -Destination $fixed

    foreach ($repo in $GameRepository) {
        $release = (& gh release view --repo $repo --json tagName,assets | Out-String | ConvertFrom-Json)
        if ($LASTEXITCODE -ne 0 -or -not $release) { Write-Warning "$repo has no published release; skipped."; continue }
        $tag = $release.tagName
        $gameDir = Join-Path $work ($repo -replace '/', '_')
        New-Item -ItemType Directory -Path $gameDir | Out-Null

        $sums = Join-Path $gameDir 'SHA256SUMS.txt'
        $lines = @()
        if ($release.assets.name -contains 'SHA256SUMS.txt') {
            Invoke-Gh release download $tag --repo $repo --pattern SHA256SUMS.txt --dir $gameDir
            $lines = @(Get-Content -LiteralPath $sums | Where-Object { $_.Trim() -and $_ -notmatch 'crosscrease-launcher-' })
        }
        $lines += "$hash  $zipName"
        $lines += "$hash  $fixedName"
        [IO.File]::WriteAllText($sums, (($lines | ForEach-Object { $_.TrimEnd() }) -join "`n") + "`n", [Text.Encoding]::ASCII)

        Invoke-Gh release upload $tag $zip $fixed $sums --repo $repo --clobber
        foreach ($old in $release.assets.name | Where-Object { $_ -match '^crosscrease-launcher-.+-windows-x64\.zip$' -and $_ -ne $zipName }) {
            Invoke-Gh release delete-asset $tag $old --repo $repo --yes
        }
        "$repo ${tag}: launcher $Version attached"
    }
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
