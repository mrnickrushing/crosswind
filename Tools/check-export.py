#!/usr/bin/env python3
"""Checks a Crosswind iOS export before it is signed (Codemagic crosswind-testflight runs it). Refuses unless:
  * the zip's SHA-256 is the one in its stamp (ios-export.json, written by Tools/ios-export.sh);
  * the stamp names a whole commit, a version and a run;
  * that commit is on crosswind's main;
  * the unzipped project's Info.plist carries the stamped version;
  * EXPECT_COMMIT (a full or abbreviated hash) is required, and the stamp must be that commit.
Usage: check-export.py <ios-xcode.zip> <ios-export.json> <folder the zip was unpacked in>"""
import hashlib, json, os, plistlib, re, subprocess, sys, tempfile

REPO = "https://github.com/mrnickrushing/crosswind.git"


def refuse(why):
    print("export refused: " + why)
    sys.exit(1)


def digest(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            h.update(block)
    return h.hexdigest()


def on_main(commit):
    """Whether the commit is main or one of its ancestors, asked of git with a commits-only copy of main."""
    with tempfile.TemporaryDirectory() as tmp:
        r = subprocess.run(["git", "clone", "--quiet", "--bare", "--filter=tree:0", "--single-branch", "--branch", "main", REPO, tmp],
                           capture_output=True, text=True, timeout=600)
        if r.returncode != 0:
            refuse("couldn't fetch crosswind's main: " + r.stderr.strip()[-300:])
        return subprocess.run(["git", "-C", tmp, "merge-base", "--is-ancestor", commit, "main"], capture_output=True).returncode == 0


def main():
    if len(sys.argv) != 4:
        refuse(__doc__)
    zip_path, stamp_path, root = sys.argv[1:]
    try:
        with open(stamp_path) as f:
            stamp = json.load(f)
    except (OSError, ValueError) as e:
        refuse("no readable stamp (%s): export again with Tools/ios-export.sh" % e)
    commit, version, run, want = (str(stamp.get(k, "")) for k in ("commit", "version", "run", "zip_sha256"))
    if not re.fullmatch(r"[0-9a-f]{40}", commit) or not version or not run or not re.fullmatch(r"[0-9a-f]{64}", want):
        refuse("the stamp is incomplete: %r" % stamp)
    got = digest(zip_path)
    if got != want:
        refuse("ios-xcode.zip is %s, its stamp says %s: the zip was replaced or the upload broke" % (got, want))
    expect = os.environ.get("EXPECT_COMMIT", "").strip().lower()
    if not expect:
        refuse("EXPECT_COMMIT is not set: a signing job must say which commit it is building")
    if not (len(expect) >= 7 and commit.startswith(expect)):
        refuse("this build was started for %s, the export is of %s" % (expect, commit))
    with open(os.path.join(root, "ios", "Info.plist"), "rb") as f:
        plist_version = plistlib.load(f).get("CFBundleShortVersionString")
    if plist_version != version:
        refuse("the project inside says version %r, its stamp %r" % (plist_version, version))
    if not on_main(commit):
        refuse(commit + " is not on crosswind's main")
    print("export ok: commit %s, version %s, run %s, sha256 %s" % (commit, version, run, got))


if __name__ == "__main__":
    main()
