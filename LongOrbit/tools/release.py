#!/usr/bin/env python3
"""Build, check and publish one Long Orbit release.

    python LongOrbit/tools/release.py              full release of the version in LongOrbit/VERSION
    python LongOrbit/tools/release.py --dry-run    build and check everything, publish nothing
    python LongOrbit/tools/release.py --skip-ios   Windows and Android only
    python LongOrbit/tools/release.py --no-ccache  iOS cloud build without its compiler cache

What it does, in order, stopping at the first failure:

  1. Preflight: clean git tree on main, tag not taken, changelog entry present, enough disk.
  2. Windows: rules tests, build from the committed scene, every scripted run (verify.ps1).
     Packages the build as a zip, then runs the packaged copy as a downloader would.
  3. iOS export: exports the Xcode project, uploads it to the `ios-export` release, deletes the
     local copy and starts the "iOS unsigned IPA" workflow on a GitHub-hosted Mac, without
     waiting for it.
  4. Android: IL2CPP ARM64 APK; checks its version and signature; clears the build cache. The Mac
     builds the iOS app (or waits for a free runner) meanwhile: Unity can only make one build at
     a time here, so the export has to come first.
  5. iOS: waits for the cloud build, downloads the .ipa and checks it.
  6. Refuses to continue if the local Windows user name appears inside any file to be published.
  7. Publishes a GitHub pre-release (draft, upload, publish) and re-downloads every file
     anonymously to confirm the checksums.

Each package is written to Build/release/unchecked/ and moved into Build/release/ only once
every check on it has passed. With --resume, packages already in Build/release/ from this commit
are reused, and so is a cloud build started for it that is still running or has succeeded
(recorded in Build/release/ios-run.json). If the export was uploaded but no run was seen, --resume
finds the run by its request id, or starts one from the uploaded export without exporting again.

All three builds come from the same commit: nothing is committed while it runs, and changes Unity
makes to tracked files while switching platforms are discarded at the end.

It works with the screen off or the session locked. It never accepts licences or approves prompts.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import plistlib
import re
import secrets
import shutil
import subprocess
import sys
import time
import urllib.request
import zipfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import source_feed  # noqa: E402  (next to this script)

APP_ROOT = Path(__file__).resolve().parent.parent
REPO_ROOT = APP_ROOT.parent
PROJECT = APP_ROOT / "Client.Unity"
BUILD = APP_ROOT / "Build"
LOGS = APP_ROOT / "Logs"
OUT = BUILD / "release"
UNITY = Path(r"C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe")
ANDROID_TOOLS = UNITY.parent / "Data" / "PlaybackEngines" / "AndroidPlayer"
REPO = "wacns/long-orbit"
APP = "LongOrbit"
DONT_SHIP = "LongOrbit_BackUpThisFolder_ButDontShipItWithYourGame"
MIN_FREE_GB = {"windows": 2.0, "android": 8.0, "ios": 4.0}
IOS_WORKFLOW = "ios-unsigned.yml"
IOS_RUN_RECORD = "ios-run.json"  # in OUT: the cloud build started for this commit
IOS_WAIT_MINUTES = 90  # from the dispatch: time queued for a Mac plus the job's own 60-minute limit
IOS_GRACE_MINUTES = 30  # at least this long from when the wait starts, e.g. on --resume
IOS_CCACHE_FALLBACK_STEP = "Upload the failed ccache build log"  # step name in ios-unsigned.yml
# Package size limits in MB (v0.27.0 art budget): above the first a warning, above the second the release fails.
SIZE_LIMITS_MB = {"apk": (45.0, 50.0), "ipa": (55.0, 60.0)}
# The Windows zip may grow by at most this much over v0.26.0's (LongOrbit-0.26.0-win-x64.zip, 40,274,166 bytes).
WIN_ZIP_BASELINE_BYTES = 40_274_166
WIN_ZIP_GROWTH_MB = 30.0


class ReleaseError(Exception):
    pass


def log(message: str) -> None:
    print(f"[release {time.strftime('%H:%M:%S')}] {message}", flush=True)


def run(cmd, *, cwd=None, env=None, timeout=None, check=True, capture=True) -> subprocess.CompletedProcess:
    result = subprocess.run([str(c) for c in cmd], cwd=cwd, env=env, timeout=timeout,
                            capture_output=capture, text=True, encoding="utf-8", errors="replace")
    if check and result.returncode != 0:
        tail = ((result.stdout or "") + (result.stderr or ""))[-1500:]
        raise ReleaseError(f"command failed ({result.returncode}): {' '.join(str(c) for c in cmd[:4])} ...\n{tail}")
    return result


def git(*args: str, check=True) -> str:
    return run(["git", *args], cwd=REPO_ROOT, check=check).stdout.strip()


def gh(*args: str, check=True, timeout=1800) -> str:
    return run(["gh", *args], cwd=REPO_ROOT, check=check, timeout=timeout).stdout.strip()


def free_gb() -> float:
    return shutil.disk_usage(str(APP_ROOT)).free / 2**30


def need_disk(stage: str) -> None:
    free = free_gb()
    wanted = MIN_FREE_GB[stage]
    log(f"disk: {free:.1f} GB free ({stage} needs {wanted:.0f})")
    if free < wanted:
        raise ReleaseError(f"only {free:.1f} GB free on the drive; the {stage} build needs about {wanted:.0f} GB")


def unchecked(file_name: str) -> Path:
    """Where a stage writes a file before its checks pass. A file left there by a failed check is
    never picked up by --resume, which only reuses files in OUT itself."""
    path = OUT / "unchecked" / file_name
    path.parent.mkdir(parents=True, exist_ok=True)
    path.unlink(missing_ok=True)
    return path


def accept(path: Path) -> Path:
    """Moves a file that has passed every check from the staging folder into OUT."""
    final = OUT / path.name
    os.replace(path, final)
    return final


def check_size(kind: str, path: Path) -> None:
    """Fails the release if a package is over its hard size limit; warns above the target."""
    mb = path.stat().st_size / 2**20
    if kind == "zip":
        limit = WIN_ZIP_BASELINE_BYTES / 2**20 + WIN_ZIP_GROWTH_MB
        if mb > limit:
            raise ReleaseError(f"{path.name} is {mb:.1f} MB, over the limit of {limit:.1f} MB (v0.26.0 + {WIN_ZIP_GROWTH_MB:.0f} MB)")
        log(f"size: {path.name} {mb:.1f} MB (limit {limit:.1f} MB)")
        return
    target, limit = SIZE_LIMITS_MB[kind]
    if mb > limit:
        raise ReleaseError(f"{path.name} is {mb:.1f} MB, over the limit of {limit:.0f} MB")
    if mb > target:
        log(f"size: WARNING {path.name} is {mb:.1f} MB, over the {target:.0f} MB target (limit {limit:.0f} MB)")
    else:
        log(f"size: {path.name} {mb:.1f} MB (target {target:.0f} MB, limit {limit:.0f} MB)")


# --------------------------------------------------------------------------- private-name scrubbing

def private_name() -> str:
    """The local Windows account name. Unity embeds build paths containing it in some binaries."""
    name = os.environ.get("USERNAME", "")
    if len(name) < 3:
        raise ReleaseError("USERNAME is not set; cannot check artifacts for the local account name")
    return name


def needles(name: str) -> list[bytes]:
    return [name.encode("ascii", "ignore"), name.encode("utf-16-le")]


def scrub(data: bytes, name: str) -> tuple[bytes, int]:
    """Replaces the account name with a same-length placeholder so offsets in binaries stay valid."""
    placeholder = ("builduser" * 8)[: len(name)]
    count = 0
    for needle, replacement in ((name.encode("ascii", "ignore"), placeholder.encode("ascii")),
                                (name.encode("utf-16-le"), placeholder.encode("utf-16-le"))):
        found = data.count(needle)
        if found:
            data = data.replace(needle, replacement)
            count += found
    return data, count


def contains_name(data: bytes, name: str) -> bool:
    return any(n in data for n in needles(name))


def assert_clean(path: Path, name: str) -> None:
    """Fails if the account name appears in a file, looking inside zip-style archives too."""
    hits = []
    if zipfile.is_zipfile(path):
        with zipfile.ZipFile(path) as archive:
            for entry in archive.namelist():
                if contains_name(archive.read(entry), name):
                    hits.append(entry)
    elif contains_name(path.read_bytes(), name):
        hits.append(path.name)
    if hits:
        raise ReleaseError(f"{path.name} contains the local account name in: {hits[:5]}")


# --------------------------------------------------------------------------- unity

def unity_env() -> dict:
    """Unity's bundled Java cannot create its socket file under a virtualised AppData temp folder
    (the case when this script is started from a packaged desktop app), so point TEMP elsewhere."""
    env = dict(os.environ)
    tmp = LOGS / "tmp"
    tmp.mkdir(parents=True, exist_ok=True)
    env["TEMP"] = env["TMP"] = str(tmp)
    return env


def unity(target: str, method: str, logfile: Path, timeout_min: int) -> None:
    log(f"unity: {method} for {target}")
    logfile.parent.mkdir(parents=True, exist_ok=True)
    result = run([UNITY, "-batchmode", "-quit", "-projectPath", PROJECT, "-buildTarget", target,
                  "-executeMethod", f"LongOrbit.EditorTools.LongOrbitBuild.{method}", "-logFile", logfile],
                 env=unity_env(), timeout=timeout_min * 60, check=False)
    text = logfile.read_text(encoding="utf-8", errors="replace") if logfile.exists() else ""
    for line in sorted({l.strip() for l in text.splitlines() if "[LongOrbit]" in l or "error CS" in l})[:12]:
        log("  " + line[:200])
    if result.returncode != 0:
        raise ReleaseError(f"Unity {method} failed with exit code {result.returncode}; see {logfile}")


# --------------------------------------------------------------------------- stages

def preflight(version: str, tag: str, dry_run: bool) -> str:
    if not re.fullmatch(r"\d+\.\d{1,2}\.\d{1,2}", version):
        raise ReleaseError(f"VERSION must look like 1.2.3, got '{version}'")
    if git("status", "--porcelain"):
        raise ReleaseError("the working tree has uncommitted changes; commit or discard them first")
    if git("rev-parse", "--abbrev-ref", "HEAD") != "main":
        raise ReleaseError("releases are cut from main")
    notes = changelog_section(version)
    git("push", "origin", "main")
    sha = git("rev-parse", "HEAD")
    if not dry_run and gh("release", "view", tag, "--repo", REPO, "--json", "tagName", check=False):
        raise ReleaseError(f"release {tag} already exists")
    log(f"preflight ok: {tag} at {sha[:7]}, changelog entry {len(notes)} chars")
    return sha


def changelog_section(version: str) -> str:
    text = (REPO_ROOT / "CHANGELOG.md").read_text(encoding="utf-8")
    match = re.search(rf"^## v{re.escape(version)}\b.*?\n(.*?)(?=^## v|\Z)", text, re.S | re.M)
    if not match or not match.group(1).strip():
        raise ReleaseError(f"CHANGELOG.md has no entry for v{version}")
    return match.group(1).strip()


def build_windows(version: str, name: str) -> Path:
    need_disk("windows")
    log("windows: rules tests, build and scripted runs")
    result = run(["pwsh", "-NoProfile", "-File", APP_ROOT / "verify.ps1", "-NoSetup"], timeout=45 * 60, check=False)
    for line in result.stdout.splitlines():
        if line.strip().startswith(("Full:", "Save:", "Load:", "Recover:", "Passed!", "FAIL", "ALL CHECKS", "FAILED")):
            log("  " + line.strip()[:200])
    if result.returncode != 0 or "ALL CHECKS PASSED" not in result.stdout:
        raise ReleaseError("Windows verification failed:\n" + result.stdout[-2500:])

    source = BUILD / "Windows"
    archive = unchecked(f"{APP}-{version}-win-x64.zip")
    files = scrubbed = 0
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as z:
        for folder, dirs, names in os.walk(source):
            if DONT_SHIP in dirs:
                dirs.remove(DONT_SHIP)
            for file_name in names:
                path = Path(folder) / file_name
                data, count = scrub(path.read_bytes(), name)
                scrubbed += count
                z.writestr(f"{APP}/" + path.relative_to(source).as_posix(), data)
                files += 1
    log(f"windows: zipped {files} files, scrubbed {scrubbed} account-name occurrences, {archive.stat().st_size / 2**20:.1f} MB")
    check_size("zip", archive)

    # Run the packaged copy exactly as someone who downloads it would get it.
    test = LOGS / "pkgtest"
    shutil.rmtree(test, ignore_errors=True)
    with zipfile.ZipFile(archive) as z:
        z.extractall(test / "x")
    exe = test / "x" / APP / f"{APP}.exe"
    run([exe, "-smoke-save", test / "run", "-screen-width", "540", "-screen-height", "960", "-screen-fullscreen", "0",
         "-logFile", test / "player.log"], timeout=300, check=False)
    result_file = test / "run" / "result_save.json"
    if not result_file.exists() or not json.loads(result_file.read_text(encoding="utf-8")).get("passed"):
        raise ReleaseError("the packaged Windows copy failed its scripted run")
    log("windows: packaged copy passes its scripted run")
    shutil.rmtree(test, ignore_errors=True)
    return accept(archive)


def build_android(version: str) -> Path:
    need_disk("android")
    unity("Android", "ReleaseAndroid", LOGS / "build-android.log", 60)
    built = BUILD / "Android" / f"{APP}.apk"
    if not built.exists():
        raise ReleaseError("Android build reported success but produced no APK")
    apk = unchecked(f"{APP}-{version}-android-debug.apk")
    shutil.copyfile(built, apk)

    tools = ANDROID_TOOLS / "SDK" / "build-tools"
    build_tools = sorted(p for p in tools.iterdir() if p.is_dir())[-1]
    badging = run([build_tools / "aapt2.exe", "dump", "badging", apk]).stdout
    major, minor, patch = (int(x) for x in version.split("."))
    code = major * 10000 + minor * 100 + patch
    if f"versionName='{version}'" not in badging or f"versionCode='{code}'" not in badging:
        raise ReleaseError(f"APK version does not match {version} ({code}): {badging.splitlines()[0][:200]}")
    if "native-code: 'arm64-v8a'" not in badging:
        raise ReleaseError("APK is not an arm64-v8a build")
    env = unity_env()
    env["JAVA_HOME"] = str(ANDROID_TOOLS / "OpenJDK")
    verify = run([build_tools / "apksigner.bat", "verify", "--verbose", apk], env=env, check=False)
    if "Verifies" not in verify.stdout:
        raise ReleaseError("APK signature does not verify:\n" + (verify.stdout + verify.stderr)[-600:])
    log(f"android: {apk.name} {apk.stat().st_size / 2**20:.1f} MB, version {version} ({code}), signature verifies")
    check_size("apk", apk)
    apk = accept(apk)

    # The native build cache is several GB and fully regenerable.
    shutil.rmtree(PROJECT / "Library" / "Bee" / "Android", ignore_errors=True)
    return apk


def ios_run_url(run_id: int) -> str:
    return f"https://github.com/{REPO}/actions/runs/{run_id}"


IOS_ACTIONS_URL = f"https://github.com/{REPO}/actions/workflows/{IOS_WORKFLOW}"


def ios_run_state(run_id: int) -> dict | None:
    """The run's status and conclusion, or None only when GitHub answers that the run does not
    exist. Any other failure (network, login, rate limit) is retried, then raised: the run stays
    recorded, so a later --resume can still use it."""
    problem = ""
    for attempt in range(4):
        if attempt:
            time.sleep(15)
        try:
            result = run(["gh", "run", "view", str(run_id), "--repo", REPO, "--json", "status,conclusion"],
                         cwd=REPO_ROOT, check=False, timeout=120)
        except subprocess.TimeoutExpired:
            problem = "gh did not answer within 2 minutes"
            continue
        output = ((result.stdout or "") + (result.stderr or "")).strip()
        if result.returncode == 0:
            try:
                state = json.loads(result.stdout)
                if isinstance(state, dict) and state.get("status"):
                    return state
            except ValueError:
                pass
            problem = "unreadable reply: " + output[-200:]
        elif "HTTP 404" in output:
            return None
        else:
            problem = output[-300:]
    raise ReleaseError(f"could not get the state of iOS cloud build {run_id}: {problem}\n"
                       f"It is still recorded, so --resume can use it once GitHub answers: {ios_run_url(run_id)}")


def load_ios_record() -> dict | None:
    try:
        record = json.loads((OUT / IOS_RUN_RECORD).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None
    if not isinstance(record, dict) or not isinstance(record.get("request"), str):
        return None
    return record


def save_ios_record(record: dict) -> None:
    (OUT / IOS_RUN_RECORD).write_text(json.dumps(record) + "\n", encoding="utf-8")


def find_ios_run(request: str) -> int | None:
    """The run started with this request id. The workflow puts it in the run's title."""
    runs = json.loads(gh("run", "list", "--repo", REPO, "--workflow", IOS_WORKFLOW, "--limit", "20",
                         "--json", "databaseId,displayTitle", timeout=120))
    ids = [r["databaseId"] for r in runs if f"({request})" in (r.get("displayTitle") or "")]
    return max(ids) if ids else None


