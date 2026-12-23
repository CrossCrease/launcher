import unittest
from unittest.mock import patch
from uuid import uuid4

import gofile_link


class DirectLinks(unittest.TestCase):
    @patch("gofile_link.api")
    def test_file_only(self, api):
        for result in [{"type": "folder", "size": 20}, {"type": "file", "size": 19}]:
            api.return_value = result
            with self.assertRaises(ValueError):
                gofile_link.issue({"size": 20}, uuid4(), "test")
        self.assertEqual(api.call_count, 2)

    @patch("gofile_link.api")
    def test_delivery_urls(self, api):
        for link in ["https://store.gofile.io/download/web/123",
                     "https://gofile.io.example.org/download/direct/123",
                     "http://store.gofile.io/download/direct/123"]:
            api.side_effect = [{"type": "file", "size": 20}, {"directLink": link}]
            with self.assertRaises(ValueError):
                gofile_link.issue({"size": 20}, uuid4(), "test")

    @patch("gofile_link.time.time", return_value=100)
    @patch("gofile_link.api")
    def test_scoped_link(self, api, clock):
        link = "https://store.gofile.io/download/direct/123/update.pkg"
        file_id = uuid4()
        api.side_effect = [{"type": "file", "size": 20}, {"directLink": link}]
        result = gofile_link.issue({"size": 20}, file_id, "test")
        self.assertEqual(result, {"directLink": link, "expireTime": 86500})
        api.assert_called_with(file_id, "test", {"expireTime": 86500})


if __name__ == "__main__":
    unittest.main()
