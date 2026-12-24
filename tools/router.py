"""A pretend router for the tests: opens and closes ports like a real one, but only in a list. The real router is never touched.

It behaves like a real one that was tried: it refuses the usual way to close a port and only knows the newer one."""
import re
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

OUTSIDE = "203.0.113.7"  # an address that is reserved for examples
KIND = "urn:schemas-upnp-org:service:WANIPConnection:2"


class TestRouter:
    def __init__(self, outside=OUTSIDE, refuses=False):
        self.outside, self.refuses, self.ports, self.changes = outside, refuses, {}, []
        router = self

        class Page(BaseHTTPRequestHandler):
            def log_message(self, *_):
                pass

            def say(self, code, text):
                self.send_response(code)
                self.send_header("Content-Length", str(len(text)))
                self.end_headers()
                self.wfile.write(text.encode())

            def do_GET(self):
                self.say(200, f'<?xml version="1.0"?><root xmlns="urn:schemas-upnp-org:device-1-0"><device><serviceList><service><serviceType>{KIND}</serviceType><controlURL>/control</controlURL></service></serviceList></device></root>')

            def do_POST(self):
                asked = self.rfile.read(int(self.headers["Content-Length"])).decode()
                what = self.headers["SOAPAction"].strip('"').split("#")[1]
                code, answer = router.do(what, dict(re.findall(r"<(New\w+)>(.*?)</\1>", asked)))
                self.say(200 if code == 200 else 500, f'<s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"><s:Body>' + (
                    f'<u:{what}Response xmlns:u="{KIND}">' + "".join(f"<{k}>{v}</{k}>" for k, v in answer.items()) + f"</u:{what}Response>" if code == 200 else
                    f"<s:Fault><detail><UPnPError><errorCode>{code}</errorCode></UPnPError></detail></s:Fault>") + "</s:Body></s:Envelope>")

        self.server = ThreadingHTTPServer(("127.0.0.1", 0), Page)
        self.address = f"http://127.0.0.1:{self.server.server_port}/about.xml"
        threading.Thread(target=self.server.serve_forever, daemon=True).start()

    def do(self, what, values):
        if what == "GetExternalIPAddress":
            return 200, {"NewExternalIPAddress": self.outside}
        port = values.get("NewProtocol"), int(values.get("NewExternalPort") or values.get("NewStartPort") or 0)
        if what == "GetSpecificPortMappingEntry":
            return (200, self.ports[port]) if port in self.ports else (714, {})
        self.changes.append((what, *port))
        if self.refuses:
            return 606, {}
        if what == "AddPortMapping":
            self.ports[port] = {name: values[name] for name in ("NewInternalPort", "NewInternalClient", "NewEnabled", "NewPortMappingDescription", "NewLeaseDuration")}
            return 200, {}
        if what == "DeletePortMappingRange":
            return (200, {}) if self.ports.pop(port, None) else (714, {})
        return 402, {}

    def close(self):
        self.server.shutdown()
        self.server.server_close()
