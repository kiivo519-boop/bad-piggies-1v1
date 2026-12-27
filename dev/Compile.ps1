# Compiles src into files\BadPiggiesVersus.dll. -Game is an untouched Bad Piggies folder.
param([Parameter(Mandatory=$true)][string]$Game)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot; $managed="$Game\BadPiggies_Data\Managed"
$refs='mscorlib','System','System.Core','UnityEngine','Assembly-CSharp' | ForEach-Object { "/reference:$managed\$_.dll" }
$art=Get-ChildItem "$root\src\art\*.png" | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
$sources=Get-ChildItem "$root\src\*.cs" | ForEach-Object FullName
& "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe" /nologo /noconfig /utf8output /codepage:65001 /target:library /platform:x86 /nostdlib+ /optimize+ "/out:$root\files\BadPiggiesVersus.dll" $refs $art $sources
if($LASTEXITCODE){throw 'Compilation failed'}
'COMPILED'
