"""Create one expiring delivery descriptor on a trusted operator machine."""
import argparse
import json
import os
from pathlib import Path
import re
import tempfile
from urllib.error import HTTPError
import time
from urllib.parse import urlsplit
from urllib.request import build_opener, HTTPRedirectHandler, Request
from uuid import UUID


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, *args):
        return None


def api(file_id, token, body=None, link_id=None):
    url = "https://api.gofile.io/contents/" + str(file_id)
    headers = {"Authorization": "Bearer " + token, "Content-Type": "application/json"}
    request = Request(url, headers=headers)
    if body is not None:
        path = url + "/directlinks"
        if link_id is not None:
            path += "/" + str(UUID(str(link_id)))
        request = Request(path, json.dumps(body).encode(), headers,
                          method="PUT" if link_id else "POST")
    with build_opener(NoRedirect).open(request, timeout=30) as response:
        result = json.loads(response.read(1024 * 1024))
    if result.get("status") != "ok":
        raise ValueError("GoFile refused the request. Check the file, account and plan.")
    return result["data"]


def issue(entry, file_id, token, link_id=None, lifetime=86400):
    info = api(file_id, token)
    if info.get("type") != "file" or info.get("size") != entry["size"]:
        raise ValueError("Expected the approved individual package and byte count.")
    expires = int(time.time()) + lifetime
    body = {"expireTime": expires}
    result = api(file_id, token, body, link_id) if link_id else api(file_id, token, body)
    url = urlsplit(result["directLink"])
    if (url.scheme != "https" or not (url.hostname or "").endswith(".gofile.io")
            or url.username is not None or url.port not in (443, None)
            or not url.path.startswith("/download/direct/")):
        raise ValueError("Unexpected GoFile response.")
    actual = int(result.get("expireTime", expires))
    if abs(actual - expires) > 60:
        raise ValueError("Unexpected GoFile expiry.")
    return {"directLink": result["directLink"], "expireTime": actual}


class Links:
    def __init__(self, entries, sources, token, test=False):
        self.catalog = {e["sha256"]: e for e in entries if e["sha256"] in sources}
        self.files = {key: UUID(value) for key, value in sources.items()}
        if not token or not self.catalog or self.files.keys() != self.catalog.keys():
            raise ValueError("Check update sources and service credential")
        self.token = token
        self.cache = {}
        self.retry = {}
        self.test = test

    def refresh(self):
        for key, entry in self.catalog.items():
            now = int(time.time())
            old = self.cache.get(key)
            if self.retry.get(key, 0) > now or (old and old["expireTime"] > now + 7200):
                continue
            self.retry[key] = now + 300
            try:
                link_id = UUID(urlsplit(old["directLink"]).path.split("/")[3]) if old else None
                duration = (10800 if old else 3600) if self.test else 86400
                try:
                    data = issue(entry, self.files[key], self.token, link_id, duration)
                except HTTPError as exc:
                    if not link_id or exc.code != 404:
                        raise
                    data = issue(entry, self.files[key], self.token, lifetime=duration)
                returned = UUID(urlsplit(data["directLink"]).path.split("/")[3])
                self.cache[key] = data
                self.retry.pop(key, None)
                print(entry["title"], "renewed" if returned == link_id else "created", flush=True)
            except Exception as exc:
                # Exceptions and response bodies may include private URLs.
                print(entry["title"], "provider error", type(exc).__name__, getattr(exc, "code", ""), flush=True)

    def lookup(self, path):
        match = re.fullmatch(r"/game-updates/([0-9a-f]{64})\.json", path)
        if not match or match[1] not in self.catalog:
            return 404, {}
        data = self.cache.get(match[1])
        if not data or data["expireTime"] <= time.time() + 900:
            return 503, {}
        return 200, data


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("title")
    parser.add_argument("file_id", type=UUID)
    parser.add_argument("output", type=Path, help="Private staging directory outside the repository")
    args = parser.parse_args()
    root = Path(__file__).resolve().parents[1]
    if args.output.resolve().is_relative_to(root) or not args.output.is_dir():
        parser.error("Choose an existing private directory outside the repository.")
    token = os.environ.get("GOFILE_TOKEN")
    if not token:
        parser.error("Set GOFILE_TOKEN on the operator machine only.")
    entries = json.loads((root / "game-updates.json").read_text(encoding="utf-8"))
    matches = [e for e in entries if e["title"] == args.title]
    if len(matches) != 1:
        parser.error("Expected one catalog entry for this title ID.")
    entry = matches[0]
    try:
        descriptor = issue(entry, args.file_id, token)
        with tempfile.NamedTemporaryFile(mode="w", dir=args.output, delete=False) as tmp:
            json.dump(descriptor, tmp)
        os.replace(tmp.name, args.output / (entry["sha256"] + ".json"))
    except (OSError, KeyError, ValueError, TypeError):
        parser.error("Cannot create the link. Check GoFile Premium, file ID, size and output permissions.")


if __name__ == "__main__":
    main()
