#!/usr/bin/env bash
# Downloads the pinned Linux FFmpeg build (packaging/ffmpeg.json) into PurplePlunder/Libraries/linux.
# Usage (from anywhere):  scripts/get-ffmpeg-linux.sh
set -euo pipefail
exec python3 "$(dirname "$0")/ffmpeg.py" fetch linux
