"""Offline controls for the draft-only desktop suite."""
import hashlib
import sys
import tempfile
import unittest
from unittest.mock import patch
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import desktop_suite as suite


class Controls(unittest.TestCase):
    def test_pinned_selection(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            name = "umecari-player-linux-x86_64-mono-6000.3.19f1.zip"
            archive = root / name
            archive.write_bytes(b"fixture")
            row = hashlib.sha256(archive.read_bytes()).hexdigest() + "  " + name + "\n"
            sums = root / "SHA256SUMS"

            def select(content, digest=None):
                sums.write_bytes(content.encode())
                return suite.checked_archive(root, name, digest or hashlib.sha256(sums.read_bytes()).hexdigest())

            self.assertEqual(select(row), archive)
            for bad in ("", row + row, row.replace(name, "../" + name), row.replace("mono", "il2cpp"),
                        row.replace("linux-x86_64", "windows-x64"), row + "invalid\n"):
                with self.assertRaises(ValueError):
                    select(bad)
            with self.assertRaises(ValueError):
                select(row, "1" * 64)
            archive.write_bytes(b"different")
            with self.assertRaises(ValueError):
                select(row)

    def test_stage_and_plan(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            src = root / "build"
            src.mkdir()
            archive = root / "umecari-player-linux-x86_64-mono-6000.3.19f1.zip"
            names = [archive.name, "SHA256SUMS"]
            self.assertEqual(suite.plan(names, "")[0]["runner"], "ubuntu-24.04")
            for bad in [names[:1], names + [archive.name], ["SHA256SUMS"]]:
                with self.assertRaises(ValueError):
                    suite.plan(bad, "")
            for name in ("Game.x86_64", "libmecari_capi.so", "GameAssembly.so"):
                (src / name).write_bytes(b"fixture")
            with self.assertRaises(ValueError):
                suite.stage(src, archive)
            self.assertFalse(archive.exists())
            (src / "GameAssembly.so").unlink()
            suite.stage(src, archive)
            with self.assertRaises(FileExistsError):
                suite.stage(src, archive)
            (src / "mecari_tenji.bin.xz").touch()
            with self.assertRaises(ValueError):
                suite.stage(src, archive)

    def test_platform_and_catalog(self):
        self.assertEqual(suite.runner("macos-arm64"), "macos-15")
        self.assertEqual(suite.runner("linux-x86_64"), "ubuntu-24.04")
        self.assertEqual(set(suite.catalog()), set(suite.player.EXPECTED))
        with self.assertRaises(ValueError):
            suite.runner("unknown")

    def test_mac_architecture_check(self):
        exe, lib = Path("Game.app/Contents/MacOS/Game"), Path("libmecari_capi.dylib")
        with patch.object(suite.subprocess, "run") as run:
            suite.verify_mac_architectures(exe, lib)
        # Apple lipo treats every argument after -verify_arch as an architecture.
        checks = [c.args[0] for c in run.call_args_list if "-verify_arch" in c.args[0]]
        self.assertEqual(checks, [["lipo", exe, "-verify_arch", "arm64"],
                                  ["lipo", lib, "-verify_arch", "arm64", "x86_64"]])
        self.assertTrue(all(c.kwargs["check"] for c in run.call_args_list))

    def test_mac_bundle(self):
        with tempfile.TemporaryDirectory() as temp:
            src = Path(temp) / "build"
            app = src / "Game.app/Contents"
            for f in (app / "MacOS/Game", app / "Plugins/libmecari_capi.dylib"):
                f.parent.mkdir(parents=True)
                f.write_bytes(b"fixture")
            archive = Path(temp) / "umecari-player-macos-arm64-mono-6000.3.19f1.zip"
            suite.stage(src, archive)
            self.assertEqual(suite.plan([archive.name, "SHA256SUMS"], "")[0]["runner"], "macos-15")
            self.assertEqual(suite.player.PLATFORMS[suite.MAC], "OSXPlayer")
            self.assertEqual(suite.files(src, suite.MAC)[0].name, "Game")

    def test_unexpected_player_content(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            for name in ("Game.x86_64", "libmecari_capi.so"):
                (root / name).write_bytes(b"x")
            self.assertEqual(suite.files(root, "linux-x86_64")[0].name, "Game.x86_64")
            for name in ("Second.x86_64", "nested/libmecari_capi.so", "mecari_readings.bin.xz",
                         "secrets.key", "Editor.log", "symbols.pdb"):
                path = root / name
                path.parent.mkdir(exist_ok=True)
                path.write_bytes(b"x")
                with self.assertRaises(ValueError, msg=name):
                    suite.files(root, "linux-x86_64")
                path.unlink()


if __name__ == "__main__":
    unittest.main()