def dispatch_ios_build(record: dict, ccache: bool) -> dict:
    """Starts the workflow for the export already uploaded and returns {"run_id", "dispatched"}.

    The record is saved at each step, so --resume knows whether the run was started and can find
    it by its request id even when this function did not get as far as seeing it.
    """
    args = ["workflow", "run", IOS_WORKFLOW, "--repo", REPO, "-f", "export_tag=ios-export",
            "-f", f"request_id={record['request']}"]
    if not ccache:
        args += ["-f", "ccache=false"]
    gh(*args)
    record["dispatched"] = time.time()
    save_ios_record(record)
    for _ in range(30):
        time.sleep(6)
        try:
            run_id = find_ios_run(record["request"])
        except (ReleaseError, ValueError, subprocess.TimeoutExpired):
            continue
        if run_id:
            record["run_id"] = run_id
            save_ios_record(record)
            log(f"ios: cloud build {run_id} started{'' if ccache else ' (compiler cache off)'}")
            return {"run_id": run_id, "dispatched": record["dispatched"]}
    raise ReleaseError(f"could not find the iOS workflow run started as '{record['request']}'; check {IOS_ACTIONS_URL}\n"
                       "The upload is recorded: --resume uses that run if it shows up, or starts one without exporting again.")


def resumable_ios_run(ccache: bool) -> dict | None:
    """The cloud build recorded for this commit, if it is still running or has succeeded. When the
    export was uploaded but no run was seen, finds the run by its request id or starts one."""
    record = load_ios_record()
    if record is None:
        return None
    run_id = record.get("run_id")
    if run_id is None:
        run_id = find_ios_run(record["request"])
        if run_id is None:
            log("resume: the iOS export from this commit is already uploaded; starting its cloud build without exporting again")
            return dispatch_ios_build(record, ccache)
        log(f"resume: found iOS cloud build {run_id}, started for this commit")
        record["run_id"] = run_id
        record.setdefault("dispatched", record.get("uploaded", time.time()))
        save_ios_record(record)
    run_id = int(run_id)
    found = {"run_id": run_id, "dispatched": float(record.get("dispatched") or record.get("uploaded") or time.time())}
    state = ios_run_state(run_id)
    if state is None:
        log(f"resume: iOS cloud build {run_id} no longer exists; starting a new one")
        return None
    if not ccache and not (state["status"] == "completed" and state["conclusion"] != "success"):
        log(f"resume: --no-ccache does not apply to cloud build {run_id}, which was already started; "
            f"cancel it (gh run cancel {run_id} --repo {REPO}) and resume to build without the cache")
    if state["status"] != "completed":
        log(f"resume: iOS cloud build {run_id} is {state['status']}; using it instead of exporting again")
        return found
    if state["conclusion"] == "success":
        log(f"resume: iOS cloud build {run_id} already succeeded; using its .ipa")
        return found
    log(f"resume: iOS cloud build {run_id} ended with '{state['conclusion']}'; starting a new one")
    return None


