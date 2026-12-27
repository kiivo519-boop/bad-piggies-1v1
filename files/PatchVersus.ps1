# Patches a COPY of the game's Assembly-CSharp.dll so that it calls the 1v1 mod. Writes only to OutDir.
param([Parameter(Mandatory=$true)][string]$Managed,[Parameter(Mandatory=$true)][string]$Mod,[Parameter(Mandatory=$true)][string]$Cecil,[Parameter(Mandatory=$true)][string]$OutDir)
$ErrorActionPreference='Stop'
if((Get-FileHash -LiteralPath "$Managed\Assembly-CSharp.dll" -Algorithm SHA256).Hash -ne 'E18BBF86AAB3763A6543C507A94CA53B61451FACCE186C6A5B5D87394574374B'){throw 'This is not the original game version the mod was made for (or it is already modified).'}
# Loading from bytes also works for files that Windows marked as downloaded.
[void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes($Cecil))
$game=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((New-Object IO.MemoryStream(,[IO.File]::ReadAllBytes("$Managed\Assembly-CSharp.dll"))))
$modAssembly=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((New-Object IO.MemoryStream(,[IO.File]::ReadAllBytes($Mod))))
$module=$game.MainModule; $op=[Mono.Cecil.Cil.OpCodes]
$hooks=$modAssembly.MainModule.Types | Where-Object FullName -eq 'BadPiggiesVersus.Hooks'
function Hook($name){ $m=$hooks.Methods | Where-Object Name -eq $name; if(!$m){throw "Hook $name missing"}; $module.ImportReference($m) }
function Method($type,$name,$count){
  $t=$module.Types | Where-Object Name -eq $type
  $m=@($t.Methods | Where-Object { $_.Name -eq $name -and $_.Parameters.Count -eq $count })
  if($m.Count -ne 1 -or !$m[0].HasBody){throw "Unexpected $type.$name/$count ($($m.Count))"}
  $m[0]
}
# Prefix: if the hook returns true, skip the original void method.
function Guard($method,$hook,$loads){
  if($method.ReturnType.FullName -ne 'System.Void'){throw "Guard on non-void $($method.FullName)"}
  $il=$method.Body.GetILProcessor(); $first=$method.Body.Instructions[0]
  foreach($l in $loads){ $il.InsertBefore($first,$il.Create($l)) }
  $il.InsertBefore($first,$il.Create($op::Call,(Hook $hook)))
  $il.InsertBefore($first,$il.Create($op::Brfalse,$first))
  $il.InsertBefore($first,$il.Create($op::Ret))
}
# Replaces matching instructions; the object reference(s) already on the stack are consumed by the hook.
function Swap($method,$match,$hook,$pushThis,$expectedCount){
  $il=$method.Body.GetILProcessor()
  $found=@($method.Body.Instructions | Where-Object $match)
  if($found.Count -ne $expectedCount){throw "$($method.FullName): $($found.Count) matches for $hook, expected $expectedCount"}
  foreach($i in $found){
    if($pushThis){ $il.InsertBefore($i,$il.Create($op::Ldarg_0)); $prev=$i.Previous
      foreach($j in $method.Body.Instructions){ if($j.Operand -eq $i){$j.Operand=$prev} } }
    $i.OpCode=$op::Call; $i.Operand=(Hook $hook)
  }
}
$awake=Method 'GameManager' 'Awake' 0
$il=$awake.Body.GetILProcessor(); $il.InsertBefore($awake.Body.Instructions[0],$il.Create($op::Call,(Hook 'Initialize')))
$save=Method 'DeviceInfo' 'get_PersistentDataPath' 0
$save.Body.Instructions.Clear(); $il=$save.Body.GetILProcessor()
$il.Append($il.Create($op::Call,(Hook 'GetSavePath'))); $il.Append($il.Create($op::Ret))
Guard (Method 'LevelManager' 'SetGameState' 1) 'BlockState' @($op::Ldarg_1)
Guard (Method 'LevelManager' 'ReceiveUIEvent' 1) 'BlockUi' @($op::Ldarg_1)
Guard (Method 'BasePart' 'ProcessTouch' 0) 'BlockTouch' @($op::Ldarg_0)
Guard (Method 'BasePart' 'ProcessTouch' 1) 'BlockTouchAt' @($op::Ldarg_0,$op::Ldarg_1)
Guard (Method 'Contraption' 'ActivateAllPoweredParts' 0) 'BlockEngines' @($op::Ldarg_0)
Guard (Method 'Contraption' 'AutoAlign' 1) 'KeepFacing' @($op::Ldarg_1)
Guard (Method 'Contraption' 'SaveContraption' 0) 'InArena' @()
Guard (Method 'TNT' 'Explode' 0) 'BlockExplode' @($op::Ldarg_0)
Guard (Method 'Balloon' 'Pop' 0) 'BlockPop' @($op::Ldarg_0)
Guard (Method 'Goal' 'OnTriggerEnter' 1) 'InArena' @()
$loaded=Method 'LevelManager' 'OnDataLoaded' 0
$il=$loaded.Body.GetILProcessor(); $first=$loaded.Body.Instructions[0]
$il.InsertBefore($first,$il.Create($op::Ldarg_0)); $il.InsertBefore($first,$il.Create($op::Call,(Hook 'BeforeLevel')))
$selector=Method 'PartSelector' 'SetParts' 1
$il=$selector.Body.GetILProcessor(); $first=$selector.Body.Instructions[0]
$orderField=($module.Types | Where-Object Name -eq 'PartSelector').Fields | Where-Object Name -eq 'm_partOrder'
$il.InsertBefore($first,$il.Create($op::Ldarg_0)); $il.InsertBefore($first,$il.Create($op::Ldfld,$orderField)); $il.InsertBefore($first,$il.Create($op::Call,(Hook 'PartOrder')))
$count=Method 'LevelManager' 'GetPartTypeCount' 1
$il=$count.Body.GetILProcessor(); $first=$count.Body.Instructions[0]
$il.InsertBefore($first,$il.Create($op::Call,(Hook 'InArena'))); $il.InsertBefore($first,$il.Create($op::Brfalse,$first))
$il.InsertBefore($first,$il.Create($op::Ldarg_1)); $il.InsertBefore($first,$il.Create($op::Call,(Hook 'Stock'))); $il.InsertBefore($first,$il.Create($op::Ret))
Swap (Method 'BasePart' 'OnCollisionEnter' 1) { $_.Operand -and "$($_.Operand)" -match '::get_ConnectedComponent' } 'Component' $false 2
foreach($wheel in @(@('MotorWheel',1),@('MonsterWheel',1),@('StickyWheel',2))){
  Swap (Method $wheel[0] 'FixedUpdate' 0) { "$($_.Operand)" -match 'Vector3::get_forward' } 'WheelForward' $true $wheel[1]
  Swap (Method $wheel[0] 'Update' 0) { $_.OpCode -eq $op::Ldc_R4 -and $_.Operand -eq -360 } 'WheelTurn' $true 1
}
Swap (Method 'MotorWheel' 'FixedUpdate' 0) { "$($_.Operand)" -match 'Transform::get_right' } 'WheelRight' $true 1
$zoom=Method 'IngameCamera' 'AutoZoom' 2
$box=@($zoom.Body.Instructions | Where-Object { "$($_.Operand)" -match 'Contraption::BoundingBox' })
if($box.Count -ne 1){throw 'Unexpected AutoZoom'}
$il=$zoom.Body.GetILProcessor(); $il.InsertAfter($box[0],$il.Create($op::Call,(Hook 'ExpandView')))
$game.Write("$OutDir\Assembly-CSharp.dll"); $game.Dispose(); $modAssembly.Dispose()
'PATCHED'
