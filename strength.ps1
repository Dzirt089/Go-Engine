<#
.SYNOPSIS
    Повторяемый замер силы уровня ИИ против эталонного KataGo Human SL.

.DESCRIPTION
    Обёртка над режимом --strength приложения Desktop. Аргументы передаются как есть:
    --size, --level, --profile, --games, --seed, --max-visits, --eigen-threads, --out.
    Эталонные модели и архив KataGo лежат в models/reference.

.EXAMPLE
    ./strength.ps1 --size 13 --level Kyu15 --profile rank_15k --games 2
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $root 'src/GoEngine.App.Desktop/GoEngine.App.Desktop.csproj'

& dotnet run --project $project -- --strength @args
exit $LASTEXITCODE
