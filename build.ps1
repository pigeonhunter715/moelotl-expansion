[CmdletBinding()]
param(
    [string]$ConfigPath = (Join-Path $PSScriptRoot 'build.local.json'),
    [ValidateSet('1.6','1.7')][string]$GameVersion = '1.6',
    [switch]$RunTests
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $ConfigPath)) {
    throw 'Copy build.example.json to build.local.json and configure your own dependency paths.'
}
$config = Get-Content -LiteralPath $ConfigPath -Raw | ConvertFrom-Json
if (-not $config.compilerPath -or -not (Test-Path -LiteralPath $config.compilerPath -PathType Leaf)) {
    throw 'Configure compilerPath for Roslyn csc.exe.'
}
. (Join-Path $PSScriptRoot 'tools/references.ps1')
$references = @(Get-GameReferences $config $GameVersion)
foreach ($path in $references) { if (-not (Test-Path -LiteralPath $path)) { throw "Missing reference: $path" } }
$outputDir = Join-Path $PSScriptRoot "$GameVersion/Assemblies"
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null
$assemblyPath = Join-Path $outputDir 'MoeLotlExpansion.dll'
$sourceFiles = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Source') -Recurse -Filter '*.cs' -File | Where-Object { $_.FullName.Replace([char]92, [char]47) -notmatch '/(obj|bin)/' } | Sort-Object FullName | Select-Object -ExpandProperty FullName)
$compilerArgs = @('/noconfig', '/nologo', '/nostdlib+', '/target:library', '/langversion:latest', '/optimize+', '/deterministic+', '/warn:4', '/warnaserror+', "/out:$assemblyPath")
$compilerArgs += $references | ForEach-Object { "/reference:$_" }
$compilerArgs += $sourceFiles
& $config.compilerPath @compilerArgs
if ($LASTEXITCODE -ne 0) { throw 'Mod compilation failed.' }
Write-Output "Built $assemblyPath"

if ($RunTests) {
    $testDir = Join-Path $PSScriptRoot 'artifacts/tests'
    New-Item -ItemType Directory -Force -Path $testDir | Out-Null
    $testExe = Join-Path $testDir 'MedicineRulesTests.exe'
    $testArgs = @('/noconfig', '/nologo', '/nostdlib+', '/target:exe', '/langversion:latest', '/warnaserror+', "/out:$testExe")
    $testArgs += @('mscorlib.dll', 'System.dll', 'System.Core.dll') | ForEach-Object { "/reference:$(Join-Path $config.frameworkReferenceDir $_)" }
    $testArgs += @( (Join-Path $PSScriptRoot 'Source/Core/MedicineRules.cs'), (Join-Path $PSScriptRoot 'Tests/MedicineRulesTests.cs') )
    & $config.compilerPath @testArgs
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw 'Medicine rule tests failed.' }
}
