"""Перевірка заливки анімації на плату по HTTP.

    python tools/upload_anim.py            # залити тестову анімацію
    python tools/upload_anim.py --clear    # повернути акваріум

Кодує кадри тим самим RLE, що й прошивка, і постить блоб на /api/anim з ключем з device.json.
"""

import json
import os
import struct
import sys
import urllib.request

W, H, STRIDE = 128, 64, 16


def blank() -> bytearray:
    return bytearray(STRIDE * H)


def put(frame: bytearray, x: int, y: int) -> None:
    if 0 <= x < W and 0 <= y < H:
        frame[y * STRIDE + (x >> 3)] |= 1 << (x & 7)


def rle(data: bytes) -> bytes:
    out = bytearray()
    i, n = 0, len(data)
    while i < n:
        j = i
        while j < n and data[j] == data[i] and j - i < 128:
            j += 1
        run = j - i
        if run >= 3:
            out.append(0x7F + run)
            out.append(data[i])
            i = j
            continue

        literal = bytearray()
        k = i
        while k < n and len(literal) < 128:
            r = k
            while r < n and data[r] == data[k] and r - k < 128:
                r += 1
            if r - k >= 3:
                break
            literal.append(data[k])
            k += 1
        out.append(len(literal) - 1)
        out.extend(literal)
        i = k
    return bytes(out)


def build() -> bytes:
    frames = []
    for f in range(16):
        canvas = blank()
        # рухома рамка + стрибучий квадрат
        for x in range(W):
            put(canvas, x, 0)
            put(canvas, x, H - 1)
        for y in range(H):
            put(canvas, 0, y)
            put(canvas, W - 1, y)
        bx = 4 + f * 7
        for yy in range(6):
            for xx in range(8):
                put(canvas, bx + xx, 26 + yy)
        frames.append(bytes(canvas))

    blob = bytearray(b"AQD1")
    blob += struct.pack("<HHHH", len(frames), W, H, 60)
    for frame in frames:
        packed = rle(frame)
        blob += struct.pack("<H", len(packed)) + packed
    return bytes(blob)


def config() -> tuple[str, str]:
    path = os.path.join(os.environ["APPDATA"], "AquaDeck", "device.json")
    if not os.path.exists(path):
        raise SystemExit("нет device.json — сначала настрой плату в приложении")
    record = json.load(open(path, encoding="utf-8"))
    ip = record.get("Ip") or record.get("ip") or ""
    key = record.get("Key") or record.get("key") or ""
    return ip, key


def main() -> int:
    ip, key = config()
    clear = "--clear" in sys.argv

    if clear:
        request = urllib.request.Request(f"http://{ip}/api/anim/clear", method="POST")
        request.add_header("X-Key", key)
        with urllib.request.urlopen(request, timeout=10) as response:
            print("clear:", response.status, response.read().decode())
        return 0

    blob = build()
    print(f"блоб: {len(blob)} байт, 16 кадров по 60 мс")

    boundary = "----AquaDeckBoundary7d3f"
    head = (
        f"--{boundary}\r\n"
        f"Content-Disposition: form-data; name=\"file\"; filename=\"anim.bin\"\r\n"
        f"Content-Type: application/octet-stream\r\n\r\n"
    ).encode()
    tail = f"\r\n--{boundary}--\r\n".encode()
    body = head + blob + tail

    request = urllib.request.Request(f"http://{ip}/api/anim", data=body, method="POST")
    request.add_header("X-Key", key)
    request.add_header("Content-Type", f"multipart/form-data; boundary={boundary}")
    with urllib.request.urlopen(request, timeout=30) as response:
        print("upload:", response.status, response.read().decode())
    return 0


if __name__ == "__main__":
    sys.exit(main())
