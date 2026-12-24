"""Тесты сборочного скрипта make-update-manifest.py.

Проверяют контракт манифеста обновления: обязательные VERSION/TAG/REPO,
точные имена файлов с суффиксом -<tag> и без него, точный SHA-256,
приоритет версионного имени и подписанного APK, отказ при отсутствии
подписанного APK и отсутствие ложных совпадений по префиксу.
Запуск: python .github/scripts/test_make_update_manifest.py
"""
import hashlib
import json
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

SCRIPT = Path(__file__).with_name("make-update-manifest.py")

VERSION = "0.2.138"
TAG = "v0.2.138"
REPO = "example/go-engine"

# Подписанный APK называется по ApplicationId com.goengine.app: так его
# выпускает Android-голова и так он указан в docs/06-release-and-quality.md.
SIGNED_APK_VERSIONED = "com.goengine.app-v0.2.138-Signed.apk"
SIGNED_APK_LATEST = "com.goengine.app-Signed.apk"
UNSIGNED_APK_VERSIONED = "com.goengine.app-v0.2.138.apk"
UNSIGNED_APK_LATEST = "com.goengine.app.apk"

# Временный dist версионного релиза: в том числе неподписанный APK, который
# должен проиграть подписанному, и zip Windows рядом с установщиком.
VERSIONED_FILES = [
    "GoEngine-Setup-v0.2.138.exe",
    "go-engine-win-x64-v0.2.138.zip",
    "go-engine-linux-x64-v0.2.138.tar.gz",
    "go-engine-osx-x64-v0.2.138.tar.gz",
    "go-engine-osx-arm64-v0.2.138.tar.gz",
    SIGNED_APK_VERSIONED,
    UNSIGNED_APK_VERSIONED,
]

EXPECTED_VERSIONED = {
    "win-x64": "GoEngine-Setup-v0.2.138.exe",
    "android": SIGNED_APK_VERSIONED,
    "linux-x64": "go-engine-linux-x64-v0.2.138.tar.gz",
    "osx-x64": "go-engine-osx-x64-v0.2.138.tar.gz",
    "osx-arm64": "go-engine-osx-arm64-v0.2.138.tar.gz",
}

# Файлы платформы в выпуске: для Android рядом лежат подписанный и
# неподписанный пакеты, но выбираться обязан только подписанный.
PLATFORM_FILES = {
    "win-x64": ["GoEngine-Setup-v0.2.138.exe"],
    "android": [SIGNED_APK_VERSIONED, UNSIGNED_APK_VERSIONED],
    "linux-x64": ["go-engine-linux-x64-v0.2.138.tar.gz"],
    "osx-x64": ["go-engine-osx-x64-v0.2.138.tar.gz"],
    "osx-arm64": ["go-engine-osx-arm64-v0.2.138.tar.gz"],
}

LATEST_FILES = [
    "GoEngine-Setup.exe",
    "go-engine-win-x64.zip",
    "go-engine-linux-x64.tar.gz",
    "go-engine-osx-x64.tar.gz",
    "go-engine-osx-arm64.tar.gz",
    SIGNED_APK_LATEST,
    UNSIGNED_APK_LATEST,
]

EXPECTED_LATEST = {
    "win-x64": "GoEngine-Setup.exe",
    "android": SIGNED_APK_LATEST,
    "linux-x64": "go-engine-linux-x64.tar.gz",
    "osx-x64": "go-engine-osx-x64.tar.gz",
    "osx-arm64": "go-engine-osx-arm64.tar.gz",
}


class MakeUpdateManifestTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)

    def make_dist(self, names, dist_name="dist"):
        dist = self.root / dist_name
        dist.mkdir()
        for name in names:
            (dist / name).write_bytes(f"содержимое-{name}".encode("utf-8"))
        return dist

    def run_script(self, dist, overrides=None, drop=()):
        env = os.environ.copy()
        env.update({"VERSION": VERSION, "TAG": TAG, "REPO": REPO})
        env["PYTHONIOENCODING"] = "utf-8"
        for name in drop:
            env.pop(name, None)
        if overrides:
            env.update(overrides)
        return subprocess.run(
            [sys.executable, str(SCRIPT), str(dist)],
            env=env,
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
        )

    def assert_failed_without_manifest(self, result, dist, expected_text=None):
        output = result.stdout + result.stderr
        self.assertNotEqual(result.returncode, 0, f"ожидалась ошибка:\n{output}")
        self.assertFalse((dist / "update.json").exists(), "манифест не должен создаваться при ошибке")
        self.assertTrue(result.stderr.strip(), f"ожидалось сообщение об ошибке:\n{output}")
        if expected_text is not None:
            self.assertIn(expected_text, result.stderr, output)

    def assert_asset_matches_file(self, asset, dist, filename):
        self.assertEqual(
            asset["url"],
            f"https://github.com/{REPO}/releases/download/{TAG}/{filename}",
        )
        self.assertEqual(asset["size"], (dist / filename).stat().st_size)
        expected_digest = hashlib.sha256((dist / filename).read_bytes()).hexdigest().upper()
        self.assertEqual(asset["sha256"], expected_digest)

    def test_empty_or_whitespace_metadata_fails_without_manifest(self):
        case = 0
        for name in ("VERSION", "TAG", "REPO"):
            for value in ("", "   "):
                case += 1
                with self.subTest(name=name, value=value):
                    dist = self.make_dist(VERSIONED_FILES, dist_name=f"dist-{case}")
                    result = self.run_script(dist, overrides={name: value})
                    self.assert_failed_without_manifest(result, dist, expected_text=name)

    def test_missing_metadata_fails_without_manifest(self):
        case = 0
        for name in ("VERSION", "TAG", "REPO"):
            case += 1
            with self.subTest(name=name):
                dist = self.make_dist(VERSIONED_FILES, dist_name=f"missing-{case}")
                result = self.run_script(dist, drop=(name,))
                self.assert_failed_without_manifest(result, dist, expected_text=name)

    def test_versioned_names_all_platforms(self):
        dist = self.make_dist(VERSIONED_FILES)
        result = self.run_script(dist)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        manifest = json.loads((dist / "update.json").read_text(encoding="utf-8"))

        self.assertEqual(manifest["version"], VERSION)
        self.assertEqual(manifest["tag"], TAG)
        self.assertEqual(set(manifest["assets"]), set(EXPECTED_VERSIONED))

        for key, filename in EXPECTED_VERSIONED.items():
            with self.subTest(platform=key):
                asset = manifest["assets"][key]
                self.assertEqual(asset["name"], filename)
                self.assert_asset_matches_file(asset, dist, filename)

    def test_missing_platform_fails_without_manifest(self):
        for key, files in PLATFORM_FILES.items():
            with self.subTest(platform=key):
                names = [n for n in VERSIONED_FILES if n not in files]
                dist = self.make_dist(names, dist_name=f"missing-{key}")
                result = self.run_script(dist)
                self.assert_failed_without_manifest(result, dist, expected_text=key)

    def test_android_only_unsigned_apk_fails_without_manifest(self):
        cases = (
            (VERSIONED_FILES, SIGNED_APK_VERSIONED, "dist-unsigned-versioned"),
            (LATEST_FILES, SIGNED_APK_LATEST, "dist-unsigned-latest"),
        )
        for files, signed_name, dist_name in cases:
            with self.subTest(dist=dist_name):
                names = [n for n in files if n != signed_name]
                dist = self.make_dist(names, dist_name=dist_name)
                result = self.run_script(dist)
                self.assert_failed_without_manifest(result, dist, expected_text="android")

    def test_prefixed_names_are_not_accepted(self):
        for key, files in PLATFORM_FILES.items():
            with self.subTest(platform=key):
                names = [f"old-{n}" if n in files else n for n in VERSIONED_FILES]
                dist = self.make_dist(names, dist_name=f"prefixed-{key}")
                result = self.run_script(dist)
                self.assert_failed_without_manifest(result, dist, expected_text=key)

    def test_android_accepts_only_application_id_signed_name(self):
        names = [n for n in VERSIONED_FILES if n != SIGNED_APK_VERSIONED]
        names.append("app-v0.2.138-Signed.apk")
        dist = self.make_dist(names, dist_name="dist-foreign-apk")
        result = self.run_script(dist)
        self.assert_failed_without_manifest(result, dist, expected_text="android")

    def test_versioned_names_take_priority_over_latest_names(self):
        dist = self.make_dist(VERSIONED_FILES + LATEST_FILES, dist_name="dist-both")
        result = self.run_script(dist)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        manifest = json.loads((dist / "update.json").read_text(encoding="utf-8"))

        self.assertEqual(set(manifest["assets"]), set(EXPECTED_VERSIONED))
        for key, filename in EXPECTED_VERSIONED.items():
            with self.subTest(platform=key):
                asset = manifest["assets"][key]
                self.assertEqual(asset["name"], filename)
                self.assert_asset_matches_file(asset, dist, filename)

    def test_latest_names_without_suffix(self):
        dist = self.make_dist(LATEST_FILES, dist_name="dist-latest")
        result = self.run_script(dist)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        manifest = json.loads((dist / "update.json").read_text(encoding="utf-8"))

        self.assertEqual(set(manifest["assets"]), set(EXPECTED_LATEST))
        for key, filename in EXPECTED_LATEST.items():
            with self.subTest(platform=key):
                asset = manifest["assets"][key]
                self.assertEqual(asset["name"], filename)
                self.assert_asset_matches_file(asset, dist, filename)


if __name__ == "__main__":
    unittest.main()
