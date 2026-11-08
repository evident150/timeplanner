param()

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$repo = Split-Path -Parent $root
$version = (Get-Content (Join-Path $root 'version.txt') -Raw).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid classic version' }
$dist = Join-Path $root 'work\release-classic'
& (Join-Path $PSScriptRoot 'build-classic.ps1') -Out $dist
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$names = @('System', 'System.Core', 'System.Runtime.Serialization', 'PresentationCore', 'PresentationFramework', 'WindowsBase', 'System.Xaml')
$references = foreach ($name in $names) {
    $assembly = Get-ChildItem 'C:\Windows\Microsoft.NET\assembly\GAC_MSIL' -Filter "$name.dll" -Recurse | Select-Object -First 1
    if (!$assembly) { $assembly = Get-ChildItem 'C:\Windows\Microsoft.NET\assembly' -Filter "$name.dll" -Recurse | Select-Object -First 1 }
    if (!$assembly) { throw "Missing assembly: $name" }
    '/r:' + $assembly.FullName
}
foreach ($test in @('PlanningSmoke', 'ReminderSmoke')) {
    $source = Join-Path $PSScriptRoot ($test + '.cs')
    & $compiler /nologo /noconfig /langversion:5 /codepage:65001 /target:exe "/out:$dist\$test.exe" "/r:$dist\TimePlanner.exe" $references $source
    if ($LASTEXITCODE -ne 0) { throw "$test compilation failed" }
    & (Join-Path $dist ($test + '.exe'))
    if ($LASTEXITCODE -ne 0) { throw "$test failed" }
}
$exe = Join-Path $repo 'exe'
$package = Join-Path $repo "outputs\TimePlanner-$version-classic"
if (Test-Path -LiteralPath $package) { throw "Package directory already exists: $package" }
New-Item -ItemType Directory -Force -Path $exe | Out-Null
New-Item -ItemType Directory -Path $package | Out-Null
foreach ($name in @('TimePlanner.exe', 'TimePlanner.Widget.exe')) {
    Copy-Item -LiteralPath (Join-Path $dist $name) -Destination (Join-Path $exe $name) -Force
    Copy-Item -LiteralPath (Join-Path $dist $name) -Destination (Join-Path $package $name)
}
Copy-Item -LiteralPath (Join-Path $repo 'CHANGELOG.md') -Destination (Join-Path $exe 'CHANGELOG.md') -Force
foreach ($name in @('README.md', '使用说明.txt', '启动时间规划.cmd', 'CHANGELOG.md')) {
    $source = Join-Path $exe $name
    if (Test-Path -LiteralPath $source) { Copy-Item -LiteralPath $source -Destination (Join-Path $package $name) }
}
$zip = Join-Path $repo "outputs\TimePlanner-$version-classic.zip"
if (Test-Path -LiteralPath $zip) { throw "Archive already exists: $zip" }
Compress-Archive -LiteralPath $package -DestinationPath $zip
Write-Host "Validated classic package: $zip"
