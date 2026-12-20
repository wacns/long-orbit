#!/usr/bin/env python3
"""Fetch the approved third-party art sources for Long Orbit.

Standard library only. Downloads exactly the planned list of CC0 textures
(Poly Haven, ambientCG) and SIL OFL 1.1 fonts plus their licence texts,
verifies every file (byte size where it is known, file signature, never an
HTML error page), unzips the two ambientCG bundles keeping only the Color,
NormalGL and Roughness maps, and writes Art/manifest.json with the source
page, download URL, licence, author, fetch date and SHA-256 of every file.

Texture sources go to Assets/LongOrbit/Art/Source~/ (ignored by Unity and by
git); fonts and licence texts go straight to Resources/LongOrbitArt/.

Re-runs are idempotent: a file whose SHA-256 already matches the manifest is
skipped. `--verify` re-downloads everything into memory and checks that each
SHA-256 still matches the manifest without touching any file.

Usage:
  python LongOrbit/tools/fetch_art.py            # fetch what is missing
  python LongOrbit/tools/fetch_art.py --verify   # re-download, compare only
  python LongOrbit/tools/fetch_art.py --force    # fetch everything again
"""
import argparse
import datetime
import hashlib
import io
import json
import os
import sys
import time
import urllib.request
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))  # LongOrbit/
ASSETS = os.path.join(ROOT, "Client.Unity", "Assets", "LongOrbit")
ART = os.path.join(ASSETS, "Art")
MANIFEST = os.path.join(ART, "manifest.json")
USER_AGENT = "Mozilla/5.0 (compatible; art-fetch/1.0)"

PH = "https://dl.polyhaven.org/file/ph-assets/Textures/jpg/2k/{id}/{file}"
GF = "https://raw.githubusercontent.com/google/fonts/main/ofl/{path}"
NOTO = "https://cdn.jsdelivr.net/gh/notofonts/notofonts.github.io/fonts/NotoSans/hinted/ttf/{file}"


def _ph(asset_id, file, size, folder="Terrain"):
    return {
        "file": "Art/Source~/%s/%s" % (folder, file),
        "url": PH.format(id=asset_id, file=file),
        "page": "https://polyhaven.com/a/" + asset_id,
        "assetId": asset_id,
        "source": "Poly Haven",
        "licence": "CC0",
        "kind": "jpg",
        "size": size,
    }


def _acg(asset_id, name, size, prefix):
    return {
        "file": "Art/Source~/Hull/%s_1K-JPG.zip" % asset_id,
        "url": "https://ambientcg.com/get?file=%s_1K-JPG.zip" % asset_id,
        "page": "https://ambientcg.com/a/" + asset_id,
        "assetId": asset_id,
        "name": name,
        "source": "ambientCG",
        "author": "ambientCG.com",
        "licence": "CC0",
        "kind": "zip",
        "size": size,
        # zip member suffix -> kept file name (in the zip's own folder)
        "keep": {
            "_Color.jpg": prefix + "_color.jpg",
            "_NormalGL.jpg": prefix + "_normal_gl.jpg",
            "_Roughness.jpg": prefix + "_roughness.jpg",
        },
    }


