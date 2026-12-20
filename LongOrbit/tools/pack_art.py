#!/usr/bin/env python3
"""Pack the downloaded art sources into the shipped detail layers (Python 3 + Pillow).

Reads Assets/LongOrbit/Art/Source~ (fetched by fetch_art.py) and writes, deterministically
(no randomness, fixed resampling), one linear RGBA 1024x1024 PNG per detail layer:

  Art/Resources/LongOrbitArt/Terrain/terrain_<i>_<name>_nhc.png   i 0..5: rock, cracked, dunes, snow, regolith, basalt
      R,G = the OpenGL detail normal x,y as stored (0.5 bias)
      B   = tone: albedo luminance, remapped so its 2nd..98th percentiles span 0.15..0.85
            and its mean is 0.5
      A   = cavity: 1 - saturate(4 * (blur16(tone) - tone)), dark in crevices (tile-seamless blur)
  Art/Resources/LongOrbitArt/Hull/hull_<i>_<name>_nhc.png         i 0..2: panels, plating, solar
      R,G = normal x,y; B = tone (same remap); A = roughness
            (blue_metal_plate has no roughness map in the set: 0.35 + 0.4 * (1 - tone))

and, from Art/manifest.json:
  Art/Resources/LongOrbitArt/credits.json   one entry per shipped texture and font (the Credits screen)
  LongOrbit/THIRD_PARTY_NOTICES.md          the same list plus both OFL texts in full

Unity import settings for these files come from their committed .meta files (and
Editor/LongOrbitArtImporter.cs, which enforces the same values). The editor menu
"LongOrbit/Pack Art" (Editor/ArtPack.cs) runs this script.

Usage:  python -I LongOrbit/tools/pack_art.py
"""
import json
import os
import sys

from PIL import Image, ImageChops, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))  # LongOrbit/
ART = os.path.join(ROOT, "Client.Unity", "Assets", "LongOrbit", "Art")
SRC = os.path.join(ART, "Source~")
OUT = os.path.join(ART, "Resources", "LongOrbitArt")
SIZE = 1024
BLUR_RADIUS = 16
PAD = 64  # wrap-around margin for the seamless blur (> 3 x radius)

# (layer file name, albedo, normal, roughness or None, source asset id from the manifest)
TERRAIN = [
    ("terrain_0_rock_nhc", "Terrain/aerial_ground_rock_diff_2k.jpg", "Terrain/aerial_ground_rock_nor_gl_2k.jpg", None, "aerial_ground_rock"),
    ("terrain_1_cracked_nhc", "Terrain/mud_cracked_dry_riverbed_002_diff_2k.jpg", "Terrain/mud_cracked_dry_riverbed_002_nor_gl_2k.jpg", None, "mud_cracked_dry_riverbed_002"),
    ("terrain_2_dunes_nhc", "Terrain/aerial_beach_01_diff_2k.jpg", "Terrain/aerial_beach_01_nor_gl_2k.jpg", None, "aerial_beach_01"),
    ("terrain_3_snow_nhc", "Terrain/snow_field_aerial_col_2k.jpg", "Terrain/snow_field_aerial_nor_gl_2k.jpg", None, "snow_field_aerial"),
    ("terrain_4_regolith_nhc", "Terrain/moon_meteor_01_diff_2k.jpg", "Terrain/moon_meteor_01_nor_gl_2k.jpg", None, "moon_meteor_01"),
    ("terrain_5_basalt_nhc", "Terrain/dark_rock_02_diff_2k.jpg", "Terrain/dark_rock_02_nor_gl_2k.jpg", None, "dark_rock_02"),
]
HULL = [
    ("hull_0_panels_nhc", "Hull/blue_metal_plate_diff_2k.jpg", "Hull/blue_metal_plate_nor_gl_2k.jpg", None, "blue_metal_plate"),
    ("hull_1_plating_nhc", "Hull/metalplates001_color.jpg", "Hull/metalplates001_normal_gl.jpg", "Hull/metalplates001_roughness.jpg", "MetalPlates001"),
    ("hull_2_solar_nhc", "Hull/solarpanel003_color.jpg", "Hull/solarpanel003_normal_gl.jpg", "Hull/solarpanel003_roughness.jpg", "SolarPanel003"),
]

