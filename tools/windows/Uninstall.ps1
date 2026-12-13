param([switch]$KeepConfiguration)
$ErrorActionPreference='Stop'
if(Get-Process -Name Justice.Desktop -ErrorAction SilentlyContinue){throw 'Закройте Justice перед удалением.'}
$root=Join-Path $env:LOCALAPPDATA 'Justice'
foreach($folder in @([Environment]::GetFolderPath('Desktop'),[Environment]::GetFolderPath('Programs'))){$shortcut=Join-Path $folder 'Justice.lnk';if(Test-Path $shortcut){Remove-Item $shortcut -Force}}
foreach($name in @('app','app.previous')){$path=Join-Path $root $name;if(Test-Path $path){Remove-Item $path -Recurse -Force}}
if(-not $KeepConfiguration -and (Test-Path $root)){Remove-Item $root -Recurse -Force}
Write-Output 'Justice удалена. Серверная история сохранена.'
