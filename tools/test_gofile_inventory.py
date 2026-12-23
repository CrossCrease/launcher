import io
import json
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


if __name__ == "__main__":
    unittest.main()
