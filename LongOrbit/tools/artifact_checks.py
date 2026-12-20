#!/usr/bin/env python3
"""Packaging and checks for Long Orbit release files, shared by release.py and the release workflow.

    python artifact_checks.py package-windows BUILD_DIR OUT.zip    zip a Windows build (root folder LongOrbit/)
    python artifact_checks.py windows ZIP --version V              layout and size of the Windows zip
    python artifact_checks.py apk APK --version V --build-tools DIR
                                     package id, version, ARM64, signature, signing key and size of the APK
    python artifact_checks.py ipa IPA --version V                  bundle id, version, build number and size
    python artifact_checks.py private FILE... [--needles-env VAR] [--needle S] [--warn S] [--require-needles]
                                     fails if a file (or any file inside a zip-style archive) contains a needle

Every check stops at the first problem with a message saying what is wrong.
"""
from __future__ import annotations

import argparse
import os
import plistlib
import re
import subprocess
import sys
import zipfile
from pathlib import Path
from typing import Callable

APP = "LongOrbit"
PACKAGE_ID = "com.wacns.longorbit"
# Unity writes a "<Product>_BackUpThisFolder_ButDontShipItWithYourGame" folder next to the player.
DONT_SHIP_SUFFIX = "_BackUpThisFolder_ButDontShipItWithYourGame"
# Package size limits in MB (v0.27.0 art budget): above the first a warning, above the second the release fails.
SIZE_LIMITS_MB = {"apk": (45.0, 50.0), "ipa": (55.0, 60.0)}
# The Windows zip may grow by at most this much over v0.26.0's (LongOrbit-0.26.0-win-x64.zip, 40,274,166 bytes).
WIN_ZIP_BASELINE_BYTES = 40_274_166
WIN_ZIP_GROWTH_MB = 30.0
# SHA-256 of the certificate every Android release so far is signed with (the release PC's Android
# debug key). Android only installs an update over an app signed with the same certificate, so an
# APK signed with any other key is refused here. Not configurable on purpose.
ANDROID_SIGNER_SHA256 = "1f912c89beeea253e22b41e26d91ef7bcc3e23e2c3e9144c91735bc201fcb068"

Log = Callable[[str], None]


class CheckError(Exception):
    pass


def _print(message: str) -> None:
    print(message, flush=True)


def version_code(version: str) -> int:
    """Android versionCode and iOS build number, as LongOrbitBuild.ApplyVersion derives them."""
    major, minor, patch = (int(x) for x in version.split("."))
    return major * 10000 + minor * 100 + patch


def check_size(kind: str, path: Path, log: Log = _print) -> None:
    """Fails if a package is over its hard size limit; warns above the target."""
    mb = path.stat().st_size / 2**20
    if kind == "zip":
        limit = WIN_ZIP_BASELINE_BYTES / 2**20 + WIN_ZIP_GROWTH_MB
        if mb > limit:
            raise CheckError(f"{path.name} is {mb:.1f} MB, over the limit of {limit:.1f} MB (v0.26.0 + {WIN_ZIP_GROWTH_MB:.0f} MB)")
        log(f"size: {path.name} {mb:.1f} MB (limit {limit:.1f} MB)")
        return
    target, limit = SIZE_LIMITS_MB[kind]
    if mb > limit:
        raise CheckError(f"{path.name} is {mb:.1f} MB, over the limit of {limit:.0f} MB")
    if mb > target:
        log(f"size: WARNING {path.name} is {mb:.1f} MB, over the {target:.0f} MB target (limit {limit:.0f} MB)")
    else:
        log(f"size: {path.name} {mb:.1f} MB (target {target:.0f} MB, limit {limit:.0f} MB)")


# --------------------------------------------------------------------------- Windows

def package_windows(source: Path, archive: Path,
                    transform: Callable[[bytes], tuple[bytes, int]] | None = None) -> tuple[int, int]:
    """Zips a Windows player folder under a root folder named LongOrbit/, leaving out Unity's
    do-not-ship folders. transform, if given, rewrites each file's bytes and returns how many
    replacements it made. Returns (files, replacements)."""
    if not (source / f"{APP}.exe").exists():
        raise CheckError(f"no {APP}.exe in {source}")
    archive.parent.mkdir(parents=True, exist_ok=True)
    files = replaced = 0
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as z:
        for folder, dirs, names in os.walk(source):
            dirs[:] = sorted(d for d in dirs if not d.endswith(DONT_SHIP_SUFFIX))
            for file_name in sorted(names):
                path = Path(folder) / file_name
                data = path.read_bytes()
                if transform:
                    data, count = transform(data)
                    replaced += count
                z.writestr(f"{APP}/" + path.relative_to(source).as_posix(), data)
                files += 1
    return files, replaced


