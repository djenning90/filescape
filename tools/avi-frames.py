#!/usr/bin/env python3
"""avi-frames.py CLIP.avi OUT_DIR SECONDS [SECONDS...]: writes single frames of a Godot --write-movie clip as JPEG files.

Why: no video tool is installed here, and a recording has to be looked at as pictures. Godot's AVI holds one JPEG per
frame (MJPEG) in "00dc" chunks, so a frame is cut out as it is, without decoding. Prints the frame count and the rate.
What a change must preserve: it only reads the clip; the clip's frame rate comes from its own header.
"""
import os
import struct
import sys


def frames(path):
    """Yields (offset, size) of each video frame, and first the header's microseconds per frame."""
    with open(path, "rb") as f:
        end = os.path.getsize(path)
        if f.read(4) != b"RIFF" or f.seek(8) != 8 or f.read(4) != b"AVI ":
            sys.exit(f"{path}: not an AVI file")
        while f.tell() + 8 <= end:
            tag, size = struct.unpack("<4sI", f.read(8))
            if tag == b"LIST":
                f.seek(4, 1)  # the list's kind; its chunks follow and are read by this same loop
                continue
            at = f.tell()
            if tag == b"avih":
                yield struct.unpack("<I", f.read(4))[0]
            elif tag in (b"00dc", b"00db"):
                yield at, size
            f.seek(at + size + (size & 1))


def main():
    if len(sys.argv) < 4:
        sys.exit(__doc__)
    path, out, wanted = sys.argv[1], sys.argv[2], [float(s) for s in sys.argv[3:]]
    it = frames(path)
    per_frame = next(it) / 1e6
    found = list(it)
    print(f"{os.path.basename(path)}: {len(found)} frames at {1 / per_frame:.1f} a second, {len(found) * per_frame:.1f} s")
    os.makedirs(out, exist_ok=True)
    stem = os.path.splitext(os.path.basename(path))[0]
    with open(path, "rb") as f:
        for s in wanted:
            at, size = found[min(len(found) - 1, max(0, round(s / per_frame)))]
            f.seek(at)
            name = os.path.join(out, f"{stem}-{s:05.1f}s.jpg")
            with open(name, "wb") as o:
                o.write(f.read(size))
            print("  " + name)


main()
