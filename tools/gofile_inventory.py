"""List GoFile package metadata without printing account details or delivery links."""
import json
import os
import sys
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


def inventory(verify=False):
    account = UUID(get("accounts/getid")["id"])
    root = UUID(get(f"accounts/{account}")["rootFolder"])
    if verify:
        return
    files = get(f"contents/search?contentId={root}&searchedString=.pkg")
    for key, entry in (files or {}).items():
        if entry["type"] == "file" and ".pkg" in entry["name"].lower():
            print(json.dumps({"name": entry["name"], "size": entry["size"],
                              "id": str(UUID(key))}))


if __name__ == "__main__":
    try:
        inventory("--verify" in sys.argv)
    except Exception as exc:
        sys.exit(f"GoFile lookup failed ({type(exc).__name__} {getattr(exc, 'code', '')}).")
