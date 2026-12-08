"""Drive the installed freehand.exe through a Windows pseudo-console. Requires pywinpty (test only)."""
import os
import shutil
import tempfile
import threading
import time
from pathlib import Path

from winpty import PtyProcess

from freehand import session


def main():
    with tempfile.TemporaryDirectory() as tmp:
        work = Path(tmp) / "sample project"
        work.mkdir()
        os.environ["FREEHAND_HOME"] = str(Path(tmp) / "home")
        os.environ["OFFLINE_TEST_KEY"] = "fixture"
        session.set_trust(work, True)
        session.save_setting("theme", "dark")
        cmd = [shutil.which("freehand.exe"), "--provider", "openai-chat", "--model", "offline",
               "--api-base", "http://127.0.0.1:1", "--api-key-env", "OFFLINE_TEST_KEY"]
        p = PtyProcess.spawn(cmd, cwd=str(work), env=dict(os.environ))
        chunks = []

        def read():
            try:
                while True:
                    chunk = p.read(8192)
                    if not chunk:
                        break
                    chunks.append(chunk)
            except EOFError:
                pass

        def expect(marker):
            end = time.monotonic() + 15
            while marker not in "".join(chunks):
                if not p.isalive() or time.monotonic() > end:
                    raise AssertionError(repr("".join(chunks)[-2500:]))
                time.sleep(.05)

        reader = threading.Thread(target=read, daemon=True)
        reader.start()
        try:
            expect("offline")
            p.write("!Write-Output ('NATIVE_' + 'SHELL_OK')\r")
            expect("NATIVE_SHELL_OK")
            p.write("/quit\r")
            reader.join(10)
            assert not p.isalive() and "Traceback" not in "".join(chunks)
            print("PASS: Windows console accepted a PowerShell command and quit normally")
        finally:
            p.close(force=True)


if __name__ == "__main__":
    main()
