"""Windows integration check for a PRIVATE_UPDATE_TEST build. Never starts a game."""
import ctypes
from datetime import datetime, timezone
from http.server import BaseHTTPRequestHandler, HTTPServer
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import threading
import time
import uuid

received = []
fail = False


class Collector(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_POST(self):
        assert self.path == "/dashboard/api/public/playtime"
        assert not self.headers.get("Cookie") and not self.headers.get("Authorization")
        assert self.headers["X-CrossCrease-Session"] == "1"
        body = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        assert set(body) == {"nonce","day","seconds","game","build","outcome"}
        assert body["day"] == datetime.now(timezone.utc).date().isoformat()
        assert 0 <= body["seconds"] <= 8
        uuid.UUID(hex=body["nonce"])
        received.append(body)
        self.send_response(503 if fail else 200)
        self.end_headers()


def creation():
    times = [ctypes.c_longlong() for _ in range(4)]
    assert ctypes.windll.kernel32.GetProcessTimes(ctypes.c_void_p(-1), *(ctypes.byref(t) for t in times))
    return times[0].value + 504911232000000000


def test(launcher, root):
    global fail
    assert "http://127.0.0.1:18746/".encode("utf-16le") in launcher.read_bytes(), "Use build.ps1 -PrivateUpdateTest"
    app = root / "builds/rc16"
    app.mkdir(parents=True)
    (app / "build.json").write_text('{"tag":"v0.70.1","id":"rc16"}')
    src = root / "fake.cs"
    src.write_text("""
using System;
using System.IO;
using System.Threading;
class Fake {
    static int Main(string[] args) {
        Thread.Sleep(1500);
        if (args[1] != "-") File.WriteAllText("crash.txt","format=1\\nkind="+args[1]+"\\n");
        return int.Parse(args[0]);
    }
}""")
    exe = root / "fake.exe"
    partner = app / "fake.exe"
    csc = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    subprocess.run([csc,"/nologo","/target:winexe","/out:"+str(exe),src], check=True)
    partner.write_bytes(exe.read_bytes())
    pid = root / "online.pid"
    generation = uuid.uuid4().hex

    def consent(value):
        (root / "launcher.json").write_text(json.dumps(dict(anonymous_sessions=value)))

    def watch(game, parent=None):
        config = dict(Game=game, Generation=generation, Folder=str(root), Wrapper=parent or os.getpid(),
                      Started=creation(), Root=str(root), Runtime="fake.exe" if game=="nhl27" else str(exe),
                      PidFile=None if game=="nhl27" else str(pid), Marker=str(root / "crash.txt"),
                      Build="1.2.3")
        p = subprocess.Popen([launcher,"--watch-session"],cwd=root,stdin=subprocess.PIPE,
                             env=dict(os.environ,CROSSCREASE_DATA_DIRECTORY=str(root)),creationflags=subprocess.CREATE_NO_WINDOW)
        p.stdin.write(json.dumps(config).encode())
        p.stdin.close()
        return p

    def run(game, code, kind="-", revoke=False):
        pid.write_text("0")
        (root / "crash.txt").unlink(missing_ok=True)
        helper = watch(game)
        proc = subprocess.Popen([partner if game=="nhl27" else exe, str(code), kind],cwd=root)
        pid.write_text(str(proc.pid))
        if revoke:
            time.sleep(.65)
            consent("off")
        proc.wait(timeout=8)
        if game=="nhl27":
            time.sleep(.7)
            consent("off")
        helper.wait(timeout=10)

    watch("nhl17").wait(timeout=4)
    consent(generation)
    run("nhl17",0)
    assert len(received)==1 and received[-1]["outcome"]=="normal", received
    run("nhl20",-1073741819)
    assert received[-1]["outcome"]=="crash" and received[-1]["game"]=="nhl20"
    run("nhl17",1,"exit")
    assert received[-1]["outcome"]=="unknown"
    run("nhl17",3,"assert")
    assert received[-1]["outcome"]=="crash"
    run("nhl17",1,revoke=True)
    assert len(received)==4
    consent(generation)
    fail=True
    run("nhl20",0)
    fail=False
    run("nhl20",0)
    assert len(received)==7 and len(set(x["nonce"] for x in received))==6
    assert not list(root.rglob("session-outbox/*/*.json"))
    run("nhl27",0)
    assert len(received)==8 and received[-1]["build"]=="0.70.1-rc16"
    consent(generation)
    watch("nhl17", 2147483647).wait(timeout=4)
    assert len(received)==8
    folder = root / "online-20261230-100000"
    folder.mkdir()
    pid.write_text("1234")
    (root / "online.run.json").write_text(json.dumps(dict(StartedUtc=datetime.now(timezone.utc).isoformat(),
                                                        ProcessId=1234, Executable="fake.exe")))
    time.sleep(.05)
    (folder / "launch.log").write_text("Game process 1234 started; waiting for it to close.\n"
                                      "Game closed with exit code 0xc0000005.\n")
    watch("nhl17", 2147483647).wait(timeout=6)
    assert len(received)==9 and received[-1]["outcome"]=="crash"
    print("PASS consent, real process timing, normal, fatal, uncertain, assert, opt-out, offline retry, partner build")


if __name__ == "__main__":
    with HTTPServer(("127.0.0.1",18746), Collector) as server, tempfile.TemporaryDirectory() as tmp:
        threading.Thread(target=server.serve_forever,daemon=True).start()
        try:
            test(Path(sys.argv[1]).resolve(), Path(tmp))
        finally:
            server.shutdown()
