#!/usr/bin/env python3
"""Release notes for a Long Orbit release, built from CHANGELOG.md.

release.py (local builds) and .github/workflows/release.yml (GitHub builds) both use this file, so
the two paths publish the same notes.

    python release_notes.py --version 0.28.0 --check
        fails unless CHANGELOG.md has a "## v0.28.0" entry
    python release_notes.py --version 0.28.0 --sha <commit> FILE...
        prints the notes for a release with these files (the .zip, .apk and .ipa)
"""
from __future__ import annotations

import argparse
import os
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import source_feed  # noqa: E402  (next to this script)

REPO_ROOT = Path(__file__).resolve().parent.parent.parent
REPO = source_feed.REPO
APP = "LongOrbit"
# Rows of the download table, in this order whatever order the files are given in.
PLATFORM_ORDER = (".zip", ".apk", ".ipa")


class NotesError(Exception):
    pass


def changelog_section(version: str, changelog: Path | None = None) -> str:
    """The text under "## v<version>" in CHANGELOG.md, up to the next version heading."""
    text = (changelog or REPO_ROOT / "CHANGELOG.md").read_text(encoding="utf-8")
    match = re.search(rf"^## v{re.escape(version)}\b.*?\n(.*?)(?=^## v|\Z)", text, re.S | re.M)
    if not match or not match.group(1).strip():
        raise NotesError(f"CHANGELOG.md has no entry for v{version}")
    return match.group(1).strip()


def release_notes(version: str, sha: str, names: list[str], skipped_ios: bool = False, *,
                  packaged_run: bool = True, linux_builds: bool = False) -> str:
    """The notes for one release.

    names         the release files (only the file names are used).
    packaged_run  the exact packaged Windows build was run by a scripted check before publishing.
    linux_builds  Windows and Android were built by Unity on Linux (GitHub runners), which compiles
                  those two targets without Burst.
    """
    rows = []
    for name in sorted(names, key=lambda n: PLATFORM_ORDER.index(Path(n).suffix) if Path(n).suffix in PLATFORM_ORDER else 99):
        suffix = Path(name).suffix
        if suffix == ".zip":
            rows.append(f"| `{name}` | Windows 64-bit | Unzip and run `{APP}\\{APP}.exe`. |")
        elif suffix == ".apk":
            rows.append(f"| `{name}` | Android 8.0+ (ARM64) | Signed with the Android debug key: installs directly, not a store build. |")
        elif suffix == ".ipa":
            rows.append(f"| `{name}` | iOS 16+ (ARM64) | Ad-hoc signed, not for direct install: the tool you install it with (SideStore, LiveContainer, Sideloadly...) signs it with your own Apple ID. |")
    if packaged_run:
        windows = "- **Windows** passes the project's automated checks, including a run of this exact packaged build."
    else:
        windows = ("- **Windows** passes the rules tests and the art licence check on this commit; this packaged "
                   "build was inspected (contents and size) but not run.")
    status = [
        windows,
        "- **Android and iOS** are built and inspected automatically but **have not been run on a device**.",
        f"- All files were built from commit `{sha[:7]}`.",
        "- Progress is saved on the device only. There are no accounts, purchases or online features.",
    ]
    if skipped_ios:
        status.insert(2, "- No iOS build in this release.")
    if linux_builds:
        status.insert(2, "- Windows and Android are built on Linux build machines, without Burst optimisations.")
    return "\n".join([
        changelog_section(version), "",
        "## Downloads", "",
        "| File | Platform | Notes |", "|---|---|---|", *rows, "",
        "`SHA256SUMS.txt` lists the checksums.", "",
        f"iOS installers can follow every release through the source feed: `{source_feed.FEED_URL}`", "",
        "## Status", "", *status, "",
        f"See [CHANGELOG.md](https://github.com/{REPO}/blob/main/CHANGELOG.md) for earlier versions.", "",
    ])


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--version", required=True, help="the version, without the leading v")
    parser.add_argument("--check", action="store_true", help="only check that CHANGELOG.md has the entry")
    parser.add_argument("--sha", help="the commit the files were built from")
    parser.add_argument("--packaged-run", action="store_true", help="the packaged Windows build passed a scripted run")
    parser.add_argument("--linux-builds", action="store_true", help="Windows and Android were built on Linux")
    parser.add_argument("files", nargs="*", help="the release files")
    args = parser.parse_args()
    try:
        if args.check:
            section = changelog_section(args.version)
            print(f"CHANGELOG.md has an entry for v{args.version} ({len(section)} characters)")
            return 0
        if not args.sha or not args.files:
            parser.error("--sha and the release files are needed unless --check is given")
        names = [Path(f).name for f in args.files]
        sys.stdout.reconfigure(encoding="utf-8", newline="\n")
        sys.stdout.write(release_notes(args.version, args.sha, names, skipped_ios=not any(n.endswith(".ipa") for n in names),
                                       packaged_run=args.packaged_run, linux_builds=args.linux_builds))
        return 0
    except NotesError as error:
        print(f"::error::{error}" if "GITHUB_ACTIONS" in os.environ else f"error: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
