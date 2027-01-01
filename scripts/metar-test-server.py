#!/usr/bin/env python3
"""Local METAR test server for verifying custom METAR polling intervals.

Serves a fresh METAR for any station on every request:

    GET /{icao}       -> METAR text
    GET /{icao}.txt   -> METAR text

The observation time is the current UTC time and the weather cycles through a
set of reports on each request, so every poll visibly changes the ATIS.
Stations starting with K or P (US/Caribbean/Pacific) get FAA formatting:
statute-mile visibility, Fahrenheit temps, A2992-style altimeter, SKC instead
of CAVOK. All other stations get WMO/ICAO formatting (meters, QNH, CAVOK).

Usage:
    python3 scripts/metar-test-server.py [port]     # default 8080

Point a station's custom METAR URL at e.g. http://localhost:8080/{icao}.txt
"""

import sys
from datetime import datetime, timezone
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

# Cycled in order; each request returns the next one so polls are distinguishable.
# WMO/ICAO reports: metric visibility, Celsius, QNH in hPa.
WMO_REPORTS = [
    "05015KT 9999 OVC006 M00/M01 Q1005",
    "07022G35KT 6000 -SN BKN004 M01/M03 Q1002",
    "24008KT CAVOK 12/08 Q1015",
    "31018G40KT 2500 RA BKN002 M04/M02 Q0998",
    "03005KT 9999 FEW030 18/09 Q1018",
]

# FAA reports: statute miles, Fahrenheit temps (the decoder still labels them
# Celsius, which is fine for interval testing), inHg altimeter, SKC not CAVOK.
FAA_REPORTS = [
    "05015KT 10SM OVC006 M01/M02 A2962",
    "07022G35KT 3SM -SN BKN004 M02/M00 A2955",
    "24008KT 10SM SKC 54/26 A3015",
    "31018G40KT 1 1/2SM RA BKN002 M04/M02 A2945",
    "03005KT 10SM FEW030 64/35 A3020",
]

_counter = 0


def make_metar(icao: str) -> str:
    global _counter
    icao = icao.upper()
    now = datetime.now(timezone.utc)
    day = now.strftime("%d")
    time_ = now.strftime("%H%M")
    reports = FAA_REPORTS if icao.startswith(("K", "P")) else WMO_REPORTS
    body = reports[_counter % len(reports)]
    _counter += 1
    return f"METAR {icao} {day}{time_}Z {body}="


class Handler(BaseHTTPRequestHandler):
    def do_GET(self):
        icao = self.path.strip("/").removesuffix(".txt").split("?")[0]
        if not icao or len(icao) > 6:
            self.send_error(404, "Use /{icao} or /{icao}.txt")
            return
        payload = make_metar(icao).encode()
        self.send_response(200)
        self.send_header("Content-Type", "text/plain; charset=utf-8")
        self.send_header("Content-Length", str(len(payload)))
        self.end_headers()
        self.wfile.write(payload)

    def log_message(self, fmt, *args):
        sys.stderr.write(f"[metar-test] {self.address_string()} {fmt % args}\n")


if __name__ == "__main__":
    port = int(sys.argv[1]) if len(sys.argv) > 1 else 8080
    server = ThreadingHTTPServer(("127.0.0.1", port), Handler)
    print(f"[metar-test] serving METARs on http://127.0.0.1:{port}/{{icao}}.txt", flush=True)
    server.serve_forever()
