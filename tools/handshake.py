"""Сирий лог обміну: PING -> CONNECT, з часовими мітками.

    set WIFI_SSID=.. && set WIFI_PASS=.. && python tools/handshake.py COM4
"""

import os
import sys
import time

import serial

PORT = sys.argv[1] if len(sys.argv) > 1 else "COM4"
SSID = os.environ["WIFI_SSID"]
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
    print(f"{time.time() - started:6.2f}s  {text}")


def pump(seconds: float) -> None:
    deadline = time.time() + seconds
    buffer = b""
    while time.time() < deadline:
        chunk = port.read(4096)
        if not chunk:
            continue
        buffer += chunk
        while b"\n" in buffer:
            line, _, buffer = buffer.partition(b"\n")
            text = line.decode("utf-8", "replace").strip()
            if text:
                log(f"< {text}")


log("жду загрузку платы")
pump(3.0)

for attempt in range(6):
    port.write(b"PING\n")
    port.flush()
    log(f"> PING ({attempt + 1})")
    pump(1.0)

command = f"CONNECT\t{SSID}\t{PASSWORD}\n"
port.write(command.encode())
port.flush()
log(f"> CONNECT {SSID} (пароль из окружения)")
pump(30.0)

log("готово")
port.close()
