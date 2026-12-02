"""Перевірка підключення плати до мережі по USB (пароль береться зі змінних оточення).

    set WIFI_SSID=...  && set WIFI_PASS=...  && python tools/wifi_try.py COM4

Друкує переходи статусу WiFi від плати й підсумкову відповідь.
"""

import os
import sys
import time

import serial

PORT = sys.argv[1] if len(sys.argv) > 1 else "COM4"
SSID = os.environ.get("WIFI_SSID", "")
PASSWORD = os.environ.get("WIFI_PASS", "")

if not SSID:
    raise SystemExit("нет WIFI_SSID в окружении")


def read_for(port, seconds):
    deadline = time.time() + seconds
    data = b""
    while time.time() < deadline:
        data += port.read(512)
    return [line for line in data.decode("utf-8", "replace").splitlines() if line.strip()]


def main() -> int:
    port = serial.Serial(PORT, 115200, timeout=0.4)
    port.dtr = False
    port.rts = False
    port.reset_input_buffer()

    print(f"плата: {PORT} | сеть: {SSID} | пароль: {'*' * len(PASSWORD)}")
    command = f"CONNECT\t{SSID}\t{PASSWORD}\n"
    port.write(command.encode("utf-8"))
    port.flush()

    for line in read_for(port, 26):
        print("  <", line)

    port.write(b"INFO\n")
    port.flush()
    for line in read_for(port, 1.5):
        print("  <", line)

    port.close()
    return 0


if __name__ == "__main__":
    sys.exit(main())
