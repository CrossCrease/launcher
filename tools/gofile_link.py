"""Create one expiring delivery descriptor on a trusted operator machine."""
import argparse
import json
import os
from pathlib import Path
import tempfile
import time
from urllib.parse import urlsplit
from urllib.request import build_opener, HTTPRedirectHandler, Request
from uuid import UUID


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, *args):
        return None


def api(file_id, token, body=None):
    url = "https://api.gofile.io/contents/" + str(file_id)
    headers = {"Authorization": "Bearer " + token, "Content-Type": "application/json"}
    request = Request(url, headers=headers)
    if body is not None:
        request = Request(url + "/directlinks", json.dumps(body).encode(), headers)
    with build_opener(NoRedirect).open(request, timeout=30) as response:
        result = json.load(response)
    if result.get("status") != "ok":
        raise ValueError("GoFile refused the request. Check the file, account and plan.")
    return result["data"]


def issue(entry, file_id, token):
    info = api(file_id, token)
    if info.get("type") != "file" or info.get("size") != entry["size"]:
        raise ValueError("Expected the approved individual package and byte count.")
    expires = int(time.time()) + 86400
    result = api(file_id, token, {"expireTime": expires})
    url = urlsplit(result["directLink"])
    if (url.scheme != "https" or not (url.hostname or "").endswith(".gofile.io")
            or url.username is not None or url.port not in (443, None)
            or not url.path.startswith("/download/direct/")):
        raise ValueError("Unexpected GoFile response.")
    return {"directLink": result["directLink"], "expireTime": expires}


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
