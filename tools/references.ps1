function Get-GameReferences {
    param($Config, [ValidateSet('1.6','1.7')]$GameVersion)
    if ($GameVersion -eq '1.7') {
        $root = $Config.rimWorld17Dir
        $harmony = $Config.harmony17Dll
        $names = @('System.Private.CoreLib', 'System.Runtime', 'System.Collections', 'System.Linq',
                   'System.Reflection.Primitives', 'mscorlib', 'netstandard', 'UnityStubs',
                   'Waylith.UnityCompat', 'Waylith', 'RimWorld', 'Brutal.Core.Maths')
    } else {
        $root = $Config.rimWorldManagedDir
        $harmony = $Config.harmonyDll
        $names = @('UnityEngine.CoreModule', 'UnityEngine.IMGUIModule', 'UnityEngine.TextRenderingModule',
                   'UnityEngine.ScreenCaptureModule', 'netstandard')
        foreach ($file in @('mscorlib.dll', 'System.dll', 'System.Core.dll')) {
            Join-Path $Config.frameworkReferenceDir $file
        }
    }
    if (-not $root -or -not $harmony) { throw "Configure game and Harmony paths for $GameVersion." }
    foreach ($name in ($names + 'Assembly-CSharp')) { Join-Path $root "$name.dll" }
    $Config.axolotlDll
    $Config.rigorMortisDll
    $harmony
}
