#!/usr/bin/env bash
# Downloads the static Linux FFmpeg build that the AppImage ships with and verifies its checksums.
# Puts ffmpeg and its license/build information into PurplePlunder/Libraries/linux.
#
# Usage (from the repository root):  scripts/get-ffmpeg-linux.sh
set -euo pipefail

# John Van Sickle's static FFmpeg 7.0.2 build (GPLv3).
#
# Primary source: the same files, byte for byte, as GitHub release assets of eugeneware/ffmpeg-static
# (tag b6.1.1 is that project's version, the binary is FFmpeg 7.0.2). GitHub's runners always reach it,
# while johnvansickle.com sometimes refuses them or serves something else.
GITHUB_BASE="https://github.com/eugeneware/ffmpeg-static/releases/download/b6.1.1"
SHA256_FFMPEG="e7e7fb30477f717e6f55f9180a70386c62677ef8a4d4d1a5d948f4098aa3eb99"
SHA256_LICENSE="8ceb4b9ee5adedde47b31e975c1d90c73ad27b6b165a1dcd80c7c545eb65b903"
SHA256_README="72f4b1b06d419d22ace6e7cc75f06826f90737345aa0b1736158929f4aacc537"

# Fallback: the original archive from johnvansickle.com
VERSION="7.0.2"
SHA256_ARCHIVE="abda8d77ce8309141f83ab8edf0596834087c52467f6badf376a6a2a4c87cf67"
ARCHIVE_URLS=(
  "https://johnvansickle.com/ffmpeg/releases/ffmpeg-release-amd64-static.tar.xz"
  "https://johnvansickle.com/ffmpeg/old-releases/ffmpeg-${VERSION}-amd64-static.tar.xz"
)

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/PurplePlunder/Libraries/linux"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

fetch() {
  curl -fsSL --connect-timeout 20 --retry 3 --retry-delay 5 --retry-all-errors -o "$2" "$1"
}

verify() {
  echo "$1  $2" | sha256sum -c --quiet
}

install_files() {
  mkdir -p "$OUT"
  install -m 755 "$1" "$OUT/ffmpeg"
  install -m 644 "$2" "$OUT/ffmpeg-LICENSE.txt"
  install -m 644 "$3" "$OUT/ffmpeg-README.txt"
  echo "FFmpeg $VERSION is ready in $OUT"
}

echo "Downloading FFmpeg $VERSION from $GITHUB_BASE"
if fetch "$GITHUB_BASE/ffmpeg-linux-x64.gz" "$TMP/ffmpeg.gz" &&
   fetch "$GITHUB_BASE/linux-x64.LICENSE" "$TMP/LICENSE" &&
   fetch "$GITHUB_BASE/linux-x64.README" "$TMP/README" &&
   gunzip "$TMP/ffmpeg.gz" &&
   verify "$SHA256_FFMPEG" "$TMP/ffmpeg" &&
   verify "$SHA256_LICENSE" "$TMP/LICENSE" &&
   verify "$SHA256_README" "$TMP/README"; then
  install_files "$TMP/ffmpeg" "$TMP/LICENSE" "$TMP/README"
  exit 0
fi
echo "Not available or checksum mismatch, trying johnvansickle.com"

for url in "${ARCHIVE_URLS[@]}"; do
  echo "Downloading FFmpeg $VERSION from $url"
  if fetch "$url" "$TMP/ffmpeg.tar.xz" && verify "$SHA256_ARCHIVE" "$TMP/ffmpeg.tar.xz"; then
    tar -xJf "$TMP/ffmpeg.tar.xz" -C "$TMP"
    DIR="$TMP/ffmpeg-$VERSION-amd64-static"
    verify "$SHA256_FFMPEG" "$DIR/ffmpeg"
    install_files "$DIR/ffmpeg" "$DIR/GPLv3.txt" "$DIR/readme.txt"
    exit 0
  fi
  echo "Not available or checksum mismatch, trying the next location"
done

echo "Could not download FFmpeg $VERSION with the expected checksums" >&2
exit 1
