#!/usr/bin/env python3
"""Вычисляет версию и Android versionCode из тега релизной вехи.

Формат вехи — vX.Y.N: version=X.Y.N, versionCode = X*1_000_000 + Y*10_000 + N.
Y занимает два разряда (0..99), N — четыре (1..9999), поэтому младшие компоненты
не перекрывают старшие и код строго растёт вместе с версией: иначе Android
не поставит обновление поверх установленного пакета.
Запуск: python3 android_version_code.py v0.2.138
Вывод — строки version=..., tag=..., code=... для $GITHUB_OUTPUT.
"""
import re
import sys

# Только целые без ведущих нулей: по версии приложение сравнивает себя с выпуском.
TAG_RE = re.compile(r"\Av(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\Z")
MAX_Y = 99
MAX_N = 9999
MAX_VERSION_CODE = 2_147_483_647


def compute(tag):
    """Возвращает версию без префикса v и versionCode для тега vX.Y.N."""
    match = TAG_RE.match(tag)
    if match is None:
        raise ValueError(
            f"Тег должен быть в формате vX.Y.N (например v0.2.138), получен: '{tag}'. "
            "Для ручного запуска укажите тег в поле tag: пустое поле подставляет имя ветки."
        )

    x, y, n = (int(group) for group in match.groups())

    if y > MAX_Y or n < 1 or n > MAX_N:
        raise ValueError(
            "versionCode по схеме X*1_000_000 + Y*10_000 + N требует "
            f"0 <= Y <= {MAX_Y} и 1 <= N <= {MAX_N}: тег {tag}."
        )

    code = x * 1_000_000 + y * 10_000 + n

    if code <= 0:
        raise ValueError(f"versionCode должен быть положительным: тег {tag} даёт {code}.")

    if code > MAX_VERSION_CODE:
        raise ValueError(
            "versionCode не помещается в int Android (максимум "
            f"{MAX_VERSION_CODE}): тег {tag} даёт {code}."
        )

    return tag[1:], code


def main():
    if len(sys.argv) != 2:
        print(
            "Ожидается ровно один аргумент — тег релиза в формате vX.Y.N.",
            file=sys.stderr,
        )
        raise SystemExit(1)

    tag = sys.argv[1]
    try:
        version, code = compute(tag)
    except ValueError as error:
        print(str(error), file=sys.stderr)
        raise SystemExit(1) from None

    print(f"version={version}")
    print(f"tag={tag}")
    print(f"code={code}")


if __name__ == "__main__":
    main()
