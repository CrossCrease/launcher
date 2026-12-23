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


def matches_profile(name, tokens):
    if re.search(r"\b" + re.escape(name).replace(r"\ ", r"\s*") + r"\b", tokens, re.I):
        return True
    # Annual titles can have a compact content label such as NHLPS4HOCKEY2022.
    annual = re.fullmatch(r"([A-Za-z]+) ([0-9]{2})", name)
    return annual and re.search(rf"\b{annual[1]}[A-Za-z0-9]*20{annual[2]}\b", tokens, re.I)


def review(files, changed=None, root=Path(__file__).resolve().parents[1]):
    catalog = json.loads((root / "game-updates.json").read_text(encoding="utf-8-sig"))
    profiles = [json.loads(p.read_text(encoding="utf-8-sig"))
                for p in (root / "profiles").glob("*.json")]
    titles = {title: p["id"] for p in profiles
              for title in p.get("package_install", {}).get("title_ids", [])}
    latest = {}
    for row in catalog:
        title = row["title"]
        titles[title] = row["game"]
        if title not in latest or row["version"] > latest[title]["version"]:
            latest[title] = row

    # Include unchanged siblings when just one part arrived since the last scan.
    groups = {}
    for key, entry in files.items():
        name = entry["name"]
        split = re.fullmatch(r"(.+\.pkg)\.([0-9]+)", name, re.I)
        group = ("parts", split[1].casefold()) if split else ("single", key)
        groups.setdefault(group, []).append((key, entry, int(split[2]) if split else None))
    result = []
    for members in groups.values():
        if changed is not None and not any(key in changed for key, _, _ in members):
            continue
        members.sort(key=lambda member: member[2] or 0)
        info = describe(members[0][1])
        if info["kind"] == "possible base game":
            continue
        title, version = info["title"], info["version"]
        game = titles.get(title)
        if not game:
            tokens = re.sub(r"[._-]+", " ", info["name"])
            matches = [p["id"] for p in profiles if matches_profile(p["name"], tokens)]
            if len(matches) == 1:
                game = matches[0]
        size = sum(entry["size"] for _, entry, _ in members)
        current = latest.get(title, {}).get("version")
        status = "needs review"
        if current and version:
            if version != current:
                status = "newer" if version > current else "older"
            elif changed is None and size == latest[title]["size"]:
                status = "same version and size"
            else:
                status = "possible replacement"
        elif game and title and version:
            status = ("possible other region" if any(r["game"] == game for r in catalog)
                      else "not cataloged")
        result.append({"game": game, "title": title, "version": version,
                       "catalog_version": current, "status": status,
                       "bytes": size,
                       "files": [entry["name"] for _, entry, _ in members],
                       "parts": [part for _, _, part in members if part is not None]})
    return result


def scan(files, path):
    previous = json.loads(path.read_text(encoding="utf-8")) if path.exists() else None
    if previous is not None and not isinstance(previous, dict):
        raise ValueError("Invalid scan history")
    changes = []
    changed = set()
    for key, entry in files.items():
        if previous is not None and previous.get(key) == entry:
            continue
        change = "baseline" if previous is None else "changed" if key in previous else "new"
        changes.append({"event": change, **describe(entry)})
        changed.add(key)
    result = {"total": len(files), "changes": changes, "review": review(files, changed)}
    if files != previous:
        with tempfile.NamedTemporaryFile(mode="w", dir=path.parent, delete=False, encoding="utf-8") as tmp:
            json.dump(files, tmp)
        os.replace(tmp.name, path)
    return result


def history_path():
    return Path(os.environ["LOCALAPPDATA"]) / "CrossCrease-Operator" / "gofile-scan.json"


def inventory(verify=False, watch=False):
    account = UUID(get("accounts/getid")["id"])
    root = UUID(get(f"accounts/{account}")["rootFolder"])
    if verify:
        return
    files = snapshot(get(f"contents/search?contentId={root}&searchedString=.pkg"))
    if watch:
        print(json.dumps(scan(files, history_path())))
        return
    for key, entry in files.items():
        print(json.dumps({"name": entry["name"], "size": entry["size"], "id": key}))


if __name__ == "__main__":
    try:
        if "--review" in sys.argv:
            print(json.dumps(review(json.loads(history_path().read_text(encoding="utf-8")))))
        else:
            inventory("--verify" in sys.argv, "--scan" in sys.argv)
    except Exception as exc:
        sys.exit(f"GoFile lookup failed ({type(exc).__name__} {getattr(exc, 'code', '')}).")
