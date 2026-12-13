param([Parameter(Mandatory=$true)][string]$ServerUrl)
$ErrorActionPreference='Stop'
$uri=[Uri]$ServerUrl
if(-not $uri.IsAbsoluteUri -or $uri.Scheme -ne 'https' -or $uri.UserInfo -or $uri.AbsolutePath -ne '/' -or $uri.Query -or $uri.Fragment){throw 'Укажите корневой HTTPS-адрес сервера.'}
if(Get-Process -Name Justice.Desktop -ErrorAction SilentlyContinue){throw 'Закройте Justice перед установкой или обновлением.'}
if(-not(Get-Command dotnet -ErrorAction SilentlyContinue)){throw 'Сначала установите .NET Desktop Runtime 10 x64.'}
if(-not((dotnet --list-runtimes) -match 'Microsoft.WindowsDesktop.App 10\.')){throw 'Требуется .NET Desktop Runtime 10 x64.'}
$root=Join-Path $env:LOCALAPPDATA 'Justice';$destination=Join-Path $root 'app';$previous=Join-Path $root 'app.previous';$stage=Join-Path $root ('install-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $stage | Out-Null
try {
 Copy-Item (Join-Path $PSScriptRoot '*') $stage -Recurse -Force
 if(Test-Path $destination){if(Test-Path $previous){Remove-Item $previous -Recurse -Force};Move-Item $destination $previous}
 Move-Item $stage $destination
 @{serverUrl=$uri.AbsoluteUri.TrimEnd('/')} | ConvertTo-Json | Set-Content (Join-Path $root 'settings.json') -Encoding UTF8
 $shell=New-Object -ComObject WScript.Shell
 foreach($folder in @([Environment]::GetFolderPath('Desktop'),[Environment]::GetFolderPath('Programs'))){$shortcut=$shell.CreateShortcut((Join-Path $folder 'Justice.lnk'));$shortcut.TargetPath=Join-Path $destination 'Justice.Desktop.exe';$shortcut.WorkingDirectory=$destination;$shortcut.Save()}
 Write-Output ('Justice установлена: '+$destination)
} finally {if(Test-Path $stage){Remove-Item $stage -Recurse -Force}}
