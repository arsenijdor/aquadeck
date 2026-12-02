"""Кладе зібрану прошивку в ресурси застосунку — по одному пакету на профіль екрана.

    python tools/pack_firmware.py

Профілі: sh1106 (1.3", тека build-esp8266) і ssd1306 (0.96", build-esp8266-ssd1306).
Читає версію з firmware/deck/deck.ino (FW_VERSION), копіює бін у
app/AquaDeck.App/Resources/firmware/<профіль>/deck.bin і пише manifest.json
(версія, профіль, розмір, sha256). Якщо в біні немає цієї версії — це стара збірка,
і скрипт зупиняється: застосунок повіз би чужу прошивку.
"""

import hashlib
import json
import pathlib
import re

ROOT = pathlib.Path(__file__).resolve().parent.parent
SKETCH = ROOT / "firmware" / "deck" / "deck.ino"
OUT_DIR = ROOT / "app" / "AquaDeck.App" / "Resources" / "firmware"

# профіль -> тека збирання (див. flash.ps1 -Profile)
PROFILES = {
    "sh1106": ROOT / "firmware" / "deck" / "build-esp8266" / "deck.ino.bin",
    "ssd1306": ROOT / "firmware" / "deck" / "build-esp8266-ssd1306" / "deck.ino.bin",
}


def read_version() -> str:
    match = re.search(r'#define\s+FW_VERSION\s+"([^"]+)"', SKETCH.read_text(encoding="utf-8"))
    if not match:
        raise SystemExit("не нашёл FW_VERSION в deck.ino")
    return match.group(1)


def pack(profile: str, source: pathlib.Path, version: str, required: bool) -> bool:
    if not source.exists():
        if required:
            raise SystemExit(
                f"нет собранной прошивки профиля {profile}: {source}\n"
                f"собери: firmware.cmd (или firmware.cmd -Profile {profile})"
            )
        print(f"пропуск {profile}: {source.name} не собран")
        return False

    data = source.read_bytes()
    if version.encode() not in data:
        raise SystemExit(
            f"{source} не содержит версию {version} — это сборка другой версии, "
            "пересобери прошивку: firmware.cmd"
        )

    target_dir = OUT_DIR / profile
    target_dir.mkdir(parents=True, exist_ok=True)
    target = target_dir / "deck.bin"
    target.write_bytes(data)

    manifest = {
        "version": version,
        "profile": profile,
        "file": "deck.bin",
        "size": len(data),
        "sha256": hashlib.sha256(data).hexdigest(),
    }
    (target_dir / "manifest.json").write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8"
    )
    print(f"ok: {profile} {version}, {len(data)} байт -> {target}")
    return True


def main() -> None:
    version = read_version()

    # старий формат (файли прямо в Resources/firmware) більше не потрібен
    for legacy in ("deck.bin", "manifest.json"):
        path = OUT_DIR / legacy
        if path.exists():
            path.unlink()

    packed = 0
    for index, (profile, source) in enumerate(PROFILES.items()):
        # профіль за замовчуванням обов'язковий, решта — за наявності
        if pack(profile, source, version, required=index == 0):
            packed += 1

    if packed == 0:
        raise SystemExit("не упаковано жодного профілю")


if __name__ == "__main__":
    main()
