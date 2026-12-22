<#
Writes update.json (version and hash of every installer) and its signature update.json.sig.
The private key comes from the environment variable UPDATE_SIGNING_KEY (PEM) or from a file.
#>
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$Folder = "$PSScriptRoot/../dist",
    [string]$KeyFile = "$HOME/.dockwright/update-signing-key.pem"
)
$ErrorActionPreference = 'Stop'
$pem = if ($env:UPDATE_SIGNING_KEY) { $env:UPDATE_SIGNING_KEY } else { Get-Content $KeyFile -Raw }
$key = [Security.Cryptography.ECDsa]::Create()
$key.ImportFromPem($pem)

# The program only trusts this key; anything else would be a release nobody can update to.
$expected = [regex]::Match((Get-Content "$PSScriptRoot/../src/Dockwright.Agent/Updater.cs" -Raw), 'PublicKey = "([^"]+)"').Groups[1].Value
if ([Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo()) -ne $expected) { throw 'The signing key does not belong to the public key in Updater.cs' }

$files = @(Get-ChildItem $Folder -Filter 'Dockwright-Setup-*.exe' | ForEach-Object {
        [ordered]@{ name = $_.Name; sha256 = (Get-FileHash $_ -Algorithm SHA256).Hash; size = $_.Length }
    })
if (-not $files) { throw "no installers in $Folder" }
$json = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json ([ordered]@{ version = $Version; files = $files }) -Depth 4))
[IO.File]::WriteAllBytes((Join-Path (Resolve-Path $Folder) 'update.json'), $json)
[IO.File]::WriteAllText((Join-Path (Resolve-Path $Folder) 'update.json.sig'), [Convert]::ToBase64String($key.SignData($json, 'SHA256')))
"signed update.json for $Version with $($files.Count) installers"
