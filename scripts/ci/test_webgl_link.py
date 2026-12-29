"Check Unity's Player DAG without Unity or a browser."
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from webgl_player import check_link


class WebGLLinkTests(unittest.TestCase):
    def test_archive_selection(self):
        with tempfile.TemporaryDirectory() as folder:
            bee = Path(folder)
            dag = bee / "Player1.dag.json"
            with self.assertRaises(ValueError):
                check_link(bee, "em3")
            for version in ("em3", "em4"):
                archive = f"libmecari_capi_webgl_{version}.a"
                dag.write_text(f'["Plugins/{archive}", "{archive}"]')
                check_link(bee, version)
                with self.assertRaises(ValueError):
                    check_link(bee, "em4" if version == "em3" else "em3")
            for bad in ('[]', '["libmecari_capi_webgl_em3.a", "libmecari_capi_webgl_em4.a"]',
                        '["libmecari_capi_webgl_em3.a", "libmecari_capi_webgl.a"]'):
                dag.write_text(bad)
                with self.assertRaises(ValueError):
                    check_link(bee, "em3")
            dag.write_text('["libmecari_capi_webgl_em4.a"]')
            (bee / "Player2.dag.json").write_bytes(dag.read_bytes())
            with self.assertRaises(ValueError):
                check_link(bee, "em4")


if __name__ == "__main__":
    unittest.main()
