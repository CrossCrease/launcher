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
    if ($item.Profile.toggles -or $item.Profile.arguments_template.Contains('-BaseOnly')) { throw 'Base override' }
    $catalog = $a.GetType('CrossCrease.GameUpdate').GetField('Catalog',[Reflection.BindingFlags]'Static,NonPublic').GetValue($null)
    $package = $catalog | Where-Object game -eq $id
    if (!$package -or $package.version -ne $item.Profile.required_game_version) { throw "$id catalog" }
    $url = $package.GetType().GetProperty('OrbisUrl',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($package)
    if ($url -ne "https://orbispatches.com/$($package.title)?v=$($package.version)" -or
        $package.patch_notes -ne 'Various bug fixes, tuning, and improvements.') { throw "$id patch notes" }
    foreach ($case in 'base','old','wrong','missing','newer','updated','legacy','eu','other') {
        $item.Root = "$root\$id\$case"
        $expected = $case -notin 'updated','legacy' -and !($case -eq 'eu' -and $id -eq 'nhl17')
        if ($check.Invoke($null,@($item.psobject.BaseObject)) -ne $expected) { throw "$id $case" }
    }
}
Write-Output 'Game version checks passed'
"""

with tempfile.TemporaryDirectory() as work:
    root = Path(work)
    for game, region, target, old, newer in (
        ("nhl17", "CUSA04326", "01.08", "01.07", "01.09"),
        ("nhl20", "CUSA15447", "01.20", "01.10", "01.30"),
    ):
        for name in ("base", "old", "wrong", "missing", "newer", "updated", "legacy", "eu", "other"):
            title = "CUSA04330" if name == "eu" else region
            directory = root / game
            fixture(directory / name, "gd", "01.00", title)
            if name != "base":
                suffix = "-patch" if name == "legacy" else "-UPDATE"
                other = "01.08" if game == "nhl20" else "01.20"
                version = {"old": old, "newer": newer, "other": other}.get(name, target)
                fixture(directory / (name + suffix), "gp", version,
                        "CUSA04330" if name == "wrong" else title, name != "missing")
    subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", script],
                   env=dict(os.environ, TEST_BUILD=str(Path(sys.argv[1]).resolve()), TEST_ROOT=work), check=True)
