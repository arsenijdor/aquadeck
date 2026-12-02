"""Повторює послідовність застосунку: probe -> scan -> connect.

    set WIFI_SSID=.. && set WIFI_PASS=.. && python tools/app_sequence.py COM4

Друкує все, що відповідає плата, з часовими мітками — щоб зрозуміти,
який статус вона повертає на кроці підключення.
"""

import os
import sys
import time

import serial

PORT = sys.argv[1] if len(sys.argv) > 1 else "COM4"
SSID = os.environ["WIFI_SSID"]
PASSWORD = os.environ["WIFI_PASS"]

t0 = time.time()


def stamp() -> str:
    return f"{time.time() - t0:6.2f}s"


def open_port() -> serial.Serial:
    port = serial.Serial()
    port.port = PORT
    port.baudrate = 115200
    port.timeout = 0.2
    port.dtr = False
    port.rts = False
    port.open()
    return port


def drain(port: serial.Serial, seconds: float, tag: str = "") -> list[str]:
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
                print(f"{stamp()}  <{tag}> {text}")
                lines.append(text)
    return lines


def ensure_ready(port: serial.Serial, timeout: float = 7.0) -> bool:
    deadline = time.time() + timeout
    while time.time() < deadline:
        port.write(b"PING\n")
        port.flush()
        print(f"{stamp()}  > PING")
        lines = drain(port, 1.2)
        if any(line.startswith("PONG\t") for line in lines):
            return True
    return False


print(f"{stamp()} --- шаг 1: probe ---")
port = open_port()
ensure_ready(port, 5)
port.close()

print(f"{stamp()} --- шаг 2: scan ---")
port = open_port()
ensure_ready(port)
port.write(b"SCAN\n")
port.flush()
print(f"{stamp()}  > SCAN")
drain(port, 12)
port.close()

print(f"{stamp()} --- шаг 3: connect ---")
port = open_port()
ensure_ready(port)
port.write(f"CONNECT\t{SSID}\t{PASSWORD}\n".encode())
port.flush()
print(f"{stamp()}  > CONNECT {SSID}")
drain(port, 32)
port.close()

print(f"{stamp()} готово")
