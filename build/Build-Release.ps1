<#
Builds the installer and the portable ZIP into dist/. Needs the .NET SDK, the Visual Studio C++
tools for the architecture and Inno Setup 6.
-TestInstaller builds only an installer with its own id and name from the files published last.
#>
param(
    [ValidateSet('x64', 'arm64')][string]$Arch = 'x64',
    [string]$Version,
    [switch]$TestInstaller,
    [string]$Output = "$PSScriptRoot/../dist"
)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot/.."
$Version = if ($Version) { $Version } else { ([xml](Get-Content "$root/Directory.Build.props")).Project.PropertyGroup.Version }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version '$Version' is not of the form 1.2.3" }
New-Item -ItemType Directory $Output -Force | Out-Null
$Output = Resolve-Path $Output
$files = "$root/artifacts/release-$Arch"
if (-not $TestInstaller) {
if (Test-Path $files) { Remove-Item $files -Recurse -Force }

# Native AOT finds the C++ linker through vswhere.
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
foreach ($p in @{ Project = 'Dockwright.Agent'; Target = $files }, @{ Project = 'Dockwright.Settings'; Target = "$files/Settings" }) {
    dotnet publish "$root/src/$($p.Project)" -c Release -r "win-$Arch" -o $p.Target "-p:Version=$Version" --nologo -v quiet
    if ($LASTEXITCODE) { throw "publishing $($p.Project) failed" }
}
Get-ChildItem $files -Recurse -Filter *.pdb | Remove-Item
Copy-Item "$root/LICENSE" "$files/LICENSE.txt"
}

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 is not installed' }
$test = if ($TestInstaller) { "/DTest", "/FDockwright-Test-Setup-$Arch" } else { @() }
& $iscc /Qp @test "/DVersion=$Version" "/DArch=$Arch" "/DSource=$files" "/DOutput=$Output" "$PSScriptRoot/Dockwright.iss"
if ($LASTEXITCODE) { throw 'building the installer failed' }

if ($TestInstaller) { return }

$zip = "$Output/Dockwright-Portable-$Arch.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive "$files/*" $zip
Get-ChildItem $Output -Filter "*-$Arch.*" | ForEach-Object { '{0}  {1:N1} MB' -f $_.Name, ($_.Length / 1MB) }
