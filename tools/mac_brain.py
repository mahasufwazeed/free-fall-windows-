"""Packs the brain for the kind of Mac this runs on: Python itself, and exactly the packages that the brain names.

Usage: python3 tools/mac_brain.py <folder>      writes <folder>/python and <folder>/LICENSE

Python comes from python-build-standalone and the brain from its own project, each at one fixed version. The packages come
from PyPI, each checked against the SHA-256 in the brain's own list. Its speech models and their packages are left out:
Raptra has macOS write down what is said.
"""

import hashlib
import os
import platform
import re
import shutil
import subprocess
import sys
import tarfile
import tomllib
from pathlib import Path

RELEASE, VERSION = "20261124", "3.13.18"
SHA = {
    "aarch64": "296f0903cccda15a5c9d3d8393cd2204718aeffd9b095a00f812d75c7b1c0967",
    "x86_64": "bb16e167ec9e38368118ce3e43ba2c7852fea2cdba16e1852555a8997747f78a",
}
BRAIN, TAG, COMMIT = "https://github.com/walidboulanouar/freefall.git", "v0.3.1", "88520b21c6afdb85ad616d3486ca6cf988a40eeb"
# No version of these that is still looked after runs on an Intel Mac. They are for signing in to other services, which
# Raptra never asks of the brain.
NOT_ON_INTEL = ["cryptography"]
UNUSED = ["test", "idlelib", "tkinter", "turtledemo", "ensurepip", "pydoc_data", "config-3.13-darwin"]


def run(*args, **kw):
    return subprocess.run([str(a) for a in args], check=True, **kw)


def main(to: Path) -> None:
    work = to.parent / "brain-work"
    shutil.rmtree(work, ignore_errors=True)
    shutil.rmtree(to, ignore_errors=True)
    work.mkdir(parents=True)
    to.mkdir(parents=True)

    cpu = {"arm64": "aarch64"}.get(platform.machine(), platform.machine())
    name = f"cpython-{VERSION}+{RELEASE}-{cpu}-apple-darwin-install_only_stripped.tar.gz"
    tarball = work / "python.tar.gz"
    run("curl", "-fsSL", "--proto", "=https", "--proto-redir", "=https", "--retry", "2", "-o", tarball,
        f"https://github.com/astral-sh/python-build-standalone/releases/download/{RELEASE}/{name.replace('+', '%2B')}")
    if hashlib.sha256(tarball.read_bytes()).hexdigest() != SHA[cpu]:
        sys.exit(f"{name} is not the file that was expected")
    with tarfile.open(tarball) as tar:
        tar.extractall(to, filter="data")
    python = to / "python" / "bin" / "python3"

    run("git", "clone", "-q", "--depth", "1", "--branch", TAG, BRAIN, work / "brain", stderr=subprocess.DEVNULL)
    commit = subprocess.check_output(["git", "-C", str(work / "brain"), "rev-parse", "HEAD"], text=True).strip()
    if commit != COMMIT:
        sys.exit(f"{TAG} of the brain is {commit}, not the one that was expected")

    project = tomllib.loads((work / "brain" / "pyproject.toml").read_text())
    named = {}
    for line in project["project"]["dependencies"] + project["build-system"]["requires"]:
        what, _, only = line.partition(";")
        if not only or "darwin" in only:
            package, _, version = what.strip().partition("==")
            named[re.sub(r"[-_.]+", "-", package).lower()] = version
    if cpu == "x86_64":
        for package in NOT_ON_INTEL:
            named.pop(package)
    locked = {}
    for block in re.split(r"\n(?=\S)", (work / "brain" / "scripts" / "brain-lock.txt").read_text()):
        if m := re.match(r"([\w.\-]+)==(\S+)", block):
            locked[re.sub(r"[-_.]+", "-", m[1]).lower()] = (m[2], block)
    if wrong := [n for n, v in named.items() if locked.get(n, ("",))[0] != v]:
        sys.exit("not in the brain's list of checksums: " + ", ".join(wrong))
    (work / "packages.txt").write_text("\n".join(locked[n][1] for n in named) + "\n")

    env = {k: v for k, v in os.environ.items() if not k.startswith(("PIP_", "PYTHON"))} | {"PIP_CONFIG_FILE": os.devnull}
    pip = [python, "-I", "-m", "pip", "install", "-q", "--disable-pip-version-check", "--no-deps", "--no-compile", "--no-warn-script-location"]
    run(*pip, "--require-hashes", "--only-binary", ":all:", "--index-url", "https://pypi.org/simple", "-r", work / "packages.txt", env=env)
    run(*pip, "--no-index", "--no-build-isolation", work / "brain", env=env)
    if cpu != "x86_64":
        run(python, "-I", "-m", "pip", "check", env=env)

    lib = to / "python" / "lib"
    for part in [lib / "python3.13" / u for u in UNUSED] + [to / "python" / "include", to / "python" / "share", lib / "pkgconfig"]:
        shutil.rmtree(part, ignore_errors=True)
    site = lib / "python3.13" / "site-packages"
    for old in [*lib.glob("libt[ck]*"), *lib.glob("t[ck]*"), *lib.glob("itcl*"), *lib.glob("thread*"), *site.glob("pip*"), *site.glob("setuptools*"), *site.glob("_distutils_hack"), *site.glob("distutils-precedence.pth")]:
        shutil.rmtree(old) if old.is_dir() and not old.is_symlink() else old.unlink()
    for tool in (to / "python" / "bin").iterdir():
        if tool.name not in ("python3", "python3.13"):
            tool.unlink()
    # Compiled once and for good: nothing may be written into a signed app.
    run(python, "-I", "-B", "-m", "compileall", "-f", "-q", "-j", "0", "--invalidation-mode", "unchecked-hash", "-s", to / "python", "-p", "/", lib, env=env, stdout=subprocess.DEVNULL)
    shutil.copy(work / "brain" / "LICENSE", to / "LICENSE")
    run(python, "-I", "-B", "-c", "import freefall.cli, freefall.server.session, freefall.live.agent, mcp, msgpack, websockets, PIL, Quartz, AppKit; print('brain ready')", cwd="/", env={"PATH": "/usr/bin:/bin"})
    shutil.rmtree(work)


main(Path(sys.argv[1]).resolve())
