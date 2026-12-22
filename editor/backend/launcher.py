from __future__ import annotations

import os
import socket
import sys
import threading
import time
import webbrowser
from pathlib import Path

# PyInstaller's windowed bootloader sets these streams to None. Uvicorn and
# optional dependencies may inspect or write them while starting up.
if sys.stdout is None:
    sys.stdout = open(os.devnull, "w", encoding="utf-8")
if sys.stderr is None:
    sys.stderr = open(os.devnull, "w", encoding="utf-8")

import uvicorn

from app.main import app


def _find_free_port(preferred: int = 8000) -> int:
    for port in range(preferred, preferred + 50):
        with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as s:
            if s.connect_ex(("127.0.0.1", port)) != 0:
                return port
    return preferred


def _wait_for_server(port: int) -> bool:
    for _ in range(50):
        try:
            with socket.create_connection(("127.0.0.1", port), timeout=0.4):
                return True
        except OSError:
            time.sleep(0.15)
    return False


def main() -> None:
    if getattr(sys, "frozen", False):
        exe_dir = Path(sys.executable).resolve().parent
    else:
        exe_dir = Path(__file__).resolve().parent

    sessions_dir = exe_dir / "qpn_sessions"
    sessions_dir.mkdir(parents=True, exist_ok=True)
    os.environ.setdefault("QPN_SESSIONS_DIR", str(sessions_dir))

    configured_port = os.environ.get("QPN_PORT")
    if configured_port:
        port = int(configured_port)
        if not 1 <= port <= 65535:
            raise ValueError("QPN_PORT must be a valid TCP port")
    else:
        port = _find_free_port(8000)
    url = f"http://127.0.0.1:{port}"

    server_thread = threading.Thread(
        target=lambda: uvicorn.run(app, host="127.0.0.1", port=port, log_level="warning"),
        daemon=True,
    )
    server_thread.start()

    if not _wait_for_server(port):
        return

    if os.environ.get("QPN_NO_BROWSER") == "1":
        while server_thread.is_alive():
            time.sleep(0.5)
        return

    if os.environ.get("QPN_BROWSER_MODE") != "1":
        try:
            import webview

            webview.create_window(
                "QPN Report Standardizer",
                url,
                width=1440,
                height=900,
                min_size=(1024, 680),
            )
            webview.start()
            return
        except Exception:
            pass

    webbrowser.open(url)
    while server_thread.is_alive():
        time.sleep(0.5)


if __name__ == "__main__":
    main()
