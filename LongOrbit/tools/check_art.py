#!/usr/bin/env python3
"""The shipped third-party art check from verify.ps1 (Test-Art), for machines without Unity.

Every file and folder under Assets/LongOrbit/Art (but the ignored Source~ downloads) has a committed
.meta, every shipped texture and font has a credits.json entry with a CC0 or OFL-1.1 licence, and
both OFL texts ship. Keep it in step with Test-Art in verify.ps1.

    python check_art.py      prints the problems found; exits 1 if there are any
"""
from __future__ import annotations

import json
import subprocess
import sys
from pathlib import Path

APP_ROOT = Path(__file__).resolve().parent.parent
ART = APP_ROOT / "Client.Unity" / "Assets" / "LongOrbit" / "Art"
SHIPPED = ART / "Resources" / "LongOrbitArt"
LICENCES = {"CC0", "OFL-1.1"}
SHIPPED_TYPES = {".png", ".jpg", ".tga", ".exr", ".ttf", ".otf"}
OFL_TEXTS = ("OFL-ChakraPetch.txt", "OFL-NotoSans.txt")


def rel(path: Path) -> str:
    return path.relative_to(APP_ROOT).as_posix()


def issues() -> list[str]:
    if not SHIPPED.exists():
        return [f"missing {rel(SHIPPED)}"]
    found = []
    tracked = set(subprocess.run(
        ["git", "-C", str(APP_ROOT), "ls-files", "--", "Client.Unity/Assets/LongOrbit/Art", "Client.Unity/Assets/LongOrbit/Art.meta"],
        capture_output=True, text=True, encoding="utf-8", check=True).stdout.splitlines())
    items = [ART] + sorted(p for p in ART.rglob("*") if "Source~" not in p.as_posix())
    for item in items:
        if item.name.lower().endswith(".meta"):
            continue
        if rel(item) + ".meta" not in tracked:
            found.append(f"no committed .meta for {rel(item)}")
        if item.is_file() and rel(item) not in tracked:
            found.append(f"not committed: {rel(item)}")

    credits_file = SHIPPED / "credits.json"
    if not credits_file.exists():
        return found + ["credits.json is missing"]
    licences = {}
    for entry in json.loads(credits_file.read_text(encoding="utf-8-sig"))["entries"]:
        licences[entry["file"]] = entry.get("licence")
        if entry.get("licence") not in LICENCES:
            found.append(f"credits.json: {entry['file']} has licence '{entry.get('licence')}' (only CC0 or OFL-1.1 may ship)")
        text = entry.get("licenceText")
        if text and not (ART / "Resources" / (text + ".txt")).exists():
            found.append(f"credits.json: the licence text {text} of {entry['file']} is missing")
    for path in sorted(SHIPPED.rglob("*")):
        if path.is_file() and path.suffix.lower() in SHIPPED_TYPES:
            name = path.relative_to(SHIPPED).as_posix()
            if name not in licences:
                found.append(f"no credits.json entry for shipped file {name}")
    for ofl in OFL_TEXTS:
        if not (SHIPPED / "Licences" / ofl).exists():
            found.append(f"missing licence text Licences/{ofl}")
    return found


def main() -> int:
    found = issues()
    for line in found[:20]:
        print("   " + line)
    if found:
        print(f"art: {len(found)} problems")
        return 1
    print("art: every art file has a committed .meta; every shipped texture and font is credited as CC0 or OFL-1.1")
    return 0


if __name__ == "__main__":
    sys.exit(main())