def check_windows_zip(path: Path, log: Log = _print) -> None:
    with zipfile.ZipFile(path) as z:
        names = z.namelist()
        bad = z.testzip()
    if bad:
        raise CheckError(f"{path.name}: {bad} is corrupt")
    outside = [n for n in names if not n.startswith(f"{APP}/")]
    if outside:
        raise CheckError(f"{path.name}: files outside the {APP}/ folder: {outside[:5]}")
    for required in (f"{APP}/{APP}.exe", f"{APP}/UnityPlayer.dll"):
        if required not in names:
            raise CheckError(f"{path.name} has no {required}")
    if not any(n.startswith(f"{APP}/{APP}_Data/") for n in names):
        raise CheckError(f"{path.name} has no {APP}/{APP}_Data folder")
    leaked = [n for n in names if DONT_SHIP_SUFFIX in n]
    if leaked:
        raise CheckError(f"{path.name} contains a do-not-ship folder: {leaked[:3]}")
    log(f"windows: {path.name} has {len(names)} files under {APP}/, with {APP}.exe and its data folder")
    check_size("zip", path, log)


# --------------------------------------------------------------------------- Android

def _tool(build_tools: Path, name: str) -> Path:
    for candidate in (name, name + ".exe", name + ".bat"):
        if (build_tools / candidate).exists():
            return build_tools / candidate
    raise CheckError(f"{name} not found in {build_tools}")


def _run(cmd: list, env: dict | None = None) -> subprocess.CompletedProcess:
    return subprocess.run([str(c) for c in cmd], env=env, capture_output=True, text=True, encoding="utf-8", errors="replace")


def apk_signers(apk: Path, build_tools: Path, env: dict | None = None) -> tuple[bool, list[str], str]:
    """(verifies, certificate SHA-256 digests, apksigner output)."""
    result = _run([_tool(build_tools, "apksigner"), "verify", "--verbose", "--print-certs", apk], env)
    output = result.stdout + result.stderr
    # apksigner's signer labels vary by version: "Signer #1 certificate ...", "Signer (minSdkVersion=24,
    # maxSdkVersion=...) certificate ...", and build-tools 37's "V3.0 Signer: certificate ...".
    # Accept any of them; the digest itself is what is checked.
    digests = re.findall(r"^(?:V[\d.]+ )?Signer\b[^\n]*?certificate SHA-256 digest: ([0-9a-fA-F]{64})\s*$", output, re.MULTILINE)
    return result.returncode == 0 and "Verifies" in output, [d.lower() for d in digests], output


def check_apk(apk: Path, version: str, build_tools: Path, env: dict | None = None, log: Log = _print) -> None:
    badging_run = _run([_tool(build_tools, "aapt2"), "dump", "badging", apk], env)
    if badging_run.returncode != 0:
        raise CheckError(f"aapt2 could not read {apk.name}: {badging_run.stderr[-400:]}")
    badging = badging_run.stdout
    code = version_code(version)
    first = badging.splitlines()[0][:200] if badging else ""
    if f"package: name='{PACKAGE_ID}'" not in badging:
        raise CheckError(f"APK package id is not {PACKAGE_ID}: {first}")
    if f"versionName='{version}'" not in badging or f"versionCode='{code}'" not in badging:
        raise CheckError(f"APK version does not match {version} ({code}): {first}")
    if "native-code: 'arm64-v8a'" not in badging:
        raise CheckError("APK is not an arm64-v8a build (an IL2CPP ARM64 build is expected; Unity falls back to Mono ARMv7 when it finds no NDK)")
    verifies, digests, output = apk_signers(apk, build_tools, env)
    if not verifies:
        raise CheckError("APK signature does not verify:\n" + output[-600:])
    if not digests or any(d != ANDROID_SIGNER_SHA256 for d in digests):
        cert_lines = "\n".join(l for l in output.splitlines() if "certificate" in l.lower())
        raise CheckError(f"APK is signed with certificate {digests or 'unknown'}, not the release key {ANDROID_SIGNER_SHA256}: "
                         "phones with an earlier release would refuse it as an update\napksigner reported:\n" + (cert_lines or output[-600:]))
    log(f"android: {apk.name} {apk.stat().st_size / 2**20:.1f} MB, {PACKAGE_ID} {version} ({code}), arm64-v8a, "
        "signature verifies with the release key")
    check_size("apk", apk, log)


# --------------------------------------------------------------------------- iOS

