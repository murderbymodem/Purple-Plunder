#!/usr/bin/env python3
"""
FFmpeg builds for Purple Plunder, pinned in packaging/ffmpeg.json.

  ffmpeg.py fetch {windows,linux}   Download the pinned build (our mirror first, then upstream), verify its
                                    sha256 and put ffmpeg + license files into PurplePlunder/Libraries.
  ffmpeg.py fetch-file appimagetool DEST
                                    Download another pinned file (our mirror first, then upstream) to DEST.
  ffmpeg.py mirror                  CI: make sure the mirror release has every pinned file (uploads missing
                                    ones from upstream). Needs the GitHub CLI (gh) with GH_TOKEN.
  ffmpeg.py check-updates           CI: look for newer FFmpeg versions at the upstream providers. When found,
                                    verify, add them to the mirror and update packaging/ffmpeg.json.

Only the standard library is used, so it runs on any machine with Python 3.8+.
"""
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
import time
import urllib.error
import urllib.request
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CONFIG = os.path.join(ROOT, "packaging", "ffmpeg.json")
LIBRARIES = os.path.join(ROOT, "PurplePlunder", "Libraries")


def load_config():
    with open(CONFIG, encoding="utf-8") as f:
        return json.load(f)


def save_config(config):
    with open(CONFIG, "w", encoding="utf-8") as f:
        f.write(json.dumps(config, indent=2) + "\n")


def mirror_url(config, entry):
    return f"https://github.com/{config['repository']}/releases/download/{config['mirrorTag']}/{entry['file']}"


