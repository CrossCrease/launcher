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


class Renewal(unittest.TestCase):
    def setUp(self):
        self.key = "a" * 64
        self.entry = {"title": "test", "sha256": self.key, "size": 20}
        self.file_id = uuid4()
        self.link_id = uuid4()
        self.path = "/game-updates/" + self.key + ".json"
        self.url = "https://store.gofile.io/download/direct/" + str(self.link_id) + "/file"
        self.links = gofile_link.Links([self.entry], {self.key: str(self.file_id)}, "test")

    @patch("gofile_link.time.time", return_value=100)
    @patch("gofile_link.issue")
    def test_create_reuse_and_renew(self, issue, clock):
        self.assertEqual(self.links.lookup(self.path)[0], 503)
        self.assertEqual(self.links.lookup(self.path + "?other")[0], 404)
        self.assertEqual(self.links.lookup(self.path.replace("a" * 64, "b" * 64))[0], 404)
        issue.return_value = {"directLink": self.url, "expireTime": 86500}
        self.links.refresh()
        self.links.refresh()
        self.assertEqual(issue.call_count, 1)
        self.assertEqual(self.links.lookup(self.path), (200, issue.return_value))
        clock.return_value = 80000
        issue.return_value = {"directLink": self.url, "expireTime": 166400}
        self.links.refresh()
        issue.assert_called_with(self.entry, self.file_id, "test", self.link_id, 86400)
        self.assertEqual(self.links.lookup(self.path)[1]["expireTime"], 166400)

    @patch("gofile_link.time.time", return_value=100)
    @patch("gofile_link.issue")
    def test_failure_retains_valid_link_then_fails_closed(self, issue, clock):
        self.links.cache[self.key] = {"directLink": self.url, "expireTime": 1800}
        issue.side_effect = TimeoutError()
        self.links.refresh()
        self.links.refresh()
        self.assertEqual(issue.call_count, 1)
        self.assertEqual(self.links.lookup(self.path)[0], 200)
        clock.return_value = 1000
        self.assertEqual(self.links.lookup(self.path), (503, {}))


if __name__ == "__main__":
    unittest.main()