def check_ipa(ipa: Path, version: str, log: Log = _print) -> None:
    with zipfile.ZipFile(ipa) as z:
        plists = [n for n in z.namelist() if n.startswith("Payload/") and n.endswith(".app/Info.plist") and n.count("/") == 2]
        if not plists:
            raise CheckError(f"{ipa.name} has no Payload/<app>.app/Info.plist")
        info = plistlib.loads(z.read(plists[0]))
        signed = [n for n in z.namelist() if "_CodeSignature" in n or "embedded.mobileprovision" in n]
    code = str(version_code(version))
    if info.get("CFBundleIdentifier") != PACKAGE_ID:
        raise CheckError(f"IPA bundle id is {info.get('CFBundleIdentifier')}, expected {PACKAGE_ID}")
    if info.get("CFBundleShortVersionString") != version:
        raise CheckError(f"IPA version is {info.get('CFBundleShortVersionString')}, expected {version}")
    if str(info.get("CFBundleVersion")) != code:
        raise CheckError(f"IPA build number is {info.get('CFBundleVersion')}, expected {code}")
    log(f"ios: {ipa.name} {ipa.stat().st_size / 2**20:.1f} MB, {PACKAGE_ID} {version} ({code}), "
        f"minimum iOS {info.get('MinimumOSVersion')}, {'signed' if signed else 'unsigned'}")
    check_size("ipa", ipa, log)


# --------------------------------------------------------------------------- private strings

def needle_bytes(text: str) -> list[bytes]:
    return [text.encode("utf-8"), text.encode("utf-16-le")]


def find_needles(path: Path, needles: list[str]) -> dict[int, list[str]]:
    """For each needle (by index) the files it was found in, looking inside zip-style archives too."""
    encoded = [(i, needle_bytes(n)) for i, n in enumerate(needles)]
    hits: dict[int, list[str]] = {}

    def scan(label: str, data: bytes) -> None:
        for i, forms in encoded:
            if any(f in data for f in forms):
                hits.setdefault(i, []).append(label)

    if zipfile.is_zipfile(path):
        with zipfile.ZipFile(path) as archive:
            for entry in archive.namelist():
                scan(f"{path.name}:{entry}", archive.read(entry))
    else:
        scan(path.name, path.read_bytes())
    return hits


def check_private(paths: list[Path], fatal: list[str], warn: list[str], log: Log = _print) -> None:
    """Fails if any file contains a fatal needle; logs files that contain a warn needle.
    Needles are never printed in full: some are private and the log may be public."""
    fatal = [n for n in fatal if n]
    warn = [n for n in warn if n]
    problems = []
    for path in paths:
        for i, files in find_needles(path, fatal + warn).items():
            if i < len(fatal):
                problems.append(f"{path.name}: private string #{i + 1} found in {files[:3]}")
            else:
                log(f"private: WARNING {path.name} contains '{warn[i - len(fatal)]}' in {files[:3]}")
    if problems:
        raise CheckError("\n".join(problems))
    log(f"private: none of {len(fatal)} private strings appears in {len(paths)} files")


# --------------------------------------------------------------------------- command line

def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = parser.add_subparsers(dest="command", required=True)
    p = sub.add_parser("package-windows")
    p.add_argument("source", type=Path)
    p.add_argument("archive", type=Path)
    p = sub.add_parser("windows")
    p.add_argument("zip", type=Path)
    p = sub.add_parser("apk")
    p.add_argument("apk", type=Path)
    p.add_argument("--version", required=True)
    p.add_argument("--build-tools", type=Path, required=True, help="Android SDK build-tools folder (aapt2, apksigner)")
    p = sub.add_parser("ipa")
    p.add_argument("ipa", type=Path)
    p.add_argument("--version", required=True)
    p = sub.add_parser("private")
    p.add_argument("files", type=Path, nargs="+")
    p.add_argument("--needles-env", help="environment variable holding private strings, one per line or comma-separated")
    p.add_argument("--needle", action="append", default=[], help="a string that must not appear (repeatable)")
    p.add_argument("--warn", action="append", default=[], help="a string that is only reported (repeatable)")
    p.add_argument("--require-needles", action="store_true", help="fail if --needles-env names an empty variable")
    args = parser.parse_args()
    try:
        if args.command == "package-windows":
            files, _ = package_windows(args.source, args.archive)
            print(f"windows: zipped {files} files into {args.archive} ({args.archive.stat().st_size / 2**20:.1f} MB)")
        elif args.command == "windows":
            check_windows_zip(args.zip)
        elif args.command == "apk":
            check_apk(args.apk, args.version, args.build_tools)
        elif args.command == "ipa":
            check_ipa(args.ipa, args.version)
        elif args.command == "private":
            fatal = list(args.needle)
            if args.needles_env:
                secret = [s.strip() for s in re.split(r"[,\n]", os.environ.get(args.needles_env, "")) if s.strip()]
                if not secret:
                    message = f"{args.needles_env} is empty: the files were not checked for private strings"
                    if args.require_needles:
                        raise CheckError(message)
                    print(f"private: WARNING {message}")
                fatal = secret + fatal
            check_private(args.files, fatal, args.warn)
        return 0
    except (CheckError, OSError, zipfile.BadZipFile) as error:
        prefix = "::error::" if "GITHUB_ACTIONS" in os.environ else "error: "
        print(prefix + str(error).replace("\n", "\n  "), file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
