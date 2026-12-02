"""Перевірка USB-протоколу плати AquaDeck.

    python tools/deck_probe.py COM4

Пише команди, друкує відповіді, наприкінці робить FORGET — щоб не залишити
на платі тестовий ключ прив'язки.
"""

import sys
import time

import serial

PORT = sys.argv[1] if len(sys.argv) > 1 else "COM4"
BAUD = 115200
TEST_KEY = "0123456789abcdef0123456789abcdef"


def open_port():
    port = serial.Serial()
    port.port = PORT
    port.baudrate = BAUD
    port.timeout = 0.4
    port.dtr = False
    port.rts = False
    port.open()
    port.reset_input_buffer()
    return port


def read_lines(port, seconds):
    deadline = time.time() + seconds
    data = b""
    while time.time() < deadline:
        data += port.read(512)
    text = data.decode("utf-8", "replace")
    return [line for line in text.splitlines() if line.strip()]


def send(port, command, wait=2.0):
    print(">>", command.replace("\t", " <tab> "))
    port.write((command + "\n").encode("utf-8"))
    port.flush()
    lines = read_lines(port, wait)
    for line in lines:
        print("  <", line)
    return lines


def main():
    port = open_port()
    print("порт:", PORT, "| ждём строки загрузки")
    for line in read_lines(port, 1.5):
        print("  <", line)

    send(port, "PING", 1.5)
    send(port, "INFO", 1.5)
    send(port, "STATUS", 1.5)

    print("\n--- скан сетей ---")
    send(port, "SCAN", 12.0)

    print("\n--- подключение к несуществующей сети (проверка ошибки) ---")
    send(port, "CONNECT\tno-such-network-test\twrongpass", 20.0)

    print("\n--- привязка ключа ---")
    send(port, "PAIR\t" + TEST_KEY, 2.0)
    send(port, "STATUS", 1.5)

    print("\n--- уборка: FORGET и перезагрузка ---")
    send(port, "FORGET", 2.0)
    send(port, "STATUS", 1.5)
    send(port, "REBOOT", 1.0)

    port.close()
    print("\nготово")


if __name__ == "__main__":
    main()