FILES = [
    _ph("aerial_ground_rock", "aerial_ground_rock_diff_2k.jpg", 2522323),
    _ph("aerial_ground_rock", "aerial_ground_rock_nor_gl_2k.jpg", 2486280),
    _ph("mud_cracked_dry_riverbed_002", "mud_cracked_dry_riverbed_002_diff_2k.jpg", 3199788),
    _ph("mud_cracked_dry_riverbed_002", "mud_cracked_dry_riverbed_002_nor_gl_2k.jpg", 5622981),
    _ph("aerial_beach_01", "aerial_beach_01_diff_2k.jpg", 457152),
    _ph("aerial_beach_01", "aerial_beach_01_nor_gl_2k.jpg", 863847),
    _ph("snow_field_aerial", "snow_field_aerial_col_2k.jpg", 2769596),
    _ph("snow_field_aerial", "snow_field_aerial_nor_gl_2k.jpg", 2320174),
    _ph("moon_meteor_01", "moon_meteor_01_diff_2k.jpg", 1201970),
    _ph("moon_meteor_01", "moon_meteor_01_nor_gl_2k.jpg", 4672564),
    _ph("dark_rock_02", "dark_rock_02_diff_2k.jpg", 2441558),
    _ph("dark_rock_02", "dark_rock_02_nor_gl_2k.jpg", 3870014),
    _ph("blue_metal_plate", "blue_metal_plate_diff_2k.jpg", 1518621, "Hull"),
    _ph("blue_metal_plate", "blue_metal_plate_nor_gl_2k.jpg", 948237, "Hull"),
    _acg("MetalPlates001", "Metal Plates 001", 5069618, "metalplates001"),
    _acg("SolarPanel003", "Solar Panel 003", 4915508, "solarpanel003"),
    {
        "file": "Art/Resources/LongOrbitArt/Fonts/ChakraPetch-SemiBold.ttf",
        "url": GF.format(path="chakrapetch/ChakraPetch-SemiBold.ttf"),
        "page": "https://fonts.google.com/specimen/Chakra+Petch",
        "source": "Google Fonts", "author": "Cadson Demak",
        "licence": "OFL-1.1", "kind": "ttf", "size": 78604,
        "licenceText": "LongOrbitArt/Licences/OFL-ChakraPetch",
    },
    {
        "file": "Art/Resources/LongOrbitArt/Fonts/ChakraPetch-Bold.ttf",
        "url": GF.format(path="chakrapetch/ChakraPetch-Bold.ttf"),
        "page": "https://fonts.google.com/specimen/Chakra+Petch",
        "source": "Google Fonts", "author": "Cadson Demak",
        "licence": "OFL-1.1", "kind": "ttf", "size": 78384,
        "licenceText": "LongOrbitArt/Licences/OFL-ChakraPetch",
    },
    {
        "file": "Art/Resources/LongOrbitArt/Fonts/NotoSans-Regular.ttf",
        "url": NOTO.format(file="NotoSans-Regular.ttf"),
        "page": "https://notofonts.github.io/",
        "source": "Noto Fonts", "author": "The Noto Project Authors",
        "licence": "OFL-1.1", "kind": "ttf", "size": 621572,
        "licenceText": "LongOrbitArt/Licences/OFL-NotoSans",
    },
    {
        "file": "Art/Resources/LongOrbitArt/Fonts/NotoSans-SemiBold.ttf",
        "url": NOTO.format(file="NotoSans-SemiBold.ttf"),
        "page": "https://notofonts.github.io/",
        "source": "Noto Fonts", "author": "The Noto Project Authors",
        "licence": "OFL-1.1", "kind": "ttf", "size": 625052,
        "licenceText": "LongOrbitArt/Licences/OFL-NotoSans",
    },
    {
        "file": "Art/Resources/LongOrbitArt/Licences/OFL-ChakraPetch.txt",
        "url": GF.format(path="chakrapetch/OFL.txt"),
        "page": "https://github.com/google/fonts/tree/main/ofl/chakrapetch",
        "source": "Google Fonts", "author": "Cadson Demak",
        "licence": "OFL-1.1", "kind": "ofl", "size": None,
    },
    {
        "file": "Art/Resources/LongOrbitArt/Licences/OFL-NotoSans.txt",
        "url": GF.format(path="notosans/OFL.txt"),
        "page": "https://github.com/google/fonts/tree/main/ofl/notosans",
        "source": "Google Fonts", "author": "The Noto Project Authors",
        "licence": "OFL-1.1", "kind": "ofl", "size": None,
    },
]


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def sha256_file(path):
    with open(path, "rb") as f:
        return sha256(f.read())


def get(url, tries=3):
    last = None
    for attempt in range(tries):
        try:
            req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
            with urllib.request.urlopen(req, timeout=120) as r:  # follows redirects
                return r.read(), r.headers.get("Content-Type", "")
        except Exception as e:  # network hiccup: retry
            last = e
            time.sleep(2 * (attempt + 1))
    raise RuntimeError("download failed: %s (%s)" % (url, last))


def check(entry, data, ctype):
    """Raise if data is not the real file (HTML error page, truncated, wrong type)."""
    head = data[:16]
    if head.lstrip().lower().startswith((b"<!doctype", b"<html", b"<?xml")) or "text/html" in ctype:
        raise RuntimeError("%s: server returned an HTML page, not the file" % entry["url"])
    kind = entry["kind"]
    if kind == "jpg" and not head.startswith(b"\xff\xd8\xff"):
        raise RuntimeError("%s: not a JPEG" % entry["url"])
    if kind == "zip" and not head.startswith(b"PK\x03\x04"):
        raise RuntimeError("%s: not a zip" % entry["url"])
    if kind == "ttf" and head[:4] not in (b"\x00\x01\x00\x00", b"true"):
        raise RuntimeError("%s: not a TrueType font" % entry["url"])
    if kind == "ofl":
        text = data.decode("utf-8", "replace")
        if "SIL OPEN FONT LICENSE" not in text.upper():
            raise RuntimeError("%s: not an OFL licence text" % entry["url"])
    if entry.get("size") and len(data) != entry["size"]:
        raise RuntimeError("%s: %d bytes, expected %d" % (entry["url"], len(data), entry["size"]))


def polyhaven_author(asset_id, cache):
    if asset_id in cache:
        return cache[asset_id]
    try:
        data, _ = get("https://api.polyhaven.com/info/" + asset_id)
        info = json.loads(data.decode("utf-8"))
        author = ", ".join(sorted(info.get("authors", {}).keys())) or "Poly Haven"
        name = info.get("name") or asset_id
    except Exception:
        author, name = None, None  # lookup failed: the caller keeps what the manifest had
    cache[asset_id] = (author, name)
    return cache[asset_id]


