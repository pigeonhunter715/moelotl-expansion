[CmdletBinding()]
param([string]$ConfigPath = (Join-Path $PSScriptRoot '../build.local.json'), [ValidateSet('1.6','1.7')][string]$GameVersion = '1.6', [switch]$Functional, [switch]$CoreOnly, [switch]$ReleasePackage)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$config = Get-Content -LiteralPath $ConfigPath -Raw | ConvertFrom-Json
$runtime = Join-Path $repo 'artifacts/runtime'
if ($ReleasePackage) { $runtime = Join-Path $repo 'artifacts/runtime-release' }
$exe = 'RimWorldWin64.exe'
if ($GameVersion -eq '1.7') { $runtime += '17'; $exe = 'RimWorld.exe' }
$game = Join-Path $runtime 'game'
$save = Join-Path $runtime 'save'
if ($CoreOnly) {
    $sourceSave = $save
    $save = Join-Path $runtime 'save-core-only'
    New-Item -ItemType Directory -Force -Path (Join-Path $save 'Config') | Out-Null
    foreach ($file in @('ModsConfig.xml', 'Prefs.xml')) {
        $source = Join-Path $sourceSave ('Config/' + $file)
        if (Test-Path -LiteralPath $source) { Copy-Item -LiteralPath $source -Destination (Join-Path $save ('Config/' + $file)) -Force }
    }
    $coreModsPath = Join-Path $save 'Config/ModsConfig.xml'
    [xml]$coreMods = Get-Content -LiteralPath $coreModsPath -Raw
    foreach ($entry in @($coreMods.SelectNodes('/ModsConfigData/activeMods/li'))) {
        if ($entry.InnerText -match '^ludeon\.rimworld\.(royalty|ideology|biotech|anomaly|odyssey)$') { $entry.ParentNode.RemoveChild($entry) | Out-Null }
    }
    # Retain known expansions so RimWorld does not enable them as newly installed DLC.
    $coreMods.Save($coreModsPath)
}
# This script uses a prepared, isolated game directory. Never use a player's game directory.
if (-not (Test-Path -LiteralPath (Join-Path $game $exe))) { throw "Prepare the isolated $GameVersion game under $game first." }
$running = Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($exe)) -ErrorAction SilentlyContinue | Where-Object Path -eq (Join-Path $game $exe)
if ($running) { throw 'Close the previous isolated test process before rebuilding.' }
$testMod = Join-Path $game 'Mods/MXRuntimeTests'
New-Item -ItemType Directory -Force -Path (Join-Path $testMod 'About'), (Join-Path $testMod 'Assemblies'), (Join-Path $save 'Config') | Out-Null
'<ModMetaData><name>MoeLotl Expansion Isolated Tests</name><author>local test harness</author><packageId>pigeonhunter715.moelotl.expansion.tests</packageId><supportedVersions><li>1.6</li><li>1.7</li></supportedVersions><loadAfter><li>pigeonhunter715.moelotl.expansion</li></loadAfter></ModMetaData>' | Set-Content -LiteralPath (Join-Path $testMod 'About/About.xml') -Encoding utf8
. (Join-Path $PSScriptRoot 'references.ps1')
$references = @(Get-GameReferences $config $GameVersion)
$references += Join-Path $game "Mods/MoeLotlExpansion/$GameVersion/Assemblies/MoeLotlExpansion.dll"
$argsCompile = @('/noconfig', '/nologo', '/nostdlib+', '/target:library', '/langversion:latest', '/warnaserror+', ('/out:' + (Join-Path $testMod 'Assemblies/MXRuntimeTests.dll')))
$argsCompile += $references | ForEach-Object { '/reference:' + $_ }
$argsCompile += Join-Path $repo 'Tests/RuntimeSmoke.cs'
$argsCompile += Join-Path $repo 'Tests/RuntimeFunctional.cs'
& $config.compilerPath @argsCompile
if ($LASTEXITCODE -ne 0) { throw 'Smoke harness compilation failed.' }
$modsPath = Join-Path $save 'Config/ModsConfig.xml'
$prefsPath = Join-Path $save 'Config/Prefs.xml'
if (Test-Path -LiteralPath $prefsPath) {
    [xml]$prefs = Get-Content -LiteralPath $prefsPath -Raw
    $prefs.PrefsData.runInBackground = 'True'; $prefs.PrefsData.volumeMaster = '0'; $prefs.PrefsData.uiScale = '1'; $prefs.Save($prefsPath)
}
[xml]$mods = Get-Content -LiteralPath $modsPath -Raw
if (-not ($mods.ModsConfigData.activeMods.li -contains 'pigeonhunter715.moelotl.expansion.tests')) {
    $entry = $mods.CreateElement('li'); $entry.InnerText = 'pigeonhunter715.moelotl.expansion.tests'; $mods.ModsConfigData.activeMods.AppendChild($entry) | Out-Null; $mods.Save($modsPath)
}
$result = Join-Path $save 'mx-smoke.txt'
if (Test-Path -LiteralPath $result) { Move-Item -LiteralPath $result -Destination (Join-Path $save ('mx-smoke-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '.txt')) }
$engineLog = Join-Path $runtime 'smoke.log'
if (Test-Path -LiteralPath $engineLog) { Move-Item -LiteralPath $engineLog -Destination (Join-Path $runtime ('smoke-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '.log')) }
$launchArgs = @('-quicktest', '-mx-smoke', '-screen-width', '1280', '-screen-height', '900', '-screen-fullscreen', '0', ('-savedatafolder="' + $save + '"'), '-logFile', ('"' + (Join-Path $runtime 'smoke.log') + '"'))
if ($Functional) { $launchArgs[1] = '-mx-functional' }
$process = Start-Process -FilePath (Join-Path $game $exe) -ArgumentList $launchArgs -WorkingDirectory $game -WindowStyle Hidden -PassThru
$process.Id | Set-Content -LiteralPath (Join-Path $runtime 'process-id.txt')
Write-Output ('Started isolated smoke test PID ' + $process.Id + '; result: ' + $result)
