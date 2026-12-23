import io
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
from uuid import uuid4

import gofile_inventory


class Inventory(unittest.TestCase):
    @patch("gofile_inventory.get")
    @patch("sys.stdout", new_callable=io.StringIO)
    def test_inventory(self, output, get):
        account, root, file = [str(uuid4()) for _ in range(3)]
        get.side_effect = [{"id": account, "email": "private"}, {"rootFolder": root}, {
            file: {"type": "file", "name": "update.PKG", "size": 7, "link": "private"},
            str(uuid4()): {"type": "folder", "name": "folder.pkg"},
            str(uuid4()): {"type": "file", "name": "tagged.txt"},
        }]
        gofile_inventory.inventory()
        self.assertEqual(json.loads(output.getvalue()), {"id": file, "size": 7, "name": "update.PKG"})
        self.assertEqual([call.args[0] for call in get.call_args_list], [
            "accounts/getid", "accounts/" + account,
            "contents/search?contentId=" + root + "&searchedString=.pkg"])

    @patch("gofile_inventory.get")
    @patch("sys.stdout", new_callable=io.StringIO)
    def test_verify_only(self, output, get):
        get.side_effect = [{"id": str(uuid4())}, {"rootFolder": str(uuid4())}]
        gofile_inventory.inventory(True)
        self.assertEqual(output.getvalue(), "")
        self.assertEqual(get.call_count, 2)


class Scan(unittest.TestCase):
    def test_new_and_replaced(self):
        with tempfile.TemporaryDirectory() as work:
            path = Path(work) / "scan.json"
            key = str(uuid4())
            entry = {"name": "EP0006-CUSA15447_00-GAME-A0130-V0100_0.pkg", "size": 20,
                     "type": "file", "createTime": 1, "link": "private"}
            files = gofile_inventory.snapshot({key: entry})
            first = gofile_inventory.scan(files, path)
            self.assertEqual(first["changes"][0]["event"], "baseline")
            self.assertNotIn("private", path.read_text())
            self.assertNotIn(key, json.dumps(first))
            self.assertEqual(gofile_inventory.scan(files, path)["changes"], [])
            files[key]["created"] = 2
            changed = gofile_inventory.scan(files, path)["changes"]
            self.assertEqual(changed[0]["event"], "changed")
            self.assertEqual(changed[0]["version"], "01.30")
            self.assertEqual(changed[0]["title"], "CUSA15447")
            replacement = {str(uuid4()): files[key]}
            self.assertEqual(gofile_inventory.scan(replacement, path)["changes"][0]["event"], "new")

    def test_package_names(self):
        for name, kind, version in [
            ("NHL.24_CUSA37934_v1.60_[9.00-11.00].pkg", "possible update", "01.60"),
            ("GAME-A0108-V0100.pkg.001", "possible update", "01.08"),
            ("GAME-A0100-V0100.pkg", "possible base game", "01.00"),
            ("NHL.21.PS4-DUPLEX.pkg", "unclassified", None),
        ]:
            result = gofile_inventory.describe({"name": name, "size": 8})
            self.assertEqual((result["kind"], result["version"]), (kind, version))

    def test_review_catalog_and_unknowns(self):
        self.assertTrue(gofile_inventory.matches_profile("NHL 22", "NHLPS4HOCKEY2022"))
        self.assertFalse(gofile_inventory.matches_profile("NHL 20", "NHLPS4HOCKEY2022"))
        files = {str(i): {"name": name, "size": 5115346944} for i, name in enumerate([
            "CUSA04326-A0108.pkg", "CUSA04326-A0107.pkg", "CUSA04330-A0108.pkg",
            "CUSA04326-A0100.pkg", "unknown.pkg", "NHL.24_CUSA37934_v1.60.pkg",
        ])}
        report = gofile_inventory.review(files)
        self.assertEqual([r["status"] for r in report], [
            "same version and size", "older", "possible other region",
            "needs review", "not cataloged"])
        self.assertEqual(report[2]["game"], "nhl17")
        self.assertEqual(report[-1]["game"], "nhl24")
        self.assertEqual(gofile_inventory.review(files, {"0"})[0]["status"], "possible replacement")
        self.assertEqual(gofile_inventory.review(files, set()), [])

    def test_new_part_includes_existing_siblings(self):
        files = {str(i): {"name": f"CUSA15447-A0130.pkg.{i:03d}", "size": i}
                 for i in (3, 1)}
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "inventory.json"
            gofile_inventory.scan(files, path)
            files["2"] = {"name": "CUSA15447-A0130.pkg.002", "size": 2}
            result = gofile_inventory.scan(files, path)
            self.assertEqual(len(result["changes"]), 1)
            group, = result["review"]
            self.assertEqual((group["parts"], group["bytes"]), ([1, 2, 3], 6))
            self.assertEqual((group["status"], group["game"]), ("newer", "nhl20"))
            self.assertEqual(gofile_inventory.scan(files, path)["review"], [])
            saved = path.read_bytes()
            with patch("gofile_inventory.review", side_effect=ValueError()), self.assertRaises(ValueError):
                gofile_inventory.scan({}, path)
            self.assertEqual(path.read_bytes(), saved)

    @patch("gofile_inventory.get")
    def test_lookup_failure_preserves_history(self, get):
        get.side_effect = [{"id": str(uuid4())}, {"rootFolder": str(uuid4())}, TimeoutError()]
        with patch("gofile_inventory.scan") as scan, self.assertRaises(TimeoutError):
            gofile_inventory.inventory(watch=True)
        scan.assert_not_called()
        with self.assertRaises(ValueError):
            gofile_inventory.snapshot(None)


if __name__ == "__main__":
    unittest.main()
