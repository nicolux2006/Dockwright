<#
Signs and publishes the draft that the release workflow created for a tag. Runs on the maintainer's
computer, so the signing key never has to leave it. Needs the GitHub CLI.
#>
param([Parameter(Mandatory)][string]$Version, [string]$NotesFile)
$ErrorActionPreference = 'Stop'
$tag = "v$Version"
$repo = 'nicolux2006/Dockwright'
$names = 'Dockwright-Setup-x64.exe', 'Dockwright-Setup-arm64.exe', 'Dockwright-Portable-x64.zip', 'Dockwright-Portable-arm64.zip'

$release = gh release view $tag -R $repo --json isDraft,assets | ConvertFrom-Json
if ($LASTEXITCODE) { throw "there is no release $tag" }
if (-not $release.isDraft) { throw "$tag is already published" }
$missing = $names | Where-Object { $_ -notin $release.assets.name }
if ($missing) { throw "files missing in the draft: $missing" }

$folder = Join-Path ([IO.Path]::GetTempPath()) "dockwright-release-$PID"
New-Item -ItemType Directory $folder | Out-Null
try {
    gh release download $tag -R $repo -D $folder -p 'Dockwright-Setup-*.exe'
    if ($LASTEXITCODE) { throw 'download failed' }
    foreach ($file in Get-ChildItem $folder -Filter *.exe) {
        if ($file.VersionInfo.FileVersion.Trim() -notlike "$Version*") { throw "$($file.Name) has version $($file.VersionInfo.FileVersion)" }
    }
    & "$PSScriptRoot/New-UpdateManifest.ps1" -Version $Version -Folder $folder
    gh release upload $tag -R $repo --clobber "$folder/update.json" "$folder/update.json.sig"
    if ($LASTEXITCODE) { throw 'upload failed' }
    $notes = if ($NotesFile) { '--notes-file', $NotesFile } else { @() }
    gh release edit $tag -R $repo --draft=false --latest @notes
    if ($LASTEXITCODE) { throw 'publishing failed' }
}
finally { Remove-Item $folder -Recurse -Force }