FONT_NAMES = {
    "ChakraPetch-SemiBold.ttf": "Chakra Petch SemiBold",
    "ChakraPetch-Bold.ttf": "Chakra Petch Bold",
    "NotoSans-Regular.ttf": "Noto Sans Regular",
    "NotoSans-SemiBold.ttf": "Noto Sans SemiBold",
}


def load(rel, mode):
    path = os.path.join(SRC, rel.replace("/", os.sep))
    if not os.path.exists(path):
        sys.exit("missing source %s: run LongOrbit/tools/fetch_art.py first" % rel)
    im = Image.open(path)
    im.load()
    im = im.convert(mode)
    if im.size != (SIZE, SIZE):
        im = im.resize((SIZE, SIZE), Image.BILINEAR)
    im.info.clear()
    return im


def tone_lut(gray):
    """A 256-entry LUT taking luminance to tone: p2 -> 0.15, p98 -> 0.85, piecewise linear through a
    pivot chosen (by bisection) so the mean of the result is 0.5."""
    hist = gray.histogram()
    total = float(sum(hist))

    def percentile(q):
        acc = 0.0
        for v, n in enumerate(hist):
            acc += n
            if acc >= q * total:
                return float(v)
        return 255.0

    p2, p98 = percentile(0.02), percentile(0.98)
    if p98 - p2 < 2.0:
        p2, p98 = max(0.0, p2 - 1.0), min(255.0, p98 + 1.0)

    def build(pivot):
        lut = []
        for v in range(256):
            if v <= pivot:
                t = 0.15 + (v - p2) / max(pivot - p2, 1e-6) * 0.35
            else:
                t = 0.5 + (v - pivot) / max(p98 - pivot, 1e-6) * 0.35
            lut.append(min(255, max(0, int(round(t * 255.0)))))
        return lut

    def mean(lut):
        return sum(n * lut[v] for v, n in enumerate(hist)) / total / 255.0

    lo, hi = p2 + 0.5, p98 - 0.5
    for _ in range(40):
        mid = (lo + hi) * 0.5
        # A higher pivot maps more values below 0.5, so the mean falls as the pivot rises.
        if mean(build(mid)) > 0.5:
            lo = mid
        else:
            hi = mid
    return build((lo + hi) * 0.5)


def wrap_blur(gray):
    """Gaussian blur that wraps around the edges, so a tileable texture stays tileable."""
    w, h = gray.size
    canvas = Image.new("L", (w + 2 * PAD, h + 2 * PAD))
    for dx in (-1, 0, 1):
        for dy in (-1, 0, 1):
            canvas.paste(gray, (PAD + dx * w, PAD + dy * h))
    blurred = canvas.filter(ImageFilter.GaussianBlur(BLUR_RADIUS))
    return blurred.crop((PAD, PAD, PAD + w, PAD + h))


def pack(name, albedo_rel, normal_rel, rough_rel, folder, kind):
    gray = load(albedo_rel, "L")
    tone = gray.point(tone_lut(gray))
    nrm = load(normal_rel, "RGB")
    r, g, _ = nrm.split()
    if kind == "terrain":
        diff = ImageChops.subtract(wrap_blur(tone), tone)          # max(blur - tone, 0)
        alpha = diff.point([255 - min(255, 4 * v) for v in range(256)])
    elif rough_rel is not None:
        alpha = load(rough_rel, "L")
    else:
        alpha = tone.point([int(round((0.35 + 0.4 * (1.0 - v / 255.0)) * 255.0)) for v in range(256)])
    out = Image.merge("RGBA", (r, g, tone, alpha))
    os.makedirs(os.path.join(OUT, folder), exist_ok=True)
    path = os.path.join(OUT, folder, name + ".png")
    out.save(path, format="PNG", optimize=False, compress_level=9)
    print("packed %s/%s.png" % (folder, name))
    return "%s/%s.png" % (folder, name)


