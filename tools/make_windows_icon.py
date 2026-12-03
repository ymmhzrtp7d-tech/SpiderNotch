#!/usr/bin/env python3
"""Builds the Windows icon (windows/src/SpiderNotch.Windows/Assets/SpiderNotch.ico)
from the Mac app icon, so both apps look the same.

Needs macOS (iconutil and sips). Usage:
    python3 tools/make_windows_icon.py

An .ico file is a small header plus one picture per size. The 256-pixel
picture is stored as PNG; the smaller ones as classic 32-bit bitmaps, which
every part of Windows (tray, taskbar, installer) reads. No image library is
needed: the PNGs that sips writes are decoded below with zlib.
"""

import os
import struct
import subprocess
import sys
import tempfile
import zlib


def decode_png(png: bytes):
    """Returns (width, height, rows of RGBA bytes) for an 8-bit RGB/RGBA, non-interlaced PNG."""
    assert png[:8] == b"\x89PNG\r\n\x1a\n", "not a PNG"
    position = 8
    width = height = color_type = 0
    compressed = b""
    while position < len(png):
        length, kind = struct.unpack(">I4s", png[position:position + 8])
        chunk = png[position + 8:position + 8 + length]
        position += 12 + length
        if kind == b"IHDR":
            width, height, depth, color_type, _, _, interlace = struct.unpack(">IIBBBBB", chunk)
            assert depth == 8 and color_type in (2, 6) and interlace == 0, "unsupported PNG"
        elif kind == b"IDAT":
            compressed += chunk
        elif kind == b"IEND":
            break
    channels = 4 if color_type == 6 else 3
    raw = zlib.decompress(compressed)
    stride = width * channels
    rows = []
    previous = bytearray(stride)
    index = 0
    for _ in range(height):
        kind = raw[index]
        line = bytearray(raw[index + 1:index + 1 + stride])
        index += 1 + stride
        for i in range(stride):
            left = line[i - channels] if i >= channels else 0
            up = previous[i]
            corner = previous[i - channels] if i >= channels else 0
            if kind == 1:
                line[i] = (line[i] + left) & 0xFF
            elif kind == 2:
                line[i] = (line[i] + up) & 0xFF
            elif kind == 3:
                line[i] = (line[i] + ((left + up) >> 1)) & 0xFF
            elif kind == 4:
                p = left + up - corner
                pa, pb, pc = abs(p - left), abs(p - up), abs(p - corner)
                predictor = left if pa <= pb and pa <= pc else (up if pb <= pc else corner)
                line[i] = (line[i] + predictor) & 0xFF
        previous = line
        if channels == 3:
            line = bytearray(b"".join(bytes(line[i:i + 3]) + b"\xff" for i in range(0, stride, 3)))
        rows.append(bytes(line))
    return width, height, rows


def bitmap_entry(png: bytes) -> bytes:
    """A 32-bit BGRA bitmap (bottom row first) with its transparency mask, as an .ico wants it."""
    width, height, rows = decode_png(png)
    header = struct.pack("<IiiHHIIiiII", 40, width, height * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    pixels = b""
    for row in reversed(rows):
        pixels += b"".join(bytes((row[i + 2], row[i + 1], row[i], row[i + 3])) for i in range(0, len(row), 4))
    mask_stride = ((width + 31) // 32) * 4
    mask = b""
    for row in reversed(rows):
        bits = bytearray(mask_stride)
        for x in range(width):
            if row[x * 4 + 3] == 0:
                bits[x // 8] |= 0x80 >> (x % 8)
        mask += bytes(bits)
    return header + pixels + mask

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SOURCE = os.path.join(ROOT, "SpiderNotch", "Resources", "AppIcon.icns")
OUTPUT = os.path.join(ROOT, "windows", "src", "SpiderNotch.Windows", "Assets", "SpiderNotch.ico")
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]


def main() -> int:
    with tempfile.TemporaryDirectory() as work:
        iconset = os.path.join(work, "app.iconset")
        subprocess.run(["iconutil", "-c", "iconset", "-o", iconset, SOURCE], check=True)
        biggest = os.path.join(iconset, "icon_512x512@2x.png")
        if not os.path.exists(biggest):
            biggest = os.path.join(iconset, "icon_512x512.png")
        pictures = []
        for size in SIZES:
            out = os.path.join(work, f"{size}.png")
            subprocess.run(["sips", "-z", str(size), str(size), biggest, "--out", out],
                           check=True, stdout=subprocess.DEVNULL)
            with open(out, "rb") as handle:
                pictures.append((size, handle.read()))

    header = struct.pack("<HHH", 0, 1, len(pictures))
    offset = 6 + 16 * len(pictures)
    entries = b""
    data = b""
    for size, png in pictures:
        side = 0 if size >= 256 else size  # 0 means 256 in an .ico
        picture = png if size >= 256 else bitmap_entry(png)
        entries += struct.pack("<BBBBHHII", side, side, 0, 0, 1, 32, len(picture), offset + len(data))
        data += picture
    os.makedirs(os.path.dirname(OUTPUT), exist_ok=True)
    with open(OUTPUT, "wb") as handle:
        handle.write(header + entries + data)
    print(f"Wrote {os.path.relpath(OUTPUT, ROOT)} ({len(pictures)} sizes)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
