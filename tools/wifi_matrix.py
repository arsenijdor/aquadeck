"""Перебір мереж з одним паролем: до якої взагалі пускає і з яким кодом.

    set WIFI_PASS=.. && python tools/wifi_matrix.py COM4
"""

import os
import sys
import time

import serial

PORT = sys.argv[1] if len(sys.argv) > 1 else "COM4"
PASSWORD = os.environ["WIFI_PASS"]

port = serial.Serial()
port.port = PORT
port.baudrate = 115200
port.timeout = 0.2
port.dtr = False
port.rts = False
port.open()

started = time.time()


def log(text: str) -> None:
    print(f"{time.time() - started:6.1f}s  {text}")


def read_lines(seconds: float) -> list[str]:
    deadline = time.time() + seconds
    buffer = b""
    lines: list[str] = []
    while time.time() < deadline:
        chunk = port.read(4096)
        if not chunk:
            continue
        buffer += chunk
        while b"\n" in buffer:
            line, _, buffer = buffer.partition(b"\n")
            text = line.decode("utf-8", "replace").strip()
            if text:
                lines.append(text)
    return lines


def command(text: str, seconds: float) -> list[str]:
    port.reset_input_buffer()
    port.write((text + "\n").encode("utf-8"))
    port.flush()
    return read_lines(seconds)


time.sleep(3.0)
command("PING", 1.5)

log("сканирую")
networks: list[tuple[str, int, str, str, int]] = []
for line in command("SCAN", 12):
    if line.startswith("NET\t"):
        parts = line.split("\t")
        ssid = parts[1] if len(parts) > 1 else ""
        rssi = int(parts[2]) if len(parts) > 2 else 0
        enc = parts[3] if len(parts) > 3 else "?"
        code = parts[4] if len(parts) > 4 else "?"
        bssid = parts[5] if len(parts) > 5 else "?"
        networks.append((ssid, rssi, enc, bssid, int(parts[6]) if len(parts) > 6 else 0))
        print(f"  {ssid or '(скрытая)':<20} {rssi:>4} dBm  enc={enc}({code})  {bssid}  ch={parts[6] if len(parts) > 6 else '?'}")

candidates = [n for n in networks if n[0]]
candidates.sort(key=lambda n: -n[1])

print()
for ssid, rssi, enc, bssid, channel in candidates[:4]:
    log(f"пробую {ssid} ({rssi} dBm)")
    answers = command(f"CONNECT\t{ssid}\t{PASSWORD}", 24)
    verdict = next((line for line in answers if line.startswith(("OK", "ERR"))), "(нет ответа)")
    log(f"  -> {verdict}")
    for line in answers:
        if line.startswith("LOG"):
            print(f"        {line}")
    print()

port.close()
log("готово")
