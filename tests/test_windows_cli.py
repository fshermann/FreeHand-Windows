"""Native CLI and PowerShell integration. A loopback fixture is the only model service."""
import json
import os
import subprocess
import sys
from pathlib import Path

import pytest

from fake_providers import FakeChat
from freehand import inputs
from freehand.runtime import host

pytestmark = pytest.mark.skipif(os.name != "nt", reason="Windows process and filesystem semantics")


def test_native_edit_and_resume(tmp_path, isolated_home, monkeypatch):
    work = tmp_path / "Windows project é"
    work.mkdir()
    monkeypatch.setenv("FREEHAND_TEST_KEY", "offline")
    script = "Set-Content -LiteralPath 'a file.txt' -Value 'café'; Get-Content -LiteralPath 'a file.txt'"
    fake = FakeChat([{"tool_calls": [("bash", {"command": script, "description": "Write and read the test file"})]},
                     {"content": "First reply"}, {"content": "Continued"}])

    def run(*args):
        result = subprocess.run([sys.executable, "-m", "freehand", *args, "--json", "-p", "-"], input="Test ☀",
                                cwd=work, capture_output=True, text=True, encoding="utf-8", timeout=35)
        assert result.returncode == 0, result.stderr + result.stdout
        return [json.loads(line) for line in result.stdout.splitlines()]

    try:
        events = run("--provider", "openai-chat", "--api-base", fake.url, "--api-key-env", "FREEHAND_TEST_KEY",
                     "--model", "test")
        assert "café" in next(e["result"] for e in events if e["type"] == "tool_end")
        assert (work / "a file.txt").exists() and events[-1]["summary"] == "First reply"
        assert "PowerShell" in fake.requests[0]["tools"][0]["function"]["description"]
        more = run("--resume", Path(events[-1]["session"]).name)
        assert more[0]["resumed"] and more[-1]["summary"] == "Continued"
        assert more[-1]["session"] == events[-1]["session"]
    finally:
        fake.close()


def test_shell_exit_code_and_lock(tmp_path):
    rc, out = inputs.run_shell("Write-Output 'héllo'; exit 7", tmp_path)
    assert rc == 7 and "héllo" in out
    lock = host.session_lock(tmp_path / "sessions/chat")
    with host.locked(lock):
        with pytest.raises(BlockingIOError), host.locked(lock, wait=False):
            pass
    with host.locked(lock, wait=False):
        pass


def test_stop_reaps_child_process(tmp_path):
    import time

    command = ("$child = Start-Process powershell.exe -WindowStyle Hidden -PassThru "
               "-ArgumentList '-NoProfile -Command Start-Sleep -Seconds 30'; "
               "Set-Content child.pid $child.Id; $child.WaitForExit()")
    with subprocess.Popen(host.command(command), cwd=tmp_path, **host.process_options()) as parent:
        try:
            end = time.monotonic() + 8
            while not (tmp_path / "child.pid").exists() and time.monotonic() < end:
                time.sleep(.05)
            pid = int((tmp_path / "child.pid").read_text().strip())
        finally:
            inputs.stop_shell(parent)
    probe = subprocess.run(host.command(f"if (Get-Process -Id {pid} -ErrorAction SilentlyContinue) {{ exit 1 }}"),
                           **host.process_options())
    assert probe.returncode == 0
