"""
Stdlib-only dependency gate for the Tender Tool.
Reads requirements.txt, pip-installs anything missing or at the wrong version,
then re-verifies in a fresh interpreter. Exit 0 = OK, non-zero = not OK.
"""
import re
import subprocess
import sys
from importlib import metadata
from pathlib import Path

REQ = Path(__file__).resolve().parent / "requirements.txt"
LINE = re.compile(r"^([A-Za-z0-9_.\-]+)\s*(?:==\s*(\S+))?$")
STRICT_VERSIONS = True   # False = only install packages that are missing entirely


def parse():
    reqs = []
    for raw in REQ.read_text(encoding="utf-8").splitlines():
        s = raw.split("#", 1)[0].strip()
        if not s:
            continue
        m = LINE.match(s)
        if not m:
            print(f"  [skip]    unparseable line: {raw}")
            continue
        reqs.append((m.group(1), m.group(2)))
    return reqs


def check(reqs, verbose=True):
    todo = []
    for name, want in reqs:
        try:
            have = metadata.version(name)
        except metadata.PackageNotFoundError:
            have = None
        if have is None:
            tag = "missing"
        elif STRICT_VERSIONS and want and have != want:
            tag = f"have {have}"
        else:
            if verbose:
                print(f"  [ok]      {name} {have}")
            continue
        print(f"  [{tag}]  {name}" + (f" -> needs {want}" if want else ""))
        todo.append(f"{name}=={want}" if want else name)
    return todo


def main():
    if not REQ.exists():
        print(f"[FATAL] {REQ.name} not found next to check_deps.py")
        return 2
    reqs = parse()

    if "--verify-only" in sys.argv:
        return 1 if check(reqs, verbose=False) else 0

    print(f"Checking {len(reqs)} packages from {REQ.name} ...")
    todo = check(reqs)
    if not todo:
        print("All dependencies OK.")
        return 0

    # Old/bundled pip (e.g. 22.x from ensurepip) often cannot complete an HTTPS
    # fetch through corporate TLS-inspecting proxies with a self-signed cert in
    # the chain, even though the proxy itself is trusted once pip is current.
    # --trusted-host sidesteps cert verification for just these two hosts
    # (not system-wide) and only for this one bootstrap call.
    TRUSTED = ["--trusted-host", "pypi.org", "--trusted-host", "files.pythonhosted.org"]
    pip_ver = metadata.version("pip")
    major = int(pip_ver.split(".")[0])
    if major < 23:
        print(f"pip is old ({pip_ver}) - upgrading first (required for installs behind this network)...")
        cmd = [sys.executable, "-m", "pip", "install", "--upgrade", "pip"] + TRUSTED
        if sys.prefix == sys.base_prefix:
            cmd.append("--user")
        if subprocess.call(cmd) != 0:
            print("[FATAL] Could not upgrade pip - cannot proceed with installs.")
            return 1
        print("pip upgraded. Continuing with package installs...\n")

    cmd = [sys.executable, "-m", "pip", "install", "--disable-pip-version-check"]
    if sys.prefix == sys.base_prefix:      # not in a venv -> per-user install, no admin
        cmd.append("--user")
    cmd += todo
    print("\nInstalling:", " ".join(todo))
    if subprocess.call(cmd) != 0:
        print("[FATAL] pip install failed (network/proxy?)")
        return 1

    # Fresh interpreter: a first-ever --user install creates a site-packages
    # folder that is NOT on this process's sys.path.
    rc = subprocess.call([sys.executable, str(Path(__file__).resolve()), "--verify-only"])
    print("All dependencies OK." if rc == 0 else "[FATAL] Some packages still not satisfied after install.")
    return rc


if __name__ == "__main__":
    sys.exit(main())