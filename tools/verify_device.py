"""Перевірка прив'язки: чи пускає плата HTTP тільки з ключем з device.json.

    python tools/verify_device.py

Читает %APPDATA%\\AquaDeck\\device.json (IP + ключ), затем дергает /api/info:
  • з ключем       -> чекаємо 200 і тіло з fw/mac;
  • без ключа      -> чекаємо 403;
  • з чужим ключем -> чекаємо 403.
Повертає 0, якщо всі три пункти збіглися.
"""

import json
import os
import pathlib
import sys
import urllib.error
import urllib.request

CONFIG = pathlib.Path(os.environ.get("APPDATA", "")) / "AquaDeck" / "device.json"


def request(url: str, key: str | None) -> tuple[int, str]:
    req = urllib.request.Request(url)
    if key is not None:
        req.add_header("X-Key", key)
    try:
        with urllib.request.urlopen(req, timeout=6) as response:
            return response.status, response.read().decode("utf-8", "replace")
    except urllib.error.HTTPError as error:
        return error.code, ""
    except Exception as error:  # noqa: BLE001 - друкуємо причину як є
        return 0, str(error)


def main() -> int:
    if not CONFIG.exists():
        print(f"нет файла привязки: {CONFIG}")
        return 2

    record = json.loads(CONFIG.read_text(encoding="utf-8"))
    ip = record.get("ip", "")
    key = record.get("key", "")
    if not ip or not key:
        print("в device.json нет ip или ключа")
        return 2

    url = f"http://{ip}/api/info"
    print(f"плата: {record.get('mac')} · {ip} · ключ {key[:8]}...")

    status_ok, body_ok = request(url, key)
    status_none, _ = request(url, None)
    status_bad, _ = request(url, "0" * 32)

    print(f"  с ключом:        {status_ok} ({body_ok.strip().replace(chr(10), ' ')[:80]})")
    print(f"  без ключа:       {status_none}")
    print(f"  с чужим ключом:  {status_bad}")

    passed = status_ok == 200 and "mac=" in body_ok and status_none == 403 and status_bad == 403
    print("итог:", "PASS" if passed else "FAIL")
    return 0 if passed else 1


if __name__ == "__main__":
    sys.exit(main())
