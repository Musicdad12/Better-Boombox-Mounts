param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Derail Valley',[string]$OutputDir="$PSScriptRoot\..\..\outputs\BetterBoomboxMounts")
$ErrorActionPreference='Stop'
$m=Join-Path $GamePath 'DerailValley_Data\Managed'
$compiler='C:\Program Files\Unity\Hub\Editor\2019.4.40f1\Editor\Data\Tools\Roslyn\csc.exe'
$refs=@('mscorlib.dll','netstandard.dll','System.dll','System.Core.dll','Assembly-CSharp.dll','DV.CabControls.Spec.dll','DV.Interaction.dll','DV.Utils.dll','DV.Common.dll','DV.Layers.dll','UnityEngine.CoreModule.dll','UnityEngine.PhysicsModule.dll','UnityEngine.IMGUIModule.dll','Newtonsoft.Json.dll','UnityModManager\UnityModManager.dll','UnityModManager\0Harmony.dll')
New-Item -ItemType Directory -Force $OutputDir | Out-Null
$args2=@('/nologo','/target:library','/langversion:7.3','/nostdlib+','/optimize+',"/out:$OutputDir\BetterBoomboxMounts.dll")
$args2 += $refs | ForEach-Object { "/reference:$m\$_" }
$args2 += "$PSScriptRoot\Main.cs"
& $compiler @args2
if($LASTEXITCODE -ne 0){throw "Compiler failed: $LASTEXITCODE"}


