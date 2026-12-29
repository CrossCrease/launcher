"""Run against a built Windows launcher without launching a game or reading player settings."""
from pathlib import Path
import os
import struct
import subprocess
import sys
import tempfile


def fixture(folder, category, version, title="CUSA04326", executable=True):
    content = {"CUSA04326": "UP0006-CUSA04326_00-NHLICEHOCKEY2017",
               "CUSA04330": "EP0006-CUSA04330_00-NHLICEHOCKEY2017",
               "CUSA15447": "EP0006-CUSA15447_00-NHLICEHOCKEY2020"}
    fields = dict(CATEGORY=category, APP_VER=version, TITLE_ID=title, CONTENT_ID=content.get(title, "fixture-" + title))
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
    if ($id -eq 'nhl20') {
        if ($item.Profile.required_game_version -or !($item.Profile.toggles | Where-Object { $_.id -eq 'use_update' -and $_.arguments_off -eq '-BaseOnly' })) { throw 'NHL 20 release profile changed' }
        continue
    }
    if ($item.Profile.toggles -or $item.Profile.arguments_template.Contains('-BaseOnly')) { throw 'Base override' }
    $catalog = $a.GetType('CrossCrease.GameUpdate').GetField('Catalog',[Reflection.BindingFlags]'Static,NonPublic').GetValue($null)
    $package = $catalog | Where-Object game -eq $id
    if (!$package -or $package.version -ne $item.Profile.required_game_version) { throw "$id catalog" }
    $url = $package.GetType().GetProperty('OrbisUrl',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($package)
    if ($url -ne "https://orbispatches.com/$($package.title)?v=$($package.version)" -or
        $package.patch_notes[$package.version][0] -ne 'Various bug fixes, tuning, and improvements.') { throw "$id patch notes" }
    $since = $package.GetType().GetMethod('NotesSince',[Reflection.BindingFlags]'Instance,NonPublic')
    $expectedHistory = if ($id -eq 'nhl17') { '01.08,01.07,01.06,01.05,01.04,01.03,01.02,01.01' } else { '01.20,01.01' }
    foreach ($from in '01.00','01.01','01.04','01.07','01.08','01.10','01.20','01.30') {
        $versions = $since.Invoke($package,@([version]$from)) | ForEach-Object { $_.Key }
        $wanted = $expectedHistory.Split(',') | Where-Object { [version]$_ -gt [version]$from }
        if (($versions -join ',') -ne ($wanted -join ',')) { throw "$id history from $from" }
    }
    $offer = $package.GetType().GetMethods([Reflection.BindingFlags]'Instance,NonPublic') |
        Where-Object { $_.Name -eq 'CanInstall' -and $_.GetParameters().Length -eq 2 }
    foreach ($case in 'base','old','missing','legacy-old') {
        $item.Root = "$root\$id\$case"
        $parameters = [object[]]@($item.Root, $null)
        $selected = $offer.Invoke($package, $parameters)
        $source = if ($case -eq 'base') { '01.00' } elseif ($case -eq 'missing') { '01.08' } else { '01.07' }
        if (!$selected -or $parameters[1] -ne [version]$source) { throw "$id installed version" }
    }
    if ($id -eq 'nhl17') {
        foreach ($case in 'eu-base','eu-old','eu-us','eu-broken','eu-invalid') {
            $item.Root = "$root\$id\$case"
            $parameters = [object[]]@($item.Root, $null)
            if ($offer.Invoke($package, $parameters)) { throw "US offered for $case" }
            if ($check.Invoke($null,@($item.psobject.BaseObject)) -ne ($case -in 'eu-us','eu-broken','eu-invalid')) {
                throw "Regional launch check $case"
            }
        }
    }
    $history = $package.GetType().GetMethod('InstalledNotes',[Reflection.BindingFlags]'Static,NonPublic')
    foreach ($case in 'base','old','wrong','missing','newer','updated','legacy','eu','other','duplicate','legacy-old') {
        $item.Root = "$root\$id\$case"
        $expected = $case -notin 'updated','legacy' -and !($case -eq 'eu' -and $id -eq 'nhl17')
        if ($check.Invoke($null,@($item.psobject.BaseObject)) -ne $expected) { throw "$id $case" }
        $shown = $history.Invoke($null,@($item.psobject.BaseObject)) | ForEach-Object { $_.Key }
        $wanted = switch ($case) {
            { $_ -in 'old','legacy-old' } { $expectedHistory.Split(',') | Select-Object -Skip 1 }
            'other' { if ($id -eq 'nhl17') { $expectedHistory } else { '01.01' } }
            { $_ -in 'updated','legacy','newer' } { $expectedHistory }
        }
        if (($shown -join ',') -ne ($wanted -join ',')) { throw "$id installed notes $case" }
    }
}
$item.Profile = $json.Deserialize([IO.File]::ReadAllText("$build\profiles\nhl17.json"), [CrossCrease.GameProfile])
$select = $package.GetType().GetMethod('ForInstalledGame',[Reflection.BindingFlags]'Static,NonPublic')
$region = $package.GetType().GetMethod('IsOptionalRegion',[Reflection.BindingFlags]'Static,NonPublic')
foreach ($case in 'base','old','updated','eu-base','eu-old','eu-invalid') {
    $optional = $region.Invoke($null,@($item.Profile.psobject.BaseObject, "$root\nhl17\$case"))
    if ($optional -ne ($case -in 'eu-base','eu-old')) { throw "Regional toggle $case" }
}
if ($item.Profile.optional_update_toggle.id -ne 'use_update' -or $item.Profile.optional_update_toggle.revision -ne 1) { throw 'EU toggle migration' }
foreach ($case in 'base','old','updated','legacy','eu','wrong','missing') {
    $item.Root = "$root\nhl17\$case"
    if ([bool]$select.Invoke($null,@($item.psobject.BaseObject)) -ne ($case -in 'updated','legacy')) { throw "Migration scope $case" }
}
$backup = $package.GetType().GetMethod('BackUpProfiles',[Reflection.BindingFlags]'Instance,NonPublic')
$data = "$root\data"
$dest = "$data\update-backups\CUSA04326\01.08"
foreach ($user in '1','2') {
    foreach ($title in 'CUSA04326','CUSA04330') {
        $dir = "$data\user\home\$user\savedata\$title\Profile0"
        [IO.Directory]::CreateDirectory($dir) | Out-Null
        [IO.File]::WriteAllText("$dir\DATA", "original-$user")
    }
}
try { $backup.Invoke($package,@($data,[Func[bool]]{ $true })) } catch { $blocked = $true }
if (!$blocked -or (Test-Path $dest)) { throw 'Running game backup' }
$backup.Invoke($package,@($data,[Func[bool]]{ $false }))
[IO.File]::WriteAllText("$data\user\home\1\savedata\CUSA04326\Profile0\DATA","changed")
$backup.Invoke($package,@($data,[Func[bool]]{ $false }))
foreach ($user in '1','2') {
    if ([IO.File]::ReadAllText("$dest\$user\savedata\CUSA04326\Profile0\DATA") -ne "original-$user" -or
        (Test-Path "$dest\$user\savedata\CUSA04330")) { throw 'Save backup mismatch' }
}
Write-Output 'Game version and migration checks passed'
"""

with tempfile.TemporaryDirectory() as work:
    root = Path(work)
    for name in ("duplicate", "legacy-old"):
        folder = root / "nhl17" / name
        fixture(folder, "gd", "01.00")
        fixture(Path(str(folder) + "-patch"), "gp", "01.07")
        if name == "duplicate":
            fixture(Path(str(folder) + "-UPDATE"), "gp", "01.08")
    for case in ("eu-base", "eu-old", "eu-us", "eu-broken", "eu-invalid"):
        folder = root / "nhl17" / case
        fixture(folder, "gd", "01.00", "CUSA04330")
        if case == "eu-invalid":
            sfo = folder / "sce_sys/param.sfo"
            sfo.write_bytes(sfo.read_bytes().replace(b"EP0006", b"UP0006"))
        if case in ("eu-old", "eu-us", "eu-broken"):
            fixture(folder.with_name(case + "-UPDATE"), "gp", "01.07" if case == "eu-old" else "01.08",
                    "CUSA04326" if case == "eu-us" else "CUSA04330", case != "eu-broken")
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
