param([string]$Out = 'dist')

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$destination = if ([IO.Path]::IsPathRooted($Out)) { $Out } else { Join-Path $root $Out }
$generated = Join-Path $root 'work\build-classic'
New-Item -ItemType Directory -Force -Path $destination, $generated | Out-Null
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$names = @('System', 'System.Core', 'System.Xml', 'System.Drawing', 'System.Runtime.Serialization',
    'System.Security', 'PresentationCore', 'PresentationFramework', 'WindowsBase', 'System.Xaml')
$references = foreach ($name in $names) {
    $assembly = Get-ChildItem 'C:\Windows\Microsoft.NET\assembly\GAC_MSIL' -Filter "$name.dll" -Recurse | Select-Object -First 1
    if (!$assembly) { $assembly = Get-ChildItem 'C:\Windows\Microsoft.NET\assembly' -Filter "$name.dll" -Recurse | Select-Object -First 1 }
    if (!$assembly) { throw "Missing assembly: $name" }
    '/r:' + $assembly.FullName
}
$version = (Get-Content (Join-Path $root 'version.txt') -Raw).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid classic version' }
$versionFile = Join-Path $generated 'AppVersion.cs'
@"
namespace TimePlanner.Core {
    public static class AppVersion {
        public const string Number = "$version";
        public const string EditionTag = "classic";
        public const string EditionLabel = "经典版";
        public const string Display = "版本 $version 经典版";
    }
}
"@ | Set-Content -LiteralPath $versionFile -Encoding UTF8
$manifest = Join-Path $generated 'app.manifest'
@'
<?xml version="1.0" encoding="utf-8"?>
<assembly manifestVersion="1.0" xmlns="urn:schemas-microsoft-com:asm.v1">
  <assemblyIdentity version="1.0.0.0" name="TimePlanner.app" />
  <trustInfo xmlns="urn:schemas-microsoft-com:asm.v2">
    <security><requestedPrivileges><requestedExecutionLevel level="asInvoker" uiAccess="false" /></requestedPrivileges></security>
  </trustInfo>
  <compatibility xmlns="urn:schemas-microsoft-com:compatibility.v1">
    <application><supportedOS Id="{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}" /></application>
  </compatibility>
  <application xmlns="urn:schemas-microsoft-com:asm.v3">
    <windowsSettings>
      <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/pm</dpiAware>
      <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">permonitorv2,permonitor,system</dpiAwareness>
    </windowsSettings>
  </application>
</assembly>
'@ | Set-Content -LiteralPath $manifest -Encoding UTF8
$common = @('/nologo', '/noconfig', '/langversion:5', '/codepage:65001', '/platform:anycpu',
    '/optimize+', '/warn:4', "/win32manifest:$manifest", "/win32icon:$root\assets\app.ico")
$core = @(Get-ChildItem "$root\src\Core\*.cs" | ForEach-Object { $_.FullName }) + $versionFile
$app = @(Get-ChildItem "$root\src\App\*.cs" | ForEach-Object { $_.FullName })
$widget = @(Get-ChildItem "$root\src\Widget\*.cs" | ForEach-Object { $_.FullName })
$resources = @("/resource:$root\assets\potato-mine.obj,TimePlanner.PotatoMine.obj",
    "/resource:$root\assets\potato-mine.mtl,TimePlanner.PotatoMine.mtl")
$frames = @(Get-ChildItem "$root\assets\potato-boom\b*.png" | Sort-Object Name)
if ($frames.Count -ne 30) { throw 'Expected 30 original explosion frames' }
foreach ($frame in $frames) { $resources += '/resource:' + $frame.FullName + ',TimePlanner.PotatoBoom.' + $frame.Name }
& $compiler $common /target:winexe "/out:$destination\TimePlanner.exe" $references $resources $core $app
if ($LASTEXITCODE -ne 0) { throw 'Main compilation failed' }
& $compiler $common /target:winexe "/out:$destination\TimePlanner.Widget.exe" $references $core $widget
if ($LASTEXITCODE -ne 0) { throw 'Widget compilation failed' }
Write-Host "Classic $version built: $destination"
