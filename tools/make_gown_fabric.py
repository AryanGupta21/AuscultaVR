#!/usr/bin/env python3
"""Write the gown's tiling fabric: pale blue with a small diamond print.

Usage: make_gown_fabric.py OUTPUT.png
"""

import struct
import sys
import zlib

import numpy as np

SIZE = 1024
REPEATS = 16
BASE = np.array([205, 226, 236], dtype=np.float32)
PRINT = np.array([150, 182, 204], dtype=np.float32)


def fabric():
    y, x = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32) / SIZE
    cell_x = np.abs(((x * REPEATS) % 1.0) - 0.5)
    cell_y = np.abs(((y * REPEATS) % 1.0) - 0.5)
    offset_x = np.abs(((x * REPEATS + 0.5) % 1.0) - 0.5)
    offset_y = np.abs(((y * REPEATS + 0.5) % 1.0) - 0.5)
    diamond = np.minimum(cell_x + cell_y, offset_x + offset_y)
    mask = np.clip((0.14 - diamond) / 0.02, 0.0, 1.0)[..., None]
    weave = 1.0 + 0.018 * (np.sin(x * SIZE * 1.6) + np.sin(y * SIZE * 1.6))[..., None]
    return np.clip((BASE * (1.0 - mask) + PRINT * mask) * weave, 0, 255).astype(np.uint8)


def write_png(path, pixels):
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))

    height, width, _ = pixels.shape
    raw = b"".join(b"\x00" + pixels[row].tobytes() for row in range(height))
    with open(path, "wb") as out:
        out.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
                  + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


if __name__ == "__main__":
    write_png(sys.argv[1], fabric())
