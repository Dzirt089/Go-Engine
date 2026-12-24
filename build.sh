#!/usr/bin/env bash
# Локальная проверочная сборка Go Engine под Windows, macOS и Linux.
#
# Публикует самодостаточные сборки в каталог artifacts, предварительно прогоняя тесты.
# Это локальная проверка, а не релизный конвейер: установщик Windows, архивы, APK и метка
# OfficialBuild собирает .github/workflows/build.yml (см. docs/00-setup.md и docs/06).
# Использование: ./build.sh [win-x64] [osx-x64] [osx-arm64] [linux-x64]
# Переменная VERSION необязательна: передаёт -p:Version=<значение>.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
src="$root/src"
artifacts="$root/artifacts"

runtimes=("$@")
if [ ${#runtimes[@]} -eq 0 ]; then
  runtimes=(win-x64 osx-x64 osx-arm64 linux-x64)
fi

echo "Go Engine: проверка тестов"
dotnet test "$src/GoEngine.sln" --nologo

host_rid="$(dotnet --info | awk '/^[[:space:]]*RID:/ {print $2; exit}')"

for rid in "${runtimes[@]}"; do
  output="$artifacts/$rid"

  echo "Go Engine: сборка $rid"
  publish_args=(
    "$src/GoEngine.App.Desktop/GoEngine.App.Desktop.csproj"
    -c Release -r "$rid" --self-contained true
    -p:DebugType=none -p:DebugSymbols=false
    -o "$output" --nologo
  )
  if [ -n "${VERSION:-}" ]; then
    publish_args+=("-p:Version=${VERSION}")
  fi
  dotnet publish "${publish_args[@]}"

  # Проверка запуска возможна только на своей системе: проверочный режим не открывает окно.
  # Группировка условия явная: linux-x64 — запасной вариант для Linux-хостов,
  # у которых dotnet --info сообщает иной RID (например, дистрибутив-специфичный).
  if [ "$rid" = "$host_rid" ] || { [ "$rid" = "linux-x64" ] && [ "$(uname -s)" = "Linux" ]; }; then
    echo "Go Engine: проверка $rid"
    "$output/GoEngine.App.Desktop" --smoke
  else
    echo "Go Engine: $rid собрана; запуск проверяется на целевой системе"
  fi
done

echo "Go Engine: сборки готовы в $artifacts"