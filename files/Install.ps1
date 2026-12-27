# Делает отдельную копию игры с режимом 1 на 1. Исходная игра не меняется.
param([string]$Game,[string]$Destination)
$ErrorActionPreference='Stop'
try {
    if(!$Game){
        Add-Type -AssemblyName System.Windows.Forms
        $dialog=New-Object Windows.Forms.OpenFileDialog
        $dialog.Title='Покажи, где лежит BadPiggies.exe'; $dialog.Filter='Bad Piggies|BadPiggies.exe'
        if($dialog.ShowDialog() -ne 'OK'){throw 'Игра не выбрана.'}
        $Game=Split-Path -Parent $dialog.FileName
    }
    $Game=[IO.Path]::GetFullPath($Game).TrimEnd('\')
    if(!(Test-Path -LiteralPath "$Game\BadPiggies.exe") -or !(Test-Path -LiteralPath "$Game\BadPiggies_Data\Managed\Assembly-CSharp.dll")){throw "Здесь нет Bad Piggies: $Game"}
    if(!$Destination){$Destination=Join-Path (Split-Path -Parent $Game) 'BadPiggies-1v1'}
    $Destination=[IO.Path]::GetFullPath($Destination).TrimEnd('\')
    $update=Test-Path -LiteralPath "$Destination\BadPiggies_Data\Managed\BadPiggiesVersus.dll"
    if($update){ foreach($p in Get-Process BadPiggies -ErrorAction SilentlyContinue){ if($p.Path -and $p.Path.StartsWith("$Destination\",[StringComparison]::OrdinalIgnoreCase)){throw 'Сначала закрой игру из папки BadPiggies-1v1.'} } }
    elseif(Test-Path -LiteralPath $Destination){throw "Папка уже есть: $Destination. Переименуй или убери её и запусти установку снова."}
    if("$Destination\".StartsWith("$Game\",[StringComparison]::OrdinalIgnoreCase)){throw 'Нельзя ставить внутрь папки игры.'}
    # Сначала проверяем и готовим мод: если версия игры не та, копия даже не создаётся.
    $work=Join-Path ([IO.Path]::GetTempPath()) ('bp1v1-'+[Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory $work | Out-Null
    & "$PSScriptRoot\PatchVersus.ps1" -Managed "$Game\BadPiggies_Data\Managed" -Mod "$PSScriptRoot\BadPiggiesVersus.dll" -Cecil "$PSScriptRoot\Mono.Cecil.dll" -OutDir $work | Out-Null
    if($update){ Write-Host 'Мод уже стоит, обновляю его. Сохранения не трогаю.' } else {
        Write-Host 'Копирую игру...'
        New-Item -ItemType Directory $Destination | Out-Null
        foreach($item in 'BadPiggies.exe','BadPiggies_Data'){ Copy-Item -LiteralPath "$Game\$item" -Destination $Destination -Recurse }
    }
    Copy-Item -LiteralPath "$work\Assembly-CSharp.dll","$PSScriptRoot\BadPiggiesVersus.dll" -Destination "$Destination\BadPiggies_Data\Managed" -Force
    Remove-Item -LiteralPath $work -Recurse
    Write-Host "ГОТОВО. Запускай: $Destination\BadPiggies.exe" -ForegroundColor Green
} catch { Write-Host "ОШИБКА: $_" -ForegroundColor Red; exit 1 }
