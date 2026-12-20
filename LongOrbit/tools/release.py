#!/usr/bin/env python3
"""Release the version in LongOrbit/VERSION.

    python LongOrbit/tools/release.py              check here, then tag: GitHub builds and publishes
    python LongOrbit/tools/release.py --dry-run    check here, then a GitHub build of main that publishes nothing
    python LongOrbit/tools/release.py --local      the old way: build, check and publish everything from this PC

Default (GitHub builds), in order, stopping at the first failure:

  1. Preflight: clean git tree on main, pushed to GitHub, tag and release not taken, changelog entry present.
  2. The checks that need this PC's graphics card: verify.ps1 -NoSetup (rules tests, art check, a
     Windows build and every scripted run of it). --skip-local-checks leaves them out.
  3. Tags the commit v<VERSION> and pushes the tag. That starts .github/workflows/release.yml, which
     builds Windows, Android and iOS at the same time on GitHub's machines, checks every file and
     publishes one pre-release, then refreshes the iOS source feed on main.
  4. Follows the run (gh run watch) and prints the release URL. --no-watch stops after the push.

--local (for emergencies, e.g. when GitHub's builders are down), in order:

  1. Preflight as above (and pushes main).
  2. Windows: rules tests, build from the committed scene, every scripted run (verify.ps1).
     Packages the build as a zip, then runs the packaged copy as a downloader would.
  3. Android: IL2CPP ARM64 APK; checks its version and signature; clears the build cache.
  4. iOS: exports the Xcode project, uploads it to the `ios-export` release, runs the
     "iOS unsigned IPA" workflow on a GitHub-hosted Mac and downloads the .ipa.
  5. Refuses to continue if the local Windows user name appears inside any file to be published.
  6. Publishes a GitHub pre-release (draft, upload, publish) and re-downloads every file
     anonymously to confirm the checksums.

  All three builds come from the same commit: nothing is committed while it runs, and changes Unity
  makes to tracked files while switching platforms are discarded at the end.

It works with the screen off or the session locked. It never accepts licences or approves prompts.
"""
from __future__ import annotations

import argparse
import calendar
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import time
import urllib.request
import zipfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import artifact_checks  # noqa: E402  (next to this script)
import release_notes as notes_lib  # noqa: E402
import source_feed  # noqa: E402
from artifact_checks import CheckError  # noqa: E402
from release_notes import NotesError  # noqa: E402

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
WORKFLOW = "release.yml"
MIN_FREE_GB = {"windows": 2.0, "android": 8.0, "ios": 4.0}


class ReleaseError(Exception):
    pass


FAILURES = (ReleaseError, CheckError, NotesError)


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

def check_version(version: str) -> None:
    if not re.fullmatch(r"\d+\.\d{1,2}\.\d{1,2}", version):
        raise ReleaseError(f"VERSION must look like 1.2.3, got '{version}'")


def preflight(version: str, tag: str, dry_run: bool) -> str:
    check_version(version)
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
    return notes_lib.changelog_section(version)


def local_verify() -> None:
    """verify.ps1 -NoSetup: rules tests, art check, Windows build from the committed scene, every scripted run."""
    need_disk("windows")
    log("windows: rules tests, build and scripted runs")
    result = run(["pwsh", "-NoProfile", "-File", APP_ROOT / "verify.ps1", "-NoSetup"], timeout=45 * 60, check=False)
    for line in result.stdout.splitlines():
        if line.strip().startswith(("Full:", "Save:", "Load:", "Recover:", "Passed!", "FAIL", "ALL CHECKS", "FAILED")):
            log("  " + line.strip()[:200])
    if result.returncode != 0 or "ALL CHECKS PASSED" not in result.stdout:
        raise ReleaseError("Windows verification failed:\n" + result.stdout[-2500:])


def build_windows(version: str, name: str) -> Path:
    local_verify()
    source = BUILD / "Windows"
    archive = OUT / f"{APP}-{version}-win-x64.zip"
    files, scrubbed = artifact_checks.package_windows(source, archive, transform=lambda data: scrub(data, name))
    log(f"windows: zipped {files} files, scrubbed {scrubbed} account-name occurrences, {archive.stat().st_size / 2**20:.1f} MB")
    artifact_checks.check_windows_zip(archive, log)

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
    return archive


def build_android(version: str) -> Path:
    need_disk("android")
    unity("Android", "ReleaseAndroid", LOGS / "build-android.log", 60)
    built = BUILD / "Android" / f"{APP}.apk"
    if not built.exists():
        raise ReleaseError("Android build reported success but produced no APK")
    apk = OUT / f"{APP}-{version}-android-debug.apk"
    shutil.copyfile(built, apk)

    tools = ANDROID_TOOLS / "SDK" / "build-tools"
    build_tools = sorted(p for p in tools.iterdir() if p.is_dir())[-1]
    env = unity_env()
    env["JAVA_HOME"] = str(ANDROID_TOOLS / "OpenJDK")
    artifact_checks.check_apk(apk, version, build_tools, env=env, log=log)

    # The native build cache is several GB and fully regenerable.
    shutil.rmtree(PROJECT / "Library" / "Bee" / "Android", ignore_errors=True)
    return apk


