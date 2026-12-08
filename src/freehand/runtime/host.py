"""OS primitives shared by the agent, the CLI and user shell commands (stdlib only)."""
from __future__ import annotations

import base64
import contextlib
import errno
import os
import shutil
import signal
import subprocess
import time
from pathlib import Path


def shell() -> str:
    if os.name == "nt":
        return str(Path(os.environ["SystemRoot"]) / "System32/WindowsPowerShell/v1.0/powershell.exe")
    return shutil.which("bash") or shutil.which("sh") or "bash"


def command(text: str) -> list[str]:
    if os.name != "nt":
        return [shell(), "-lc", text]
    # EncodedCommand is Windows PowerShell's Unicode argv interface: nested quotes and multiline edits stay intact.
    script = ("$OutputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)\n"
              "$ProgressPreference = 'SilentlyContinue'\n$ErrorActionPreference = 'Stop'\n" + text +
              "\nif (!$?) { if ($LASTEXITCODE) { exit $LASTEXITCODE }; exit 1 }")
    return [shell(), "-NoLogo", "-NoProfile", "-NonInteractive", "-OutputFormat", "Text", "-EncodedCommand",
            base64.b64encode(script.encode("utf-16-le")).decode("ascii")]


def process_options() -> dict:
    if os.name == "nt":
        return {"creationflags": subprocess.CREATE_NO_WINDOW | subprocess.CREATE_NEW_PROCESS_GROUP}
    return {"start_new_session": True}


def kill_tree(proc) -> None:
    if os.name == "nt":
        if proc.poll() is None:
            taskkill = str(Path(os.environ["SystemRoot"]) / "System32/taskkill.exe")
            subprocess.run([taskkill, "/PID", str(proc.pid), "/T", "/F"],
                           capture_output=True, creationflags=subprocess.CREATE_NO_WINDOW)
            if proc.poll() is None:
                proc.kill()
    else:
        os.killpg(proc.pid, signal.SIGKILL)


def session_lock(directory: Path) -> Path:
    # Windows cannot move a folder with an open lock inside it (trash). Keep the lock stable across that move.
    if os.name == "nt":
        return directory.parent / ".locks" / (directory.name + ".lock")
    return directory / ".state" / "session.lock"


@contextlib.contextmanager
def locked(path: Path, *, wait: bool = True):
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("a+b") as f:
        if os.name == "nt":
            import msvcrt
            f.seek(0)
            while True:
                try:
                    msvcrt.locking(f.fileno(), msvcrt.LK_NBLCK, 1)
                    break
                except OSError as exc:
                    if exc.errno != errno.EACCES:
                        raise
                    if not wait:
                        raise BlockingIOError("file is already locked") from exc
                    time.sleep(0.05)
        else:
            import fcntl
            fcntl.flock(f, fcntl.LOCK_EX | (0 if wait else fcntl.LOCK_NB))
        yield  # closing the file releases either type of lock, including on exceptions
