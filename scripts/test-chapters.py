#!/usr/bin/env python3
"""Checks that the bundled FFmpeg writes long chapters correctly.

Twitch streams often have one category for many hours. MP4 stores the length of each chapter as a 32-bit
number of ticks, and FFmpeg 9.0+ picks a very fine tick for Twitch videos (1/720000 s), which corrupts
chapters longer than about 1.6 hours. Purple Plunder passes "-movie_timescale 1000" for MP4 to avoid that
(see ProcessingService.ConvertVideo). This test builds a 2.5-hour video like a Twitch download (H.264 with a
90 kHz clock, 48 kHz AAC, MPEG-TS), adds a 2-hour chapter with the same arguments as the app, reads the
chapters back and fails if they are wrong. It runs in CI for every build, so an FFmpeg update that breaks
chapters is caught before it is released.

Usage: test-chapters.py <path to ffmpeg>
"""

import os
import re
import subprocess
import sys
import tempfile

LENGTH = 9000  # seconds
CHAPTERS = [(0, 1_800_000, "Just Chatting"), (1_800_000, 9_000_000, "Long Game = 2 hours; #1")]


def run(ffmpeg, args):
    result = subprocess.run([ffmpeg, "-hide_banner", "-v", "error", "-y", *args], capture_output=True, text=True)
    if result.returncode != 0:
        raise RuntimeError(f"ffmpeg {' '.join(args)} failed:\n{result.stderr}")
    return result.stdout


def escape(value):
    return re.sub(r"([=;#\\\n])", r"\\\1", value)


def read_chapters(ffmpeg, path):
    out = run(ffmpeg, ["-i", path, "-f", "ffmetadata", "-"])
    chapters = []
    for block in out.split("[CHAPTER]")[1:]:
        values = {}
        for line in block.strip().splitlines():
            if "=" in line:
                key, value = line.split("=", 1)
                values[key] = value
        num, den = (int(x) for x in values["TIMEBASE"].split("/"))
        start = round(int(values["START"]) * num * 1000 / den)
        end = round(int(values["END"]) * num * 1000 / den)
        title = re.sub(r"\\(.)", r"\1", values.get("title", ""))
        chapters.append((start, end, title))
    return chapters


def main():
    if len(sys.argv) != 2 or not os.path.isfile(sys.argv[1]):
        sys.exit(__doc__)
    ffmpeg = os.path.abspath(sys.argv[1])
    print(run(ffmpeg, ["-version"]).splitlines()[0])

    with tempfile.TemporaryDirectory() as tmp:
        source = os.path.join(tmp, "source.ts")
        run(ffmpeg, ["-f", "lavfi", "-i", f"color=c=black:s=16x16:r=1:d={LENGTH}",
                     "-f", "lavfi", "-i", "anullsrc=r=48000:cl=mono", "-t", str(LENGTH),
                     "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "aac", "-b:a", "16k", source])

        metadata = os.path.join(tmp, "metadata.txt")
        with open(metadata, "w", encoding="utf-8", newline="\n") as f:
            f.write(";FFMETADATA1\ntitle=Chapter test\n")
            for start, end, title in CHAPTERS:
                f.write(f"[CHAPTER]\nTIMEBASE=1/1000\nSTART={start}\nEND={end}\ntitle={escape(title)}\n")

        failed = False
        for ext, extra in (("mp4", ["-movie_timescale", "1000"]), ("mkv", []), ("mp4 without fix", [])):
            output = os.path.join(tmp, "out." + ext.split()[0])
            # Same arguments as ProcessingService.ConvertVideo
            run(ffmpeg, ["-i", source, "-i", metadata, "-analyzeduration", "2147483647",
                         "-probesize", "2147483647", "-c:v", "copy", "-c:a", "copy",
                         "-map_metadata", "1", "-map_chapters", "1", *extra, output])
            chapters = read_chapters(ffmpeg, output)
            ok = chapters == CHAPTERS
            if ext == "mp4 without fix":
                print(f"{ext}: {'correct' if ok else 'corrupted (expected with FFmpeg 9.0+)'} {chapters}")
            else:
                print(f"{ext}: {'OK' if ok else 'WRONG'} {chapters}")
                failed |= not ok

    if failed:
        sys.exit(f"Chapters were not written correctly, expected {CHAPTERS}")


if __name__ == "__main__":
    main()
