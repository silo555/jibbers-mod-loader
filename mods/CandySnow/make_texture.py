"""Writes assets/textures/snow.png: 1024x1024 pink/white candy stripes with light noise (pure stdlib PNG writer)."""
import struct, zlib, random, math, os
W = H = 1024
random.seed(7)
rows = []
for y in range(H):
    row = bytearray([0])  # filter: none
    for x in range(W):
        stripe = (math.sin((x + y) * 2 * math.pi / 128) + 1) / 2          # diagonal stripes
        n = random.randint(-10, 10)
        r = 255
        g = int(150 + 105 * stripe) + n
        b = int(200 + 55 * stripe) + n
        row += bytes((r, max(0, min(255, g)), max(0, min(255, b))))
    rows.append(bytes(row))
raw = b"".join(rows)
def chunk(t, d): return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d) & 0xffffffff)
png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", W, H, 8, 2, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")
os.makedirs("assets/textures", exist_ok=True)
open("assets/textures/snow.png", "wb").write(png)
print("wrote assets/textures/snow.png", len(png), "bytes")
