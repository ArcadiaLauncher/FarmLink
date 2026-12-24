"""A pretend ntfy.sh for the tests, and the website's friend page next to it. Nothing here reaches the internet."""
import json
import secrets
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import parse_qs, urlsplit

SITE = Path(__file__).resolve().parent.parent / "website"
KINDS = {".html": "text/html", ".js": "text/javascript", ".css": "text/css", ".png": "image/png", ".webp": "image/webp", ".ttf": "font/ttf"}


class TestMailbox:
    def __init__(self):
        self.notes, self.news, self.refuses, self.lines = [], threading.Condition(), False, 0
        box = self

        class Page(BaseHTTPRequestHandler):
            protocol_version = "HTTP/1.1"

            def log_message(self, *_):
                pass

            def say(self, code, content, kind="application/json"):
                self.send_response(code)
                self.send_header("Content-Type", kind)
                self.send_header("Content-Length", str(len(content)))
                self.send_header("Access-Control-Allow-Origin", "*")
                self.end_headers()
                self.wfile.write(content)

            def do_POST(self):
                content = self.rfile.read(int(self.headers["Content-Length"])).decode()
                if self.headers["Origin"]:
                    return self.say(403, b'{"error": "blocked"}')
                if box.refuses or len(content) > 4096:
                    return self.say(429 if box.refuses else 413, b"{}")
                note = box.add(self.path.strip("/"), content)
                self.say(200, json.dumps(note).encode())

            def do_GET(self):
                place = urlsplit(self.path)
                parts = place.path.strip("/").split("/")
                if len(parts) != 2 or parts[1] not in ("json", "sse") or "." in parts[0]:
                    file = SITE / ("play.html" if place.path == "/play" else place.path.strip("/"))
                    return self.say(200, file.read_bytes(), KINDS[file.suffix]) if file.is_file() else self.say(404, b"")
                since, is_page = parse_qs(place.query).get("since", ["none"])[0], parts[1] == "sse"
                self.send_response(200)
                self.send_header("Content-Type", "text/event-stream" if is_page else "application/x-ndjson")
                self.send_header("Access-Control-Allow-Origin", "*")
                self.send_header("Connection", "close")
                self.end_headers()
                self.close_connection = True
                known = next((i + 1 for i, note in enumerate(box.notes) if note["id"] == since), None)
                at = known if known is not None else 0 if since.isdigit() else len(box.notes)
                box.lines += 1
                try:
                    self.tell({"id": secrets.token_hex(6), "time": int(time.time()), "event": "open", "topic": parts[0]}, is_page)
                    while True:
                        with box.news:
                            box.news.wait_for(lambda: len(box.notes) > at, 2)
                            new, at = box.notes[at:], len(box.notes)
                        for note in new:
                            if note["topic"] == parts[0] and not (since.isdigit() and note["time"] < int(since)):
                                self.tell(note, is_page)
                        if not new:
                            self.tell({"id": secrets.token_hex(6), "time": int(time.time()), "event": "keepalive", "topic": parts[0]}, is_page)
                except OSError:
                    pass
                box.lines -= 1

            def tell(self, note, is_page):
                text = json.dumps(note)
                self.wfile.write((f"{'' if note['event'] == 'message' else 'event: ' + note['event'] + chr(10)}data: {text}\n\n" if is_page else text + "\n").encode())
                self.wfile.flush()

        class Server(ThreadingHTTPServer):
            daemon_threads = True

            def handle_error(self, *_):
                pass  # a browser hangs up whenever it likes

        self.server = Server(("127.0.0.1", 0), Page)
        self.address = f"http://127.0.0.1:{self.server.server_port}"
        threading.Thread(target=self.server.serve_forever, daemon=True).start()

    def add(self, topic, content):
        note = {"id": secrets.token_hex(6), "time": int(time.time()), "event": "message", "topic": topic, "message": content}
        with self.news:
            self.notes.append(note)
            self.news.notify_all()
        return note

    def page(self, key):
        """The friend's page, which asks this mailbox."""
        return f"{self.address}/play?box={self.address}#{key}"

    def close(self):
        self.server.shutdown()
        self.server.server_close()
