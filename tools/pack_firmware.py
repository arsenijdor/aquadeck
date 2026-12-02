"""Кладе зібрану прошивку в ресурси застосунку разом із маніфестом.

    python tools/pack_firmware.py

Читає ім'я версії з firmware/deck/deck.ino (FW_VERSION), копіює
build-esp8266/deck.ino.bin в app/AquaDeck.App/Resources/firmware/deck.bin
і пише manifest.json (версія, розмір, sha256).
"""

import hashlib
import json
import pathlib
import re

ROOT = pathlib.Path(__file__).resolve().parent.parent
SKETCH = ROOT / "firmware" / "deck" / "deck.ino"
BUILD_BIN = ROOT / "firmware" / "deck" / "build-esp8266" / "deck.ino.bin"
OUT_DIR = ROOT / "app" / "AquaDeck.App" / "Resources" / "firmware"


def main() -> None:
    if not BUILD_BIN.exists():
        raise SystemExit(f"нет собранной прошивки: {BUILD_BIN}\nсначала: firmware\\deck\\tools\\flash.ps1")

    source = SKETCH.read_text(encoding="utf-8")
    match = re.search(r'#define\s+FW_VERSION\s+"([^"]+)"', source)
    if not match:
        raise SystemExit("не нашёл FW_VERSION в deck.ino")
    version = match.group(1)

    # Бін міг залишитися від минулого збирання: тоді застосунок повіз би стару прошивку.
    if version.encode() not in BUILD_BIN.read_bytes():
        raise SystemExit(
            f"{BUILD_BIN.name} не содержит строку версии {version} — "
            "пересобери прошивку: firmware.cmd"
        )

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    target = OUT_DIR / "deck.bin"
    target.write_bytes(BUILD_BIN.read_bytes())

    manifest = {
        "version": version,
        "file": "deck.bin",
        "size": target.stat().st_size,
        "sha256": hashlib.sha256(target.read_bytes()).hexdigest(),
    }
    (OUT_DIR / "manifest.json").write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8"
    )

    print(f"ok: прошивка {version}, {manifest['size']} байт -> {target}")


if __name__ == "__main__":
    main()