def build_ios(version: str, name: str, sha: str) -> Path:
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
    started = time.time()
    gh("workflow", "run", "ios-unsigned.yml", "--repo", REPO, "-f", "export_tag=ios-export")
    run_id = find_run("ios-unsigned.yml", started)
    log(f"ios: cloud build {run_id} started")
    deadline = time.time() + 60 * 60
    while True:
        state = json.loads(gh("run", "view", str(run_id), "--repo", REPO, "--json", "status,conclusion"))
        if state["status"] == "completed":
            break
        if time.time() > deadline:
            raise ReleaseError(f"iOS cloud build {run_id} did not finish within an hour")
        time.sleep(30)
    if state["conclusion"] != "success":
        raise ReleaseError(f"iOS cloud build {run_id} ended with '{state['conclusion']}': https://github.com/{REPO}/actions/runs/{run_id}")

    download = BUILD / "iOS" / "ipa"
    shutil.rmtree(download, ignore_errors=True)
    gh("run", "download", str(run_id), "--repo", REPO, "--name", "LongOrbit-unsigned-ipa", "--dir", str(download))
    ipa = OUT / f"{APP}-{version}-ios-unsigned.ipa"
    shutil.copyfile(download / "LongOrbit-unsigned.ipa", ipa)
    artifact_checks.check_ipa(ipa, version, log)

    shutil.rmtree(export, ignore_errors=True)
    bundle.unlink(missing_ok=True)
    return ipa


def find_run(workflow: str, started: float, *, head_sha: str | None = None, branch: str | None = None,
             event: str | None = None) -> int:
    """The id of the run of a workflow that was started at (or just after) `started`."""
    for _ in range(40):
        time.sleep(6)
        runs = json.loads(gh("run", "list", "--repo", REPO, "--workflow", workflow, "--limit", "10",
                             "--json", "databaseId,createdAt,status,headSha,headBranch,event"))
        fresh = [r for r in runs
                 if calendar.timegm(time.strptime(r["createdAt"], "%Y-%m-%dT%H:%M:%SZ")) >= started - 90
                 and (head_sha is None or r["headSha"] == head_sha)
                 and (branch is None or r["headBranch"] == branch)
                 and (event is None or r["event"] == event)]
        if fresh:
            return fresh[0]["databaseId"]
    raise ReleaseError(f"could not find the {workflow} run that was just started")


def release_notes(version: str, sha: str, assets: list[Path], skipped_ios: bool) -> str:
    return notes_lib.release_notes(version, sha, [a.name for a in assets], skipped_ios)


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


# --------------------------------------------------------------------------- GitHub builds (default)

def discard_unity_edits() -> None:
    """Unity rewrites some tracked settings while building. Those edits are build noise, not source
    changes; only called when the tree was verified clean beforehand, so no work is lost."""
    changed = git("status", "--porcelain", check=False)
    if changed:
        log("discarding Unity's edits to tracked files:")
        for line in changed.splitlines()[:8]:
            log("  " + line)
        git("checkout", "--", ".", check=False)


def preflight_ci(version: str, tag: str, dry_run: bool) -> str:
    check_version(version)
    if git("status", "--porcelain"):
        raise ReleaseError("the working tree has uncommitted changes; commit or discard them first")
    if git("rev-parse", "--abbrev-ref", "HEAD") != "main":
        raise ReleaseError("releases are cut from main")
    notes = changelog_section(version)
    git("fetch", "--quiet", "origin", "main")
    sha = git("rev-parse", "HEAD")
    if git("rev-parse", "origin/main") != sha:
        raise ReleaseError("main is not the same as origin/main: push (or pull) first, so GitHub builds exactly this commit")
    if not dry_run:
        if git("rev-parse", "--quiet", "--verify", f"refs/tags/{tag}", check=False):
            raise ReleaseError(f"tag {tag} already exists here; bump VERSION (or delete the tag if no release was made from it)")
        if git("ls-remote", "--tags", "origin", f"refs/tags/{tag}"):
            raise ReleaseError(f"tag {tag} already exists on GitHub")
        if gh("release", "view", tag, "--repo", REPO, "--json", "tagName", check=False):
            raise ReleaseError(f"release {tag} already exists")
    log(f"preflight ok: {tag} at {sha[:7]}, pushed, changelog entry {len(notes)} chars")
    return sha


def watch(run_id: int) -> bool:
    log(f"following https://github.com/{REPO}/actions/runs/{run_id} (Ctrl+C stops following; the run carries on)")
    result = run(["gh", "run", "watch", str(run_id), "--repo", REPO, "--exit-status", "--interval", "60"],
                 cwd=REPO_ROOT, check=False, capture=False, timeout=4 * 3600)
    return result.returncode == 0


