param(
    [string] $Dotnet = 'dotnet',
    [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $revision = git -C $root rev-parse --short HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось определить версию поставки.' }
    $OutputDirectory = Join-Path $root "artifacts/release/$revision"
}
$destination = New-Item -ItemType Directory -Force -Path $OutputDirectory
$server = Join-Path $destination.FullName 'server'
$windows = Join-Path $destination.FullName 'windows'
if ((Test-Path $server) -or (Test-Path $windows)) {
    throw 'Каталог уже содержит сборку. Укажите пустой каталог через -OutputDirectory.'
}

Push-Location $root
try {
    & $Dotnet publish src/Justice.Web -c Release --self-contained false -o $server
    if ($LASTEXITCODE -ne 0) { throw 'Сборка сервера завершилась ошибкой.' }
    & $Dotnet publish src/Justice.Desktop -c Release -r win-x64 --self-contained false -o $windows
    if ($LASTEXITCODE -ne 0) { throw 'Сборка клиента завершилась ошибкой.' }

    Copy-Item (Join-Path $root 'docs/operations.md') $server
    Copy-Item (Join-Path $root 'src/Justice.Desktop/README.md') $windows
    Compress-Archive -Path (Join-Path $server '*') -DestinationPath (Join-Path $destination.FullName 'Justice.Server.zip')
    Compress-Archive -Path (Join-Path $windows '*') -DestinationPath (Join-Path $destination.FullName 'Justice.Windows-x64.zip')
    Write-Output $destination.FullName
} finally {
    Pop-Location
}
