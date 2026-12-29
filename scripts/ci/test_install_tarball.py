"""Offline controls for release and pre-tag Unity consumer checks."""
import io
import json
from pathlib import Path
import sys
import tarfile
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parent))
import install_tarball as install


class InstallTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        root = Path(temp.name)
        self.archive = root / (install.NAME + "-0.1.0.tgz")
        self.project = root / "consumer"
        self.data = {"package.json": json.dumps({"name": install.NAME, "version": "0.1.0"}).encode(),
                     "Runtime/Core/Source.cs": b"// test", install.PLUGIN: b"binary"}
        with tarfile.open(self.archive, "w:gz") as archive:
            for path, content in self.data.items():
                info = tarfile.TarInfo("package/" + path)
                info.size = len(content)
                archive.addfile(info, io.BytesIO(content))
        self.digest = install.digest(self.archive)
        install.prepare(self.project, self.archive, self.digest, "6000.0.85f2")
        self.cache = self.project / "Library/PackageCache" / (install.NAME + "@abcd")
        for path, content in self.data.items():
            file = self.cache / path
            file.parent.mkdir(parents=True, exist_ok=True)
            file.write_bytes(content)
        self.lock = self.project / "Packages/packages-lock.json"
        self.lock.write_text(json.dumps({"dependencies": {install.NAME: {
            "source": "local-tarball", "version": "file:" + self.archive.name, "depth": 0}}}))

    def verify(self):
        install.verify(self.project, self.archive, self.digest)

    def test_verified_install(self):
        self.verify()

    def test_plugin_and_origin(self):
        (self.cache / install.PLUGIN).write_bytes(b"changed")
        with self.assertRaises(ValueError):
            self.verify()
        (self.cache / install.PLUGIN).write_bytes(b"binary")
        self.lock.write_text(self.lock.read_text().replace("local-tarball", "embedded"))
        with self.assertRaises(ValueError):
            self.verify()

    def test_changed_tar_and_reused_project(self):
        with self.assertRaises(FileExistsError):
            install.prepare(self.project, self.archive, self.digest, "6000.0.85f2")
        (self.project / "Packages" / self.archive.name).write_bytes(b"other")
        with self.assertRaises(ValueError):
            self.verify()
        with self.assertRaises(ValueError):
            install.prepare(self.project.parent / "fresh", self.archive, "0" * 64, "6000.0.85f2")

    def test_ambiguous_install(self):
        self.cache.with_name(install.NAME + "@other").mkdir()
        with self.assertRaises(ValueError):
            self.verify()


if __name__ == "__main__":
    unittest.main()