def release_ci(args, version: str, tag: str) -> int:
    started = time.time()
    sha = preflight_ci(version, tag, args.dry_run)
    if args.skip_local_checks:
        log("WARNING: skipping verify.ps1; only GitHub's checks (no scripted runs of the game) will run")
    else:
        try:
            local_verify()
        finally:
            discard_unity_edits()
        if git("rev-parse", "HEAD") != sha:
            raise ReleaseError("HEAD moved during the local checks")

    if args.dry_run:
        dispatched = time.time()
        gh("workflow", "run", WORKFLOW, "--repo", REPO, "--ref", "main", "-f", "dry_run=true")
        run_id = find_run(WORKFLOW, dispatched, head_sha=sha, event="workflow_dispatch")
        log(f"dry run started on main: https://github.com/{REPO}/actions/runs/{run_id}")
        if args.no_watch:
            return 0
        ok = watch(run_id)
        log(("dry run passed: every build and check succeeded, nothing was published" if ok else "dry run FAILED")
            + f" ({(time.time() - started) / 60:.0f} minutes)")
        return 0 if ok else 1

    pushed = time.time()
    git("tag", tag, sha)
    git("push", "origin", f"refs/tags/{tag}")
    log(f"tag {tag} pushed: GitHub is building Windows, Android and iOS")
    run_id = find_run(WORKFLOW, pushed, head_sha=sha, branch=tag, event="push")
    log(f"release run: https://github.com/{REPO}/actions/runs/{run_id}")
    if args.no_watch:
        return 0
    succeeded = watch(run_id)
    published = gh("release", "view", tag, "--repo", REPO, "--json", "isDraft", "--jq", ".isDraft", check=False) == "false"
    if not succeeded and not published:
        log(f"FAILED: the release run did not succeed; see https://github.com/{REPO}/actions/runs/{run_id}. "
            "Fix the cause, then re-run the failed jobs from that page (the tag stays).")
        return 1
    if not succeeded:
        log(f"WARNING: {tag} is published, but a later step of the run failed (see "
            f"https://github.com/{REPO}/actions/runs/{run_id}); check the public downloads and the source feed")
    url = gh("release", "view", tag, "--repo", REPO, "--json", "url", "--jq", ".url", check=False)
    log(f"published {url or f'https://github.com/{REPO}/releases/tag/{tag}'}")
    # The workflow commits the refreshed source feed to main: bring it in.
    git("pull", "--ff-only", "--quiet", "origin", "main", check=False)
    if git("rev-parse", "HEAD") != sha:
        log("pulled the source feed commit from main")
    log(f"done in {(time.time() - started) / 60:.0f} minutes")
    return 0 if succeeded else 1


# --------------------------------------------------------------------------- local builds (--local)

def release_local(args, version: str, tag: str) -> int:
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

        def stage(file_name: str, build) -> Path:
            existing = OUT / file_name
            if resuming and existing.exists():
                log(f"resume: reusing {file_name} built earlier from this commit")
                return existing
            return build()

        assets = [stage(f"{APP}-{version}-win-x64.zip", lambda: build_windows(version, name))]
        if not args.skip_android:
            assets.append(stage(f"{APP}-{version}-android-debug.apk", lambda: build_android(version)))
        if not args.skip_ios:
            assets.append(stage(f"{APP}-{version}-ios-unsigned.ipa", lambda: build_ios(version, name, sha)))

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
    finally:
        # Unity rewrites some tracked settings while switching platforms. Those edits are build
        # noise, not source changes, so the tree is returned to the released commit. This only
        # happens when the tree was verified clean at the start: uncommitted work is never touched.
        if tree_was_clean:
            discard_unity_edits()


def main() -> int:
    parser = argparse.ArgumentParser(description="Release Long Orbit: check here, then build and publish on GitHub "
                                                 "(or everything on this PC with --local).")
    parser.add_argument("--dry-run", action="store_true",
                        help="build and check, but publish nothing (default mode: a GitHub build of main; --local: on this PC)")
    parser.add_argument("--local", action="store_true", help="build all three platforms on this PC and publish from here (the old way)")
    parser.add_argument("--no-watch", action="store_true", help="default mode: stop once the GitHub run has started")
    parser.add_argument("--skip-local-checks", action="store_true",
                        help="default mode: do not run verify.ps1 here first (no scripted runs of the game at all)")
    parser.add_argument("--skip-ios", action="store_true", help="--local only: leave out the iOS build")
    parser.add_argument("--skip-android", action="store_true", help="--local only: leave out the Android build")
    parser.add_argument("--resume", action="store_true", help="--local only: reuse artifacts already built for this commit by an interrupted run")
    args = parser.parse_args()
    if not args.local and (args.skip_ios or args.skip_android or args.resume):
        parser.error("--skip-ios, --skip-android and --resume only apply to --local; GitHub always builds all three")
    if args.local and (args.no_watch or args.skip_local_checks):
        parser.error("--no-watch and --skip-local-checks do not apply to --local")

    version = (APP_ROOT / "VERSION").read_text(encoding="utf-8").strip()
    tag = f"v{version}"
    try:
        return release_local(args, version, tag) if args.local else release_ci(args, version, tag)
    except FAILURES as error:
        log("FAILED: " + str(error))
        return 1


if __name__ == "__main__":
    sys.exit(main())