def unzip_keep(entry, data, dest_dir):
    """Extract only the kept maps (renamed) and return {name: sha256}."""
    out = {}
    with zipfile.ZipFile(io.BytesIO(data)) as z:
        names = z.namelist()
        for suffix, target in entry["keep"].items():
            hits = [n for n in names if n.endswith(suffix)]
            if not hits:
                if suffix == "_NormalGL.jpg":
                    raise RuntimeError("%s: no NormalGL map in the zip (never use NormalDX)" % entry["url"])
                raise RuntimeError("%s: no %s in the zip" % (entry["url"], suffix))
            blob = z.read(hits[0])
            if not blob.startswith(b"\xff\xd8\xff"):
                raise RuntimeError("%s: %s is not a JPEG" % (entry["url"], hits[0]))
            if dest_dir is not None:
                with open(os.path.join(dest_dir, target), "wb") as f:
                    f.write(blob)
            out[target] = sha256(blob)
    return out


def load_manifest():
    if os.path.exists(MANIFEST):
        with open(MANIFEST, encoding="utf-8") as f:
            m = json.load(f)
        return {e["file"]: e for e in m.get("files", [])}
    return {}


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--verify", action="store_true", help="re-download and compare with the manifest only")
    ap.add_argument("--force", action="store_true", help="download every file again")
    args = ap.parse_args()

    old = load_manifest()
    authors = {}
    today = datetime.date.today().isoformat()
    rows, failures = [], 0

    for entry in FILES:
        path = os.path.join(ASSETS, entry["file"].replace("/", os.sep))
        prev = old.get(entry["file"])
        row = {k: v for k, v in entry.items() if k not in ("kind", "keep", "size")}
        if entry["source"] == "Poly Haven":
            if prev is not None and prev.get("author") and not args.force:
                author, name = prev["author"], prev.get("name") or entry["assetId"]
            else:
                author, name = polyhaven_author(entry["assetId"], authors)
                if author is None:
                    author = prev.get("author") if prev is not None and prev.get("author") else "Poly Haven"
                    name = prev.get("name") if prev is not None and prev.get("name") else entry["assetId"]
            row["author"] = author
            row["name"] = name
        else:
            row["name"] = entry.get("name") or os.path.splitext(os.path.basename(entry["file"]))[0]
        row["bytes"] = entry.get("size")
        if prev is not None:
            # Keep what was measured (hash, size, date); take the descriptive fields from this script.
            kept = {k: prev[k] for k in ("sha256", "bytes", "fetched", "extracted") if k in prev}
            prev = dict(row, **kept)

        if args.verify:
            data, ctype = get(entry["url"])
            check(entry, data, ctype)
            digest = sha256(data)
            ok = prev is not None and prev.get("sha256") == digest
            if entry["kind"] == "zip" and ok:
                ok = unzip_keep(entry, data, None) == prev.get("extracted")
            print("%s  %s" % ("OK  " if ok else "FAIL", entry["file"]))
            failures += 0 if ok else 1
            continue

        # Idempotent skip: the file (or, for a zip, every kept map) matches the manifest.
        if not args.force and prev is not None:
            if entry["kind"] == "zip":
                folder = os.path.dirname(path)
                ext = prev.get("extracted", {})
                if ext and all(os.path.exists(os.path.join(folder, n)) and sha256_file(os.path.join(folder, n)) == h
                               for n, h in ext.items()):
                    print("skip  " + entry["file"])
                    rows.append(prev)
                    continue
            elif os.path.exists(path) and sha256_file(path) == prev.get("sha256"):
                print("skip  " + entry["file"])
                rows.append(prev)
                continue

        data, ctype = get(entry["url"])
        check(entry, data, ctype)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        row["sha256"] = sha256(data)
        row["bytes"] = len(data)
        row["fetched"] = today
        if entry["kind"] == "zip":
            # The zip itself is not kept: only the renamed Color/NormalGL/Roughness maps.
            row["extracted"] = unzip_keep(entry, data, os.path.dirname(path))
        else:
            with open(path, "wb") as f:
                f.write(data)
        if prev is not None and prev.get("sha256") not in (None, row["sha256"]):
            print("CHANGED  %s (sha256 differs from the manifest)" % entry["file"])
        print("got   %s  %d bytes" % (entry["file"], len(data)))
        rows.append(row)

    if args.verify:
        print("%d of %d files match manifest.json" % (len(FILES) - failures, len(FILES)))
        return 1 if failures else 0

    manifest = {
        "comment": "Third-party art sources. Written by LongOrbit/tools/fetch_art.py. "
                   "Sources under Art/Source~ are not committed; re-run fetch_art.py to get them.",
        "policy": "Only CC0 (textures) and SIL OFL 1.1 (fonts) may ship.",
        "files": rows,
    }
    with open(MANIFEST, "w", encoding="utf-8", newline="\n") as f:
        json.dump(manifest, f, indent=2, ensure_ascii=False)
        f.write("\n")
    print("wrote " + os.path.relpath(MANIFEST, ROOT))
    return 0


if __name__ == "__main__":
    sys.exit(main())
