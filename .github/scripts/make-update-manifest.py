#!/usr/bin/env python3
"""Собирает update.json — манифест обновления для приложения.

Манифест это публичный контракт: приложение читает его по постоянному адресу
releases/download/latest/update.json и по нему решает, нужно ли обновление.
Ссылки указывают на версионированный тег, поэтому скачивание не «переедет» на другую сборку.
Запуск: VERSION=... TAG=... REPO=... python3 make-update-manifest.py dist
"""
import hashlib
import json
import os
import sys
from datetime import datetime, timezone
from pathlib import Path

# Ключ платформы (его знает приложение) → точные шаблоны имени файла. Плейсхолдер {suffix} —
# необязательный версионный суффикс (-vX.Y.Z): имена latest его не содержат. Сравнение имён
# точное, а не по окончанию строки: иначе old-GoEngine-Setup-vX.Y.Z.exe сошёл бы за установщик.
# Для Android имя подписанного APK задаёт ApplicationId com.goengine.app и суффикс -Signed
# (docs/06-release-and-quality.md); неподписанный пакет в манифест не попадает вовсе.
PLATFORMS = {
    "win-x64": ["GoEngine-Setup{suffix}.exe"],
    "android": ["com.goengine.app{suffix}-Signed.apk"],
    "linux-x64": ["go-engine-linux-x64{suffix}.tar.gz"],
    "osx-x64": ["go-engine-osx-x64{suffix}.tar.gz"],
    "osx-arm64": ["go-engine-osx-arm64{suffix}.tar.gz"],
}

REQUIRED_ENV = ("VERSION", "TAG", "REPO")


def read_metadata():
    """Читает обязательные VERSION, TAG, REPO и падает, если хоть одно пустое.

    Пустые поля дали бы манифест с version="" и ссылками вида /releases/download//...:
    приложение не смогло бы сравнить версии и скачать обновление, поэтому лучше
    остановить выпуск до публикации.
    """
    values = {}
    missing = []

    for name in REQUIRED_ENV:
        value = os.environ.get(name, "").strip()
        values[name] = value
        if not value:
            missing.append(name)

    if missing:
        raise SystemExit(
            "не заданы обязательные переменные окружения: "
            + ", ".join(missing)
            + " — без них манифест обновления получится с пустыми полями и ссылками"
        )

    return values["VERSION"], values["TAG"], values["REPO"]


def pick(files, patterns, tag):
    """Возвращает первый файл с точным именем из шаблонов по приоритету.

    Для каждого шаблона сначала ищется версионное имя с суффиксом -<tag>,
    затем имя без суффикса (плавающий релиз latest). Совпадение только точное:
    файл с чужим префиксом или другим расширением не подходит.
    """
    suffix = f"-{tag}"

    for pattern in patterns:
        for expanded in (pattern.format(suffix=suffix), pattern.format(suffix="")):
            matches = sorted((f for f in files if f.name == expanded), key=lambda p: p.name)
            if matches:
                return matches[0]

    return None


def main():
    dist = Path(sys.argv[1] if len(sys.argv) > 1 else "dist")
    version, tag, repo = read_metadata()

    files = [p for p in dist.rglob("*") if p.is_file() and p.name != "update.json"]
    assets = {}
    missing = []

    for key, patterns in PLATFORMS.items():
        chosen = pick(files, patterns, tag)

        if chosen is None:
            missing.append(key)
            continue

        digest = hashlib.sha256(chosen.read_bytes()).hexdigest().upper()
        assets[key] = {
            "name": chosen.name,
            "url": f"https://github.com/{repo}/releases/download/{tag}/{chosen.name}",
            "size": chosen.stat().st_size,
            "sha256": digest,
        }
        print(f"{key}: {chosen.name} — {chosen.stat().st_size} байт, SHA-256 {digest[:16]}…")

    # Частичный манифест опаснее отсутствующего: приложение предложило бы обновление
    # и не смогло бы скачать файл для своей платформы. Поэтому выпуск падает целиком.
    if missing:
        raise SystemExit(
            "в выпуске нет файлов для платформ: "
            + ", ".join(missing)
            + " — манифест обновления не записан"
        )

    manifest = {
        "version": version,
        "tag": tag,
        "publishedAt": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "commit": os.environ.get("COMMIT", ""),
        "assets": assets,
    }

    target = dist / "update.json"
    target.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"манифест обновления: {target}, платформ {len(assets)}, размер {target.stat().st_size} байт")


if __name__ == "__main__":
    main()