def credits_and_notices(shipped_textures):
    with open(os.path.join(ART, "manifest.json"), encoding="utf-8") as f:
        manifest = json.load(f)["files"]
    by_asset = {}
    for row in manifest:
        if row.get("assetId"):
            by_asset.setdefault(row["assetId"], row)

    entries = []
    for rel, asset in shipped_textures:
        row = by_asset[asset]
        entries.append({
            "file": rel, "kind": "texture", "name": row["name"],
            "author": row["author"], "source": row["source"], "licence": row["licence"],
            "url": row["page"], "licenceText": "",
        })
    for row in manifest:
        base = os.path.basename(row["file"])
        if base in FONT_NAMES:
            entries.append({
                "file": "Fonts/" + base, "kind": "font", "name": FONT_NAMES[base],
                "author": row["author"], "source": row["source"], "licence": row["licence"],
                "url": row["page"], "licenceText": row["licenceText"],
            })
    for e in entries:
        if e["licence"] not in ("CC0", "OFL-1.1"):
            sys.exit("%s: licence %s is not allowed (CC0 or OFL-1.1 only)" % (e["file"], e["licence"]))

    credits = {
        "comment": "Written by LongOrbit/tools/pack_art.py from Art/manifest.json. Shown on the Credits screen.",
        "entries": entries,
    }
    with open(os.path.join(OUT, "credits.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(credits, f, indent=2, ensure_ascii=False)
        f.write("\n")
    print("wrote credits.json (%d entries)" % len(entries))

    lic = {
        "CC0": "CC0 1.0 Universal (public domain dedication), https://creativecommons.org/publicdomain/zero/1.0/",
        "OFL-1.1": "SIL Open Font License 1.1 (full text below)",
    }
    lines = [
        "# Third-party notices",
        "",
        "Long Orbit ships the following third-party textures and fonts. The textures are CC0 (no",
        "attribution required; credited anyway). The fonts are under the SIL Open Font License 1.1,",
        "whose full text follows and also ships in the game (Resources/LongOrbitArt/Licences) and",
        "is shown on the in-game Credits & licences screen.",
        "",
        "Generated by `LongOrbit/tools/pack_art.py` from `Client.Unity/Assets/LongOrbit/Art/manifest.json`",
        "(which records every source file's download URL and SHA-256; `tools/fetch_art.py --verify` re-checks them).",
        "",
        "## Textures",
        "",
        "Packed into the detail layers under `Client.Unity/Assets/LongOrbit/Art/Resources/LongOrbitArt/`.",
        "",
        "| Shipped file | Source asset | Author | Source | Licence |",
        "|---|---|---|---|---|",
    ]
    for e in entries:
        if e["kind"] == "texture":
            lines.append("| `%s` | [%s](%s) | %s | %s | %s |" % (e["file"], e["name"], e["url"], e["author"], e["source"], lic[e["licence"]]))
    lines += ["", "## Fonts", "", "| Shipped file | Font | Author | Source | Licence |", "|---|---|---|---|---|"]
    for e in entries:
        if e["kind"] == "font":
            lines.append("| `%s` | [%s](%s) | %s | %s | %s |" % (e["file"], e["name"], e["url"], e["author"], e["source"], lic[e["licence"]]))
    for title, rel in (("Chakra Petch", "Licences/OFL-ChakraPetch.txt"), ("Noto Sans", "Licences/OFL-NotoSans.txt")):
        with open(os.path.join(OUT, rel.replace("/", os.sep)), encoding="utf-8") as f:
            text = f.read().replace("\r\n", "\n").rstrip("\n")
        lines += ["", "## Licence: %s (SIL Open Font License 1.1)" % title, "", "```", text, "```"]
    with open(os.path.join(ROOT, "THIRD_PARTY_NOTICES.md"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    print("wrote THIRD_PARTY_NOTICES.md")


def main():
    shipped = []
    for name, a, n, r, asset in TERRAIN:
        shipped.append((pack(name, a, n, r, "Terrain", "terrain"), asset))
    for name, a, n, r, asset in HULL:
        shipped.append((pack(name, a, n, r, "Hull", "hull"), asset))
    credits_and_notices(shipped)
    return 0


if __name__ == "__main__":
    sys.exit(main())
