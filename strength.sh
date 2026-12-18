#!/usr/bin/env bash
# Повторяемый замер силы уровня ИИ против эталонного KataGo Human SL.
# Обёртка над режимом --strength приложения Desktop; аргументы передаются как есть.
# Пример: ./strength.sh --size 13 --level Kyu15 --profile rank_15k --games 2
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec dotnet run --project "$root/src/GoEngine.App.Desktop/GoEngine.App.Desktop.csproj" -- --strength "$@"
