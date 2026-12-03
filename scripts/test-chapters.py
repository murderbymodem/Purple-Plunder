#!/usr/bin/env python3
"""Checks that the bundled FFmpeg writes long chapters correctly.

Twitch streams often have one category for many hours. MP4 stores the length of each chapter as a 32-bit
number of ticks, and since FFmpeg 9.0 the tick is derived from the streams: 1/90000 s for MPEG-TS downloads
(chapters over ~13 hours break) and 1/720000 s for the fMP4 1440p source and live recordings (chapters over
~1.6 hours break). Purple Plunder passes "-movie_timescale 1000" for MP4 to avoid that (see
ProcessingService.ConvertVideo). This test builds both kinds of source, adds a chapter longer than the limit
with the same arguments as the app, reads the chapters back and fails if they are wrong. It runs in CI for
every build, so an FFmpeg update that breaks chapters is caught before it is released.

Usage: test-chapters.py <path to ffmpeg>
"""

import os
import re
import struct
import subprocess
import sys
import tempfile

# name, source file, length in seconds, extra arguments for the source, chapters
CASES = [
    # Normal download: H.264 + AAC in MPEG-TS, both streams on a 90 kHz clock
    ("ts", "source.ts", 54000, ["-ar", "8000"],
     [(0, 1_800_000, "Just Chatting"), (1_800_000, 54_000_000, "Subathon = 14.5 hours; #1")]),
    # 1440p source / live recording: fMP4 with a 90 kHz video and a 48 kHz audio track
    ("fmp4", "source.mp4", 9000, ["-ar", "48000", "-video_track_timescale", "90000",
                                  "-movflags", "frag_keyframe+empty_moov+default_base_moof"],
     [(0, 1_800_000, "Just Chatting"), (1_800_000, 9_000_000, "Long Game = 2 hours; #1")]),
]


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


def mp4_chapter_track(path):
    """Reads the chapter lengths straight from the MP4 chapter text track (timescale and the 32-bit sample
    durations of its "stts" box). FFmpeg itself reads chapter starts from the Nero "chpl" box, which hides a
    broken text track, but other players (e.g. on Windows) use the text track."""
    data = open(path, "rb").read()
    containers = {b"moov", b"trak", b"mdia", b"minf", b"stbl"}

    def boxes(offset, end):
        while offset + 8 <= end:
            size, kind = struct.unpack(">I4s", data[offset:offset + 8])
            header = 8
            if size == 1:
                size = struct.unpack(">Q", data[offset + 8:offset + 16])[0]
                header = 16
            elif size == 0:
                size = end - offset
            yield kind, offset + header, offset + size
            offset += size

    def find(offset, end, path_kinds):
        for kind, start, stop in boxes(offset, end):
            if kind == path_kinds[0]:
                if len(path_kinds) == 1:
                    return start, stop
                if kind in containers:
                    found = find(start, stop, path_kinds[1:])
                    if found:
                        return found
        return None

    moov = find(0, len(data), [b"moov"])
    for kind, start, stop in boxes(*moov):
        if kind != b"trak":
            continue
        hdlr = find(start, stop, [b"mdia", b"hdlr"])
        if data[hdlr[0] + 8:hdlr[0] + 12] != b"text":
            continue
        mdhd = find(start, stop, [b"mdia", b"mdhd"])[0]
        version = data[mdhd]
        timescale = struct.unpack(">I", data[mdhd + (20 if version == 1 else 12):][:4])[0]
        stts = find(start, stop, [b"mdia", b"minf", b"stbl", b"stts"])[0]
        count = struct.unpack(">I", data[stts + 4:stts + 8])[0]
        durations = []
        for i in range(count):
            samples, delta = struct.unpack(">II", data[stts + 8 + 8 * i:stts + 16 + 8 * i])
            durations += [round(delta * 1000 / timescale)] * samples
        return timescale, durations
    return None, []


def main():
    if len(sys.argv) != 2 or not os.path.isfile(sys.argv[1]):
        sys.exit(__doc__)
    ffmpeg = os.path.abspath(sys.argv[1])
    print(run(ffmpeg, ["-version"]).splitlines()[0])

    failed = []
    for case, source_name, length, source_args, expected in CASES:
        with tempfile.TemporaryDirectory() as tmp:
            source = os.path.join(tmp, source_name)
            run(ffmpeg, ["-f", "lavfi", "-i", f"color=c=black:s=16x16:r=1:d={length}",
                         "-f", "lavfi", "-i", "anullsrc=cl=mono", "-t", str(length),
                         "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "aac", "-b:a", "16k",
                         *source_args, source])

            metadata = os.path.join(tmp, "metadata.txt")
            with open(metadata, "w", encoding="utf-8", newline="\n") as f:
                f.write(";FFMETADATA1\ntitle=Chapter test\n")
                for start, end, title in expected:
                    f.write(f"[CHAPTER]\nTIMEBASE=1/1000\nSTART={start}\nEND={end}\ntitle={escape(title)}\n")

            for ext, extra in (("mp4", ["-movie_timescale", "1000"]), ("mkv", []), ("mp4 without fix", [])):
                output = os.path.join(tmp, "out." + ext.split()[0])
                # Same arguments as ProcessingService.ConvertVideo
                run(ffmpeg, ["-i", source, "-i", metadata, "-analyzeduration", "2147483647",
                             "-probesize", "2147483647", "-c:v", "copy", "-c:a", "copy",
                             "-map_metadata", "1", "-map_chapters", "1", *extra, output])
                chapters = read_chapters(ffmpeg, output)
                ok = chapters == expected
                if output.endswith(".mp4"):
                    timescale, durations = mp4_chapter_track(output)
                    expected_durations = [end - start for start, end, _ in expected]
                    print(f"  chapter track 1/{timescale} s, lengths {durations} (expected {expected_durations})")
                    ok = ok and durations == expected_durations
                if ext == "mp4 without fix":
                    print(f"{case} -> {ext}: {'correct' if ok else 'CORRUPTED (the fix is needed)'} {chapters}")
                else:
                    print(f"{case} -> {ext}: {'OK' if ok else 'WRONG'} {chapters}")
                    if not ok:
                        failed.append(f"{case} -> {ext}")

    if failed:
        sys.exit(f"Chapters were not written correctly: {', '.join(failed)}")


if __name__ == "__main__":
    main()
