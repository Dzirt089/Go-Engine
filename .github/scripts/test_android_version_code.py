"""Тесты сборочного скрипта android_version_code.py.

Проверяют разбор тега vX.Y.N, границы схемы versionCode = X*1_000_000 + Y*10_000 + N,
её монотонность, отказ при переполнении int Android и контракт вывода для $GITHUB_OUTPUT.
Запуск: python .github/scripts/test_android_version_code.py
"""
import os
import subprocess
import sys
import unittest
from pathlib import Path

SCRIPT = Path(__file__).with_name("android_version_code.py")


class AndroidVersionCodeTests(unittest.TestCase):
    def run_script(self, tag):
        env = os.environ.copy()
        env["PYTHONIOENCODING"] = "utf-8"
        return subprocess.run(
            [sys.executable, str(SCRIPT), tag],
            env=env,
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
        )

    def code_of(self, tag):
        result = self.run_script(tag)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        lines = result.stdout.splitlines()
        self.assertEqual(len(lines), 3, result.stdout)
        return int(lines[2].removeprefix("code="))

    def assert_code(self, tag, expected_code):
        result = self.run_script(tag)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertEqual(
            result.stdout.splitlines(),
            [f"version={tag[1:]}", f"tag={tag}", f"code={expected_code}"],
        )

    def assert_rejected(self, tag):
        result = self.run_script(tag)
        self.assertEqual(result.returncode, 1, result.stdout + result.stderr)
        self.assertEqual(result.stdout, "", "при ошибке вывод в $GITHUB_OUTPUT не печатается")
        self.assertTrue(result.stderr.strip(), f"ожидалось сообщение в stderr:\n{result.stdout}")
        return result

    def test_known_version_codes(self):
        for tag, expected_code in (
            ("v0.2.138", 20138),
            ("v0.3.1", 30001),
            ("v1.0.1", 1000001),
        ):
            with self.subTest(tag=tag):
                self.assert_code(tag, expected_code)

    def test_missing_zero_version_is_positive(self):
        self.assert_code("v0.0.1", 1)

    def test_version_code_is_monotonic_on_minor_and_patch(self):
        self.assertLess(self.code_of("v0.2.9999"), self.code_of("v0.3.1"))
        self.assertLess(self.code_of("v0.3.1"), self.code_of("v0.3.2"))
        self.assertLess(self.code_of("v0.99.9999"), self.code_of("v1.0.1"))

    def test_y_above_99_rejected(self):
        self.assert_code("v0.99.1", 990001)
        result = self.assert_rejected("v0.100.1")
        self.assertIn("Y", result.stderr)

    def test_v0_9999_1_rejected_and_cannot_overtake_v1_0_1(self):
        # Без ограничения Y <= 99 тег v0.9999.1 дал бы 99990001 и перекрыл бы v1.0.1.
        self.assert_code("v1.0.1", 1000001)
        self.assert_rejected("v0.9999.1")

    def test_patch_boundaries(self):
        self.assert_code("v0.2.9999", 29999)
        self.assert_rejected("v0.2.0")
        self.assert_rejected("v0.2.10000")

    def test_malformed_tags_rejected(self):
        for tag in (
            "",
            "0.2.138",
            "v1.0",
            "v1.0.1.2",
            "v1.0.1x",
            "v1.0.x",
            "v01.0.1",
            "v1.00.1",
            "v1.0.01",
            "v1.0.-1",
        ):
            with self.subTest(tag=tag):
                self.assert_rejected(tag)

    def test_int_overflow_rejected(self):
        self.assert_code("v2147.0.1", 2147000001)
        result = self.assert_rejected("v2148.0.1")
        self.assertIn("2147483647", result.stderr)
        self.assert_rejected("v2147.49.1")


if __name__ == "__main__":
    unittest.main()