def start_ios(name: str, resuming: bool, ccache: bool) -> dict:
    """Exports the Xcode project, uploads it and starts the cloud build without waiting for it.

    Returns {"run_id", "dispatched"} for finish_ios. The upload and the run are recorded in OUT so
    that --resume can use a cloud build that is still running, or already done, or start one from
    the uploaded export, instead of exporting again.
    """
    if resuming:
        run = resumable_ios_run(ccache)
        if run:
            return run
    (OUT / IOS_RUN_RECORD).unlink(missing_ok=True)

    need_disk("ios")
    unity("iOS", "ReleaseIOS", LOGS / "build-ios.log", 45)
    export = BUILD / "iOS" / "Xcode"
    if not (export / "Unity-iPhone.xcodeproj").exists():
        raise ReleaseError("iOS export produced no Xcode project")

    scrubbed = 0
    for path in export.rglob("*"):
        if path.is_file():
            data = path.read_bytes()
            if contains_name(data, name):
                data, count = scrub(data, name)
                path.write_bytes(data)
                scrubbed += count
    bundle = BUILD / "iOS" / "LongOrbitXcode.zip"
    with zipfile.ZipFile(bundle, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as z:
        for path in export.rglob("*"):
            if path.is_file():
                z.write(path, path.relative_to(export).as_posix())
    assert_clean(bundle, name)
    log(f"ios: export zipped, scrubbed {scrubbed} account-name occurrences, {bundle.stat().st_size / 2**20:.0f} MB")

    gh("release", "upload", "ios-export", str(bundle), "--repo", REPO, "--clobber")
    record = {"request": f"release-{secrets.token_hex(4)}", "uploaded": time.time()}
    save_ios_record(record)
    # The cloud build works from the uploaded copy. Free the space now: the Android build needs it.
    shutil.rmtree(export, ignore_errors=True)
    bundle.unlink(missing_ok=True)
    log("ios: export uploaded, local copy deleted")

    return dispatch_ios_build(record, ccache)


def warn_if_ccache_fell_back(run_id: int) -> None:
    """The workflow builds a second time without ccache when the cached build fails, and the run
    still succeeds. Says so, since every release would then take a full build longer."""
    try:
        jobs = json.loads(gh("run", "view", str(run_id), "--repo", REPO, "--json", "jobs", timeout=120))["jobs"]
        steps = {step["name"]: step.get("conclusion") for job in jobs for step in job.get("steps", [])}
    except (ReleaseError, ValueError, KeyError, TypeError, subprocess.TimeoutExpired):
        log("ios: could not read the cloud build's steps to check how the compiler cache did")
        return
    if steps.get(IOS_CCACHE_FALLBACK_STEP) not in (None, "skipped"):
        log(f"ios: WARNING the build with the compiler cache failed on the Mac, so the app was built a second "
            f"time without it (log: the xcodebuild-ccache-log artifact of {ios_run_url(run_id)}). If this keeps "
            "happening, release with --no-ccache, or raise cache_version in .github/workflows/ios-unsigned.yml.")


def finish_ios(version: str, run: dict) -> Path:
    """Waits for the cloud build started by start_ios, then downloads and checks the .ipa."""
    run_id = run["run_id"]
    # A resumed run, or one still queued after a long Android build, gets at least another
    # IOS_GRACE_MINUTES rather than failing at its first check.
    deadline = max(run["dispatched"] + IOS_WAIT_MINUTES * 60, time.time() + IOS_GRACE_MINUTES * 60)
    reported = None
    while True:
        state = ios_run_state(run_id)
        if state is None:
            raise ReleaseError(f"iOS cloud build {run_id} no longer exists: {ios_run_url(run_id)}")
        if state["status"] != reported:
            reported = state["status"]
            log(f"ios: cloud build {run_id} is {reported}")
        if state["status"] == "completed":
            break
        if time.time() > deadline:
            raise ReleaseError(
                f"iOS cloud build {run_id} is still {state['status']} {(time.time() - run['dispatched']) / 60:.0f} minutes "
                f"after it was started: {ios_run_url(run_id)}\nIt is still recorded: --resume waits for it again. To give "
                f"up on it instead, cancel it (gh run cancel {run_id} --repo {REPO}); --resume then starts a new one.")
        time.sleep(30)
    if state["conclusion"] != "success":
        raise ReleaseError(f"iOS cloud build {run_id} ended with '{state['conclusion']}': {ios_run_url(run_id)}")
    warn_if_ccache_fell_back(run_id)

    download = BUILD / "iOS" / "ipa"
    shutil.rmtree(download, ignore_errors=True)
    gh("run", "download", str(run_id), "--repo", REPO, "--name", "LongOrbit-unsigned-ipa", "--dir", str(download))
    ipa = unchecked(f"{APP}-{version}-ios-unsigned.ipa")
    shutil.copyfile(download / "LongOrbit-unsigned.ipa", ipa)
    with zipfile.ZipFile(ipa) as z:
        info_name = next(n for n in z.namelist() if n.endswith(".app/Info.plist") and n.count("/") == 2)
        info = plistlib.loads(z.read(info_name))
        signed = [n for n in z.namelist() if "_CodeSignature" in n or "embedded.mobileprovision" in n]
    if info.get("CFBundleShortVersionString") != version:
        raise ReleaseError(f"IPA version is {info.get('CFBundleShortVersionString')}, expected {version}")
    log(f"ios: {ipa.name} {ipa.stat().st_size / 2**20:.1f} MB, version {version}, minimum iOS {info.get('MinimumOSVersion')}, "
        f"{'signed' if signed else 'unsigned'}")
    check_size("ipa", ipa)
    ipa = accept(ipa)
    (OUT / IOS_RUN_RECORD).unlink(missing_ok=True)
    return ipa


def release_notes(version: str, sha: str, assets: list[Path], skipped_ios: bool) -> str:
    rows = []
    for asset in assets:
        if asset.suffix == ".zip":
            rows.append(f"| `{asset.name}` | Windows 64-bit | Unzip and run `{APP}\\{APP}.exe`. |")
        elif asset.suffix == ".apk":
            rows.append(f"| `{asset.name}` | Android 8.0+ (ARM64) | Signed with the Android debug key: installs directly, not a store build. |")
        elif asset.suffix == ".ipa":
            rows.append(f"| `{asset.name}` | iOS 16+ (ARM64) | Ad-hoc signed, not for direct install: the tool you install it with (SideStore, LiveContainer, Sideloadly...) signs it with your own Apple ID. |")
    status = [
        "- **Windows** passes the project's automated checks, including a run of this exact packaged build.",
        "- **Android and iOS** are built and inspected automatically but **have not been run on a device**.",
        f"- All files were built from commit `{sha[:7]}`.",
        "- Progress is saved on the device only. There are no accounts, purchases or online features.",
    ]
    if skipped_ios:
        status.insert(2, "- No iOS build in this release.")
    return "\n".join([
        changelog_section(version), "",
        "## Downloads", "",
        "| File | Platform | Notes |", "|---|---|---|", *rows, "",
        "`SHA256SUMS.txt` lists the checksums.", "",
        f"iOS installers can follow every release through the source feed: `{source_feed.FEED_URL}`", "",
        "## Status", "", *status, "",
        f"See [CHANGELOG.md](https://github.com/{REPO}/blob/main/CHANGELOG.md) for earlier versions.", "",
    ])


def publish(tag: str, sha: str, notes: str, assets: list[Path]) -> None:
    sums = OUT / "SHA256SUMS.txt"
    lines = [f"{hashlib.sha256(a.read_bytes()).hexdigest()} *{a.name}" for a in assets]
    sums.write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
    notes_file = OUT / "notes.md"
    notes_file.write_text(notes, encoding="utf-8", newline="\n")

    gh("release", "create", tag, "--repo", REPO, "--target", sha, "--draft", "--prerelease", "--title", tag, "--notes-file", str(notes_file))
    gh("release", "upload", tag, *[str(a) for a in assets], str(sums), "--repo", REPO, "--clobber")
    gh("release", "edit", tag, "--repo", REPO, "--draft=false", "--prerelease", "--title", tag)
    log(f"published https://github.com/{REPO}/releases/tag/{tag}")

    for asset in assets:
        url = f"https://github.com/{REPO}/releases/download/{tag}/{asset.name}"
        with urllib.request.urlopen(url, timeout=300) as response:
            digest = hashlib.sha256(response.read()).hexdigest()
        if digest != hashlib.sha256(asset.read_bytes()).hexdigest():
            raise ReleaseError(f"downloaded {asset.name} does not match what was built")
    log("anonymous downloads match the published checksums")


def update_source_feed(tag: str) -> None:
    """Regenerates the iOS source feed from the published releases and commits it to main.

    Installers read the feed from the repository (raw URL), so it is pushed straight away. The
    release itself is already public by now: a failure here is reported but not fatal, and the
    feed can be refreshed by running source_feed.py --write and committing the result.
    """
    try:
        path = source_feed.write_feed()
        rel = path.relative_to(REPO_ROOT).as_posix()
        if not git("status", "--porcelain", "--", rel, check=False):
            log("source feed unchanged")
            return
        git("add", "--", rel)
        git("commit", "-m", f"Source feed: {tag}", "--", rel)
        git("push", "origin", "main")
        log("source feed updated: " + source_feed.FEED_URL)
    except (RuntimeError, ReleaseError, subprocess.CalledProcessError) as error:
        log("WARNING: the source feed was not updated: " + str(error))


def main() -> int:
    parser = argparse.ArgumentParser(description="Build, check and publish a Long Orbit release.")
    parser.add_argument("--dry-run", action="store_true", help="build and check, but publish nothing")
    parser.add_argument("--skip-ios", action="store_true", help="leave out the iOS build")
    parser.add_argument("--skip-android", action="store_true", help="leave out the Android build")
    parser.add_argument("--resume", action="store_true", help="reuse artifacts already built for this commit by an interrupted run")
    parser.add_argument("--no-ccache", action="store_true", help="build iOS on the Mac without the compiler cache")
    args = parser.parse_args()

    version = (APP_ROOT / "VERSION").read_text(encoding="utf-8").strip()
    tag = f"v{version}"
    name = private_name()
    started = time.time()
    tree_was_clean = False
    try:
        sha = preflight(version, tag, args.dry_run)
        tree_was_clean = True
        marker = OUT / "commit.txt"
        resuming = args.resume and marker.exists() and marker.read_text(encoding="utf-8").strip() == sha
        if not resuming:
            shutil.rmtree(OUT, ignore_errors=True)
            OUT.mkdir(parents=True)
            marker.write_text(sha + "\n", encoding="utf-8")

        def reuse(file_name: str) -> Path | None:
            existing = OUT / file_name
            if resuming and existing.exists():
                log(f"resume: reusing {file_name} built earlier from this commit")
                return existing
            return None

        def stage(file_name: str, build) -> Path:
            return reuse(file_name) or build()

        assets = [stage(f"{APP}-{version}-win-x64.zip", lambda: build_windows(version, name))]

        # The iOS export goes first so that the Mac compiles it while Unity builds Android here.
        ipa = ios_run = None
        if not args.skip_ios:
            ipa = reuse(f"{APP}-{version}-ios-unsigned.ipa")
            if ipa is None:
                ios_run = start_ios(name, resuming, ccache=not args.no_ccache)
        if not args.skip_android:
            try:
                assets.append(stage(f"{APP}-{version}-android-debug.apk", lambda: build_android(version)))
            except BaseException:
                # The cloud build is left to finish: a run with --resume picks it up.
                if ios_run:
                    log(f"ios: cloud build {ios_run['run_id']} keeps running ({ios_run_url(ios_run['run_id'])}); "
                        "run again with --resume to use it")
                raise
        if not args.skip_ios:
            assets.append(ipa or finish_ios(version, ios_run))

        for asset in assets:
            assert_clean(asset, name)
        log("no artifact contains the local account name")
        if git("rev-parse", "HEAD") != sha:
            raise ReleaseError("HEAD moved during the release; the builds are not from one commit")

        notes = release_notes(version, sha, assets, args.skip_ios)
        if args.dry_run:
            log("dry run: nothing published. Artifacts are in " + str(OUT))
        else:
            publish(tag, sha, notes, assets)
            if not args.skip_ios:
                update_source_feed(tag)
        log(f"done in {(time.time() - started) / 60:.0f} minutes")
        return 0
    except ReleaseError as error:
        log("FAILED: " + str(error))
        return 1
    finally:
        # Unity rewrites some tracked settings while switching platforms. Those edits are build
        # noise, not source changes, so the tree is returned to the released commit. This only
        # happens when the tree was verified clean at the start: uncommitted work is never touched.
        changed = git("status", "--porcelain", check=False) if tree_was_clean else ""
        if changed:
            log("discarding Unity's platform-switch edits to tracked files:")
            for line in changed.splitlines()[:8]:
                log("  " + line)
            git("checkout", "--", ".", check=False)


if __name__ == "__main__":
    sys.exit(main())
