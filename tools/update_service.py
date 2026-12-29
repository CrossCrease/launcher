"""CrossCrease private update endpoint. Only serves pinned catalog entries."""
import json
import os
from pathlib import Path
from socketserver import UnixStreamServer
from http.server import BaseHTTPRequestHandler

from gofile_link import Links


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_GET(self):
        code, result = self.server.links.lookup(self.path)
        body = json.dumps(result).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "private, no-store")
        self.end_headers()
        if code == 200:
            print("Descriptor served", flush=True)
        self.wfile.write(body)


class Service(UnixStreamServer):
    def get_request(self):
        sock, _ = super().get_request()
        sock.settimeout(5)
        return sock, ("localhost", 0)

    def handle_error(self, *args):
        print("Client disconnected", flush=True)


def main():
    root = Path(__file__).resolve().parents[1]
    credentials = Path(os.environ["CREDENTIALS_DIRECTORY"])
    links = Links(json.loads((root / "game-updates.json").read_text()),
                  json.loads((credentials / "sources").read_text()),
                  (credentials / "token").read_text().strip(),
                  os.environ.get("CROSSCREASE_TEST_RENEWAL") == "1")
    socket = Path(os.environ["RUNTIME_DIRECTORY"]) / "updates.sock"
    with Service(str(socket), Handler) as server:
        server.links = links
        server.timeout = 1
        while True:
            links.refresh()
            server.handle_request()


if __name__ == "__main__":
    main()
