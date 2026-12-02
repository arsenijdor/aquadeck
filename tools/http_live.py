"""Жива перевірка HTTP-доступу на платі: з ключем, без ключа, з чужим ключем.

    python tools/http_live.py 192.168.1.57 [ключ]

Якщо ключ не задано — генерується й надсилається платі командою PAIR по USB.
"""

import secrets
import sys
import time
import urllib.error
import urllib.request

import serial

IP = sys.argv[1] if len(sys.argv) > 1 else ""
KEY = sys.argv[2] if len(sys.argv) > 2 else ""

if not IP:
    raise SystemExit("укажи IP платы первым аргументом")


def get(url: str, key: str | None) -> tuple[int, str]:
    request = urllib.request.Request(url)
    if key is not None:
        request.add_header("X-Key", key)
    try:
        with urllib.request.urlopen(request, timeout=6) as response:
            return response.status, response.read().decode("utf-8", "replace").strip()
    except urllib.error.HTTPError as error:
        return error.code, ""
    except Exception as error:  # noqa: BLE001
        return 0, str(error)


def pair_over_usb(key: str) -> None:
    port = serial.Serial()
    port.port = "COM4"
    port.baudrate = 115200
    port.timeout = 0.5
    port.dtr = False
    port.rts = False
    port.open()
    time.sleep(2.0)
    port.reset_input_buffer()
    port.write(f"PAIR\t{key}\n".encode())
    port.flush()
    time.sleep(1.0)
    time.sleep(1.0)
    print("USB:", port.read(2048).decode("utf-8", "replace").strip())
    port.write(b"STATUS\n")
    port.flush()
    time.sleep(1.0)
    print("STATUS:", port.read(2048).decode("utf-8", "replace").strip())
    port.close()


def main() -> int:
    global KEY
    if not KEY:
        KEY = secrets.token_hex(16)
        print(f"ключ сгенерирован ({KEY[:8]}...), отправляю PAIR по USB")
        pair_over_usb(KEY)

    url = f"http://{IP}/api/info"
    ok, body = get(url, KEY)
    none, _ = get(url, None)
    bad, _ = get(url, "0" * 32)

    print(f"  с ключом:       {ok} | {body.replace(chr(10), ' ')[:70]}")
    print(f"  без ключа:      {none}")
    print(f"  с чужим ключом: {bad}")

    passed = ok == 200 and "mac=" in body and none == 403 and bad == 403
    print("итог:", "PASS" if passed else "FAIL")
    return 0 if passed else 1


if __name__ == "__main__":
    sys.exit(main())
