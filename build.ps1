<#
.SYNOPSIS
    Локальная проверочная сборка Go Engine под Windows, macOS и Linux.

.DESCRIPTION
    Публикует самодостаточные сборки приложения под четыре платформы (те же RID, что собирает
    CI) в каталог artifacts и проверяет, что тесты зелёные. Это локальная проверка, а не
    релизный конвейер: установщик Windows, архивы, APK и метка OfficialBuild собирает
    .github/workflows/build.yml (см. docs/00-setup.md и docs/06-release-and-quality.md).

.PARAMETER Runtime
    Идентификаторы систем для сборки. По умолчанию win-x64, osx-x64, osx-arm64, linux-x64.

.PARAMETER Version
    Необязательная версия сборки (-p:Version). Пусто — версия проекта по умолчанию.

.EXAMPLE
    ./build.ps1
    ./build.ps1 -Runtime win-x64
#>
[CmdletBinding()]
param(
    [string[]] $Runtime = @('win-x64', 'osx-x64', 'osx-arm64', 'linux-x64'),
    [string] $Version = ''
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$artifacts = Join-Path $root 'artifacts'

Write-Host 'Go Engine: проверка тестов'
dotnet test (Join-Path $src 'GoEngine.sln') --nologo
if ($LASTEXITCODE -ne 0) { throw 'Тесты не прошли: сборка остановлена.' }

foreach ($rid in $Runtime) {
    $output = Join-Path $artifacts $rid

    Write-Host "Go Engine: сборка $rid"
    $publishArgs = @(
        (Join-Path $src 'GoEngine.App.Desktop/GoEngine.App.Desktop.csproj'),
        '-c', 'Release', '-r', $rid, '--self-contained', 'true',
        '-p:DebugType=none', '-p:DebugSymbols=false',
        '-o', $output, '--nologo'
    )
    if ($Version) { $publishArgs += "-p:Version=$Version" }
    dotnet publish @publishArgs
    if ($LASTEXITCODE -ne 0) { throw "Сборка $rid не удалась." }

    # Проверка, что приложение запускается: проверочный режим не открывает окно.
    Write-Host "Go Engine: проверка $rid"
    $exe = if ($rid -like 'win-*') { Join-Path $output 'GoEngine.App.Desktop.exe' } else { Join-Path $output 'GoEngine.App.Desktop' }

    if ($rid -like 'win-*') {
        & $exe --smoke
        if ($LASTEXITCODE -ne 0) { throw "Проверка $rid не прошла." }
    }
    else {
        Write-Host "Go Engine: $rid собрана; запуск проверяется на целевой системе"
    }
}

Write-Host "Go Engine: сборки готовы в $artifacts"