#!/usr/bin/env python3
"""Build Long Orbit's sideloading source feed (AltStore source format, version 2).

Installers such as SideStore, AltStore, LiveContainer, Feather and ESign read this file to list
Long Orbit and install or update it from the GitHub release downloads. The feed is generated from
the releases actually published on GitHub, so every version listed has a real download, size and
SHA-256 (taken from that release's SHA256SUMS.txt).

    python source_feed.py            print the feed
    python source_feed.py --write    write it to LongOrbit/source/long-orbit.json

release.py calls write_feed() after each release and commits the result.
"""
from __future__ import annotations

import argparse
import json
import subprocess
import sys
from pathlib import Path

REPO = "wacns/long-orbit"
APP_ROOT = Path(__file__).resolve().parent.parent
REPO_ROOT = APP_ROOT.parent
FEED_PATH = APP_ROOT / "source" / "long-orbit.json"
RAW = f"https://raw.githubusercontent.com/{REPO}/main"
FEED_URL = f"{RAW}/LongOrbit/source/long-orbit.json"

BUNDLE_ID = "com.wacns.longorbit"
# Releases before this one used other app ids (the game's working title), so they are not listed:
# an installer would treat them as a different app.
FIRST_LISTED = (0, 23, 0)
VERSIONS_LISTED = 10
TINT = "#5B4FD6"

SUBTITLE = "Scout, settle and haul across an endless galaxy"
DESCRIPTION = (
    "Send a scout into the dark, watch an unknown world fade in, and grow a colony empire that keeps "
    "working while your phone is in your pocket.\n\n"
    "No ads. No purchases. Nothing lost while away: every timer finishes while the game is closed, and "
    "your mines, refineries and haulers keep working for up to 12 hours.\n\n"
    "Launch your first hauler and watch it dock with a pop, push buildings to breakpoints that double "
    "their output, and open star after star across sectors without end. Megaprojects, anomalies, "
    "terraforming and weekly events for the long game. Copy your game as a save code to keep it or move "
    "it to another phone: no account, and nothing is sent anywhere.\n\n"
    "Released in small steps; every version is listed on GitHub with its changes and checksums."
)


def gh(*args: str) -> str:
    result = subprocess.run(["gh", *args], capture_output=True, text=True, encoding="utf-8")
    if result.returncode != 0:
        raise RuntimeError("gh " + " ".join(args) + " failed: " + result.stderr.strip())
    return result.stdout


def parse_version(tag: str):
    try:
        return tuple(int(p) for p in tag.lstrip("v").split("."))
    except ValueError:
        return None


def release_entries() -> list[dict]:
    """Published releases with an iOS download, newest first."""
    listed = json.loads(gh("release", "list", "--repo", REPO, "--limit", "100", "--json", "tagName,isDraft"))
    tags = [r["tagName"] for r in listed if not r["isDraft"]]
    entries = []
    for tag in tags:
        version = parse_version(tag)
        if version is None or version < FIRST_LISTED:
            continue
        info = json.loads(gh("release", "view", tag, "--repo", REPO, "--json", "tagName,publishedAt,assets,body"))
        ipa = next((a for a in info["assets"] if a["name"].endswith("-ios-unsigned.ipa")), None)
        sums = next((a for a in info["assets"] if a["name"] == "SHA256SUMS.txt"), None)
        if ipa is None or sums is None:
            continue
        sha256 = None
        text = gh("release", "download", tag, "--repo", REPO, "--pattern", "SHA256SUMS.txt", "--output", "-")
        for line in text.splitlines():
            parts = line.split()
            if len(parts) == 2 and parts[1].lstrip("*") == ipa["name"]:
                sha256 = parts[0].lower()
        if not sha256:
            continue
        entries.append({
            "tag": tag,
            "version": ".".join(str(p) for p in version),
            "build": str(version[0] * 10000 + version[1] * 100 + version[2]),
            "date": info["publishedAt"],
            "notes": summary(info.get("body") or ""),
            "url": f"https://github.com/{REPO}/releases/download/{tag}/{ipa['name']}",
            "size": int(ipa["size"]),
            "sha256": sha256,
        })
    entries.sort(key=lambda e: parse_version(e["tag"]), reverse=True)
    return entries[:VERSIONS_LISTED]


def summary(body: str) -> str:
    """The release's own changes: the release notes up to the download table."""
    keep = []
    for line in body.splitlines():
        if line.startswith("## Downloads") or line.startswith("| File"):
            break
        keep.append(line)
    text = "\n".join(keep).strip()
    return text[:4000] if text else "See the release notes on GitHub."


def build_feed(entries: list[dict]) -> dict:
    if not entries:
        raise RuntimeError("no published release has an iOS download to list")
    latest = entries[0]
    icon = f"{RAW}/LongOrbit/Client.Unity/Assets/LongOrbit/Icons/AppIcon_1024.png"
    screenshots = [f"{RAW}/docs/media/{name}.png" for name in ("colony", "gas-giant", "galaxy", "megaprojects")]
    app = {
        "name": "Long Orbit",
        "bundleIdentifier": BUNDLE_ID,
        "developerName": "wacns",
        "subtitle": SUBTITLE,
        "localizedDescription": DESCRIPTION,
        "iconURL": icon,
        "tintColor": TINT,
        "category": "games",
        "screenshots": screenshots,
        "versions": [
            {
                "version": e["version"],
                "buildVersion": e["build"],
                "date": e["date"],
                "localizedDescription": e["notes"],
                "downloadURL": e["url"],
                "size": e["size"],
                "sha256": e["sha256"],
                "minOSVersion": "16.0",
            }
            for e in entries
        ],
        "appPermissions": {"entitlements": [], "privacy": {}},
        # Older installers (and some forks) read only these top-level fields.
        "version": latest["version"],
        "versionDate": latest["date"],
        "versionDescription": latest["notes"],
        "downloadURL": latest["url"],
        "size": latest["size"],
        "sha256": latest["sha256"],
        "minOSVersion": "16.0",
    }
    return {
        "name": "Long Orbit",
        "identifier": BUNDLE_ID + ".source",
        "subtitle": SUBTITLE,
        "description": DESCRIPTION,
        "iconURL": icon,
        "headerURL": screenshots[3],
        "website": f"https://github.com/{REPO}",
        "sourceURL": FEED_URL,
        "tintColor": TINT,
        "featuredApps": [BUNDLE_ID],
        "apps": [app],
        "news": [],
    }


def render(feed: dict) -> str:
    return json.dumps(feed, indent=2, ensure_ascii=False) + "\n"


def write_feed() -> Path:
    FEED_PATH.parent.mkdir(parents=True, exist_ok=True)
    FEED_PATH.write_text(render(build_feed(release_entries())), encoding="utf-8", newline="\n")
    return FEED_PATH


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--write", action="store_true", help="write the feed file instead of printing it")
    args = parser.parse_args()
    if args.write:
        print(write_feed())
    else:
        sys.stdout.write(render(build_feed(release_entries())))
    return 0


if __name__ == "__main__":
    sys.exit(main())
