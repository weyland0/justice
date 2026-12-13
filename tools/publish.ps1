param([string]$Dotnet='dotnet',[string]$OutputDirectory)
$ErrorActionPreference='Stop'
$arguments=@((Join-Path $PSScriptRoot 'publish.py'),'--dotnet',$Dotnet)
if($OutputDirectory){$arguments+=@('--output',$OutputDirectory)}
python @arguments
if($LASTEXITCODE -ne 0){throw 'Сборка поставки завершилась ошибкой.'}
