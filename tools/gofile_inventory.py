"""List GoFile package metadata without printing account details or delivery links."""
import json
import os
from pathlib import Path
import re
import sys
import tempfile
from urllib.request import build_opener, Request
from uuid import UUID

from gofile_link import NoRedirect


def get(path):
    request = Request("https://api.gofile.io/" + path,
                      headers={"Authorization": "Bearer " + os.environ["GOFILE_TOKEN"]})
    with build_opener(NoRedirect).open(request, timeout=30) as response:
        result = json.load(response)
    if result.get("status") != "ok":
        raise ValueError("Request rejected")
    return result["data"]


def snapshot(files):
    if not isinstance(files, dict) and files != []:
        raise ValueError("Invalid search result")
    return {str(UUID(key)): {"name": entry["name"], "size": entry["size"],
                             "created": entry.get("createTime")}
            for key, entry in (files or {}).items()
            if entry["type"] == "file" and ".pkg" in entry["name"].lower()}


def describe(entry):
    name = entry["name"]
    title = re.search(r"CUSA[0-9]{5}", name, re.I)
    version = re.search(r"[-_]A([0-9]{2})([0-9]{2})(?![0-9])", name, re.I)
    if not version:
        version = re.search(r"(?:^|[ ._-])v?([0-9]{1,2})[.]([0-9]{2})(?![0-9])", name, re.I)
    number = tuple(map(int, version.groups())) if version else None
    kind = "unclassified"
    if number:
        kind = "possible update" if number > (1, 0) else "possible base game"
    return {"name": name, "bytes": entry["size"], "title": title[0].upper() if title else None,
            "version": "%02d.%02d" % number if number else None, "kind": kind}


def scan(files, path):
    previous = json.loads(path.read_text(encoding="utf-8")) if path.exists() else None
    if previous is not None and not isinstance(previous, dict):
        raise ValueError("Invalid scan history")
    changes = []
    for key, entry in files.items():
        if previous is not None and previous.get(key) == entry:
            continue
        change = "baseline" if previous is None else "changed" if key in previous else "new"
        changes.append({"event": change, **describe(entry)})
    result = {"total": len(files), "changes": changes}
    if files != previous:
        with tempfile.NamedTemporaryFile(mode="w", dir=path.parent, delete=False, encoding="utf-8") as tmp:
            json.dump(files, tmp)
        os.replace(tmp.name, path)
    return result


def inventory(verify=False, watch=False):
    account = UUID(get("accounts/getid")["id"])
    root = UUID(get(f"accounts/{account}")["rootFolder"])
    if verify:
        return
    files = snapshot(get(f"contents/search?contentId={root}&searchedString=.pkg"))
    if watch:
        path = Path(os.environ["LOCALAPPDATA"]) / "CrossCrease-Operator" / "gofile-scan.json"
        print(json.dumps(scan(files, path)))
        return
    for key, entry in files.items():
        print(json.dumps({"name": entry["name"], "size": entry["size"], "id": key}))


if __name__ == "__main__":
    try:
        inventory("--verify" in sys.argv, "--scan" in sys.argv)
    except Exception as exc:
        sys.exit(f"GoFile lookup failed ({type(exc).__name__} {getattr(exc, 'code', '')}).")