def sha256_of(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def download(url, path, attempts=3):
    for attempt in range(1, attempts + 1):
        try:
            req = urllib.request.Request(url, headers={"User-Agent": "PurplePlunder-build"})
            with urllib.request.urlopen(req, timeout=60) as resp, open(path, "wb") as out:
                shutil.copyfileobj(resp, out, 1 << 20)
            return True
        except urllib.error.HTTPError as ex:
            print(f"  {ex}")
            if ex.code == 404:
                return False  # not there, retrying won't help
        except Exception as ex:  # network errors
            print(f"  attempt {attempt}: {ex}")
            if attempt < attempts:
                time.sleep(5)
    return False


def download_verified(urls, sha256, path):
    """Downloads from the first url that delivers a file with the expected sha256"""
    for url in urls:
        print(f"Downloading {url}")
        if download(url, path):
            actual = sha256_of(path)
            if actual == sha256:
                print("  checksum OK")
                return True
            print(f"  checksum mismatch: expected {sha256}, got {actual}")
    return False


def read_member(archive, name):
    """Reads one file from a .zip or .tar.xz without extracting anything else (no path traversal)"""
    if archive.endswith(".zip"):
        with zipfile.ZipFile(archive) as z:
            return z.read(name)
    with tarfile.open(archive, "r:xz") as t:
        member = t.getmember(name)
        if not member.isfile():
            raise ValueError(f"{name} is not a regular file")
        return t.extractfile(member).read()


def fetch(platform):
    config = load_config()
    entry = config[platform]
    out = LIBRARIES if platform == "windows" else os.path.join(LIBRARIES, "linux")
    exe = "ffmpeg.exe" if platform == "windows" else "ffmpeg"
    stamp = os.path.join(out, "ffmpeg-README.txt")

    # Already in place from an earlier run (the README records the archive checksum)
    if os.path.exists(os.path.join(out, exe)) and os.path.exists(stamp):
        with open(stamp, encoding="utf-8") as f:
            if f"sha256 {entry['sha256']}" in f.read():
                print(f"FFmpeg {entry['version']} is already in {out}")
                return

    with tempfile.TemporaryDirectory() as tmp:
        archive = os.path.join(tmp, entry["file"])
        if not download_verified([mirror_url(config, entry), entry["url"]], entry["sha256"], archive):
            sys.exit(f"Could not download FFmpeg for {platform} with the pinned checksum")

        os.makedirs(out, exist_ok=True)

        with open(os.path.join(out, exe), "wb") as f:
            f.write(read_member(archive, entry["ffmpeg"]))
        os.chmod(os.path.join(out, exe), 0o755)

        with open(os.path.join(out, "ffmpeg-LICENSE.txt"), "wb") as f:
            f.write(read_member(archive, entry["license"]))

        readme = read_member(archive, entry["readme"]).decode("utf-8", "replace") if entry.get("readme") else ""
        info = (f"FFmpeg {entry['version']} for Purple Plunder\n"
                f"Provider: {entry['provider']}\n"
                f"Archive: {entry['file']} (sha256 {entry['sha256']})\n"
                f"Original download: {entry['url']}\n")
        if entry.get("source"):
            info += entry["source"] + "\n"
        with open(os.path.join(out, "ffmpeg-README.txt"), "w", encoding="utf-8") as f:
            f.write(info + ("\n" + readme if readme else ""))

    print(f"FFmpeg {entry['version']} is ready in {out}")


def fetch_file(name, dest):
    config = load_config()
    entry = config[name]
    if not download_verified([mirror_url(config, entry), entry["url"]], entry["sha256"], dest):
        sys.exit(f"Could not download {entry['file']} with the pinned checksum")


MIRRORED = ("windows", "linux", "appimagetool")


# ---------------------------------------------------------------- GitHub (CI only)

def gh(*args, check=True):
    return subprocess.run(["gh", *args], check=check, capture_output=True, text=True)


def gh_json(path):
    return json.loads(gh("api", path).stdout)


def mirror_assets(config):
    """Names of the files in the mirror release, creating the (pre-)release if it does not exist"""
    repo, tag = config["repository"], config["mirrorTag"]
    view = gh("release", "view", tag, "--repo", repo, "--json", "assets", check=False)
    if view.returncode != 0:
        print(f"Creating mirror release {tag}")
        gh("release", "create", tag, "--repo", repo, "--prerelease", "--latest=false",
           "--title", "FFmpeg builds (mirror)",
           "--notes", "Copies of the FFmpeg builds that Purple Plunder ships, used by the release builds so they "
                      "do not depend on third-party download servers. Not a Purple Plunder release. "
                      "Pinned in packaging/ffmpeg.json.")
        return set()
    return {a["name"] for a in json.loads(view.stdout)["assets"]}


def upload_to_mirror(config, entry, assets):
    if entry["file"] in assets:
        print(f"Mirror already has {entry['file']}")
        return
    with tempfile.TemporaryDirectory() as tmp:
        path = os.path.join(tmp, entry["file"])
        if not download_verified([entry["url"]], entry["sha256"], path):
            sys.exit(f"{entry['file']} is not in the mirror and could not be downloaded from upstream")
        print(f"Uploading {entry['file']} to the mirror")
        gh("release", "upload", config["mirrorTag"], path, "--repo", config["repository"])
        assets.add(entry["file"])


def mirror():
    config = load_config()
    assets = mirror_assets(config)
    for name in MIRRORED:
        upload_to_mirror(config, config[name], assets)


def version_key(v):
    return tuple(int(x) for x in v.split("."))


def latest_gyan():
    """Highest released version in gyan.dev's GitHub archive (tags like 9.1 or 9.1.1; git builds are skipped)"""
    tags = [r["tag_name"] for r in gh_json("repos/GyanD/codexffmpeg/releases?per_page=30")
            if not r.get("prerelease") and re.fullmatch(r"\d+(\.\d+)+", r["tag_name"])]
    if not tags:
        return None
    version = max(tags, key=version_key)
    file = f"ffmpeg-{version}-essentials_build.zip"
    root = f"ffmpeg-{version}-essentials_build"
    return {
        "provider": "gyan.dev essentials build (listed on ffmpeg.org)",
        "ffmpegVersion": version,
        "version": version,
        "file": file,
        "url": f"https://github.com/GyanD/codexffmpeg/releases/download/{version}/{file}",
        "ffmpeg": f"{root}/bin/ffmpeg.exe",
        "license": f"{root}/LICENSE",
        "readme": f"{root}/README.txt",
    }


BTBN_LINUX = re.compile(r"ffmpeg-n(?P<ver>\d+(?:\.\d+)+)(?:-(?P<n>\d+)-g(?P<hash>[0-9a-f]+))?-linux64-gpl-\d+\.\d+\.tar\.xz")


def latest_btbn():
    """Newest FFmpeg release-branch build in BtbN's newest dated autobuild (master builds are skipped)"""
    for release in gh_json("repos/BtbN/FFmpeg-Builds/releases?per_page=10"):
        tag = release["tag_name"]
        if not tag.startswith("autobuild-"):
            continue
        builds = [(BTBN_LINUX.fullmatch(a["name"]), a["name"]) for a in release["assets"]]
        builds = [(m, name) for m, name in builds if m]
        if not builds:
            continue
        m, file = max(builds, key=lambda b: version_key(b[0]["ver"]))
        root = file[:-len(".tar.xz")]
        date = tag[len("autobuild-"):len("autobuild-") + 10]
        describe = f"n{m['ver']}" + (f"-{m['n']}-g{m['hash']}" if m["hash"] else "")
        commit = m["hash"] or f"n{m['ver']}"
        return {
            "provider": "BtbN FFmpeg-Builds, linux64 GPL static build (listed on ffmpeg.org)",
            "ffmpegVersion": m["ver"],
            "version": f"{m['ver']} ({describe}, built {date})",
            "file": file,
            "url": f"https://github.com/BtbN/FFmpeg-Builds/releases/download/{tag}/{file}",
            "ffmpeg": f"{root}/bin/ffmpeg",
            "license": f"{root}/LICENSE.txt",
            "readme": None,
            "source": f"FFmpeg source: https://github.com/FFmpeg/FFmpeg/commit/{commit}. "
                      f"Build scripts: https://github.com/BtbN/FFmpeg-Builds/tree/{tag}. Needs glibc 2.28 or newer.",
        }
    return None


def check_updates():
    config = load_config()
    found = {"windows": latest_gyan(), "linux": latest_btbn()}
    changes = []

    for platform, candidate in found.items():
        current = config[platform]
        if not candidate:
            print(f"{platform}: no build found upstream, keeping {current['version']}")
            continue
        if version_key(candidate["ffmpegVersion"]) <= version_key(current["ffmpegVersion"]):
            print(f"{platform}: {current['version']} is current (upstream: {candidate['ffmpegVersion']})")
            continue

        print(f"{platform}: newer FFmpeg {candidate['ffmpegVersion']} found ({candidate['file']})")
        with tempfile.TemporaryDirectory() as tmp:
            path = os.path.join(tmp, candidate["file"])
            if not download(candidate["url"], path):
                print(f"  download failed, skipping {platform}")
                continue
            candidate["sha256"] = sha256_of(path)
            # The archive must contain what fetch() reads
            for key in ("ffmpeg", "license", "readme"):
                if candidate.get(key):
                    read_member(path, candidate[key])
        config[platform] = candidate
        changes.append(f"{platform}: FFmpeg {current['ffmpegVersion']} -> {candidate['ffmpegVersion']}")

    if changes:
        assets = mirror_assets(config)
        for name in MIRRORED:
            upload_to_mirror(config, config[name], assets)
        save_config(config)

    summary = "\n".join(changes) if changes else "No newer FFmpeg builds"
    print(summary)
    if os.environ.get("GITHUB_OUTPUT"):
        with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as f:
            f.write(f"changed={'true' if changes else 'false'}\n")
            f.write("summary<<EOF\n" + summary + "\nEOF\n")


def main():
    if len(sys.argv) == 3 and sys.argv[1] == "fetch" and sys.argv[2] in ("windows", "linux"):
        fetch(sys.argv[2])
    elif len(sys.argv) == 4 and sys.argv[1] == "fetch-file" and sys.argv[2] == "appimagetool":
        fetch_file(sys.argv[2], sys.argv[3])
    elif len(sys.argv) == 2 and sys.argv[1] == "mirror":
        mirror()
    elif len(sys.argv) == 2 and sys.argv[1] == "check-updates":
        check_updates()
    else:
        sys.exit(__doc__)


if __name__ == "__main__":
    main()
