#!/usr/bin/env python3
"""Assemble PNG frames (from `ClaudeAgents.exe --demo`) into an animated GIF.
Usage: make_gif.py FRAMES_DIR OUT.gif [WIDTH] [FRAME_MS]      (needs Pillow)"""
import glob, sys
from PIL import Image

frames_dir, out = sys.argv[1], sys.argv[2]
width = int(sys.argv[3]) if len(sys.argv) > 3 else 0
frame_ms = int(sys.argv[4]) if len(sys.argv) > 4 else 100

frames = [Image.open(p).convert("RGB") for p in sorted(glob.glob(frames_dir + "/frame_*.png"))]
if width and width < frames[0].width:
    size = (width, round(frames[0].height * width / frames[0].width))
    frames = [f.resize(size, Image.LANCZOS) for f in frames]

# One palette for the whole animation, so colours do not flicker. The dark deck fills most of
# every frame, so the palette is built mainly from the row of live keys (KEY_BAND of the height)
# plus one whole frame. Octree quantisation keeps short-lived colours (amber, green) that
# median cut averages away.
KEY_BAND = (0.05, 0.29)
top, bottom = (round(frames[0].height * k) for k in KEY_BAND)
bands = [f.crop((0, top, f.width, bottom)) for f in frames[::2]]
sheet = Image.new("RGB", (frames[0].width, frames[0].height + len(bands) * (bottom - top)))
sheet.paste(frames[0], (0, 0))
for i, band in enumerate(bands):
    sheet.paste(band, (0, frames[0].height + i * (bottom - top)))
palette = sheet.quantize(colors=255, method=Image.Quantize.FASTOCTREE)

indexed = [f.quantize(palette=palette, dither=Image.Dither.NONE) for f in frames]
indexed[0].save(out, save_all=True, append_images=indexed[1:], duration=frame_ms, loop=0, optimize=False, disposal=1)
print(out, len(indexed), "frames", indexed[0].size)
