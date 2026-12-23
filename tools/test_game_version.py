"""Run against a built Windows launcher without launching a game or reading player settings."""
from pathlib import Path
import os
import struct
import subprocess
import sys
import tempfile


def fixture(folder, category, version, title="CUSA04326", executable=True):
    fields = dict(CATEGORY=category, APP_VER=version, TITLE_ID=title, CONTENT_ID="fixture-" + title)
    index = keys = data = b""
    for key, value in fields.items():
        size = len(value) + 1
        index += struct.pack("<HHIII", len(keys), 0x204, size, size, len(data))
        keys += key.encode() + b"\0"
        data += value.encode() + b"\0"
    start = 20 + len(index)
    header = struct.pack("<4sIIII", b"\0PSF", 257, start, start + len(keys), len(fields))
    (folder / "sce_sys").mkdir(parents=True)
    (folder / "sce_sys/param.sfo").write_bytes(header + index + keys + data)
    if executable:
        (folder / "eboot.bin").touch()


script = r"""
$build = $env:TEST_BUILD
$root = $env:TEST_ROOT
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Web.Extensions
$a = [Reflection.Assembly]::LoadFrom("$build\CrossCrease.exe")
$check = $a.GetType('CrossCrease.GameUpdate').GetMethod('Required', [Reflection.BindingFlags]'Static,NonPublic')
$json = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$item = New-Object CrossCrease.LibraryItem
$item.GameFound = $true
foreach ($id in 'nhl17','nhl20') {
    $item.Profile = $json.Deserialize([IO.File]::ReadAllText("$build\profiles\$id.json"), [CrossCrease.GameProfile])
    if ($id -eq 'nhl17' -and ($item.Profile.toggles -or $item.Profile.arguments_template.Contains('-BaseOnly'))) { throw 'Base override' }
    if ($id -eq 'nhl20' -and $item.Profile.toggles[0].arguments_off -ne '-BaseOnly') { throw 'NHL 20 toggle' }
    foreach ($case in 'base','old','wrong','missing','newer','updated','legacy','eu') {
        $item.Root = "$root\$case"
        $expected = $id -eq 'nhl17' -and $case -notin 'updated','legacy','eu'
        if ($check.Invoke($null,@($item.psobject.BaseObject)) -ne $expected) { throw "$id $case" }
    }
}
Write-Output 'Game version checks passed'
"""

with tempfile.TemporaryDirectory() as work:
    root = Path(work)
    for name in ("base", "old", "wrong", "missing", "newer", "updated", "legacy", "eu"):
        title = "CUSA04330" if name == "eu" else "CUSA04326"
        fixture(root / name, "gd", "01.00", title)
        if name != "base":
            suffix = "-patch" if name == "legacy" else "-UPDATE"
            version = {"old": "01.07", "newer": "01.09"}.get(name, "01.08")
            fixture(root / (name + suffix), "gp", version,
                    "CUSA04330" if name == "wrong" else title, name != "missing")
    subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", script],
                   env=dict(os.environ, TEST_BUILD=str(Path(sys.argv[1]).resolve()), TEST_ROOT=work), check=True)
