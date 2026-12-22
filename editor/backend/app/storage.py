from __future__ import annotations

import os
import re
import shutil
import uuid
from pathlib import Path
from typing import Optional

from .models import StandardizedReport

DEFAULT_DATA_DIR = Path(__file__).resolve().parent.parent / "data" / "sessions"
MAX_PPTX_BYTES = 50 * 1024 * 1024  # 50 MB
MAX_IMAGE_BYTES = 10 * 1024 * 1024  # 10 MB
ALLOWED_IMAGE_EXTS = {".png", ".jpg", ".jpeg", ".webp"}


def get_sessions_root() -> Path:
    custom = os.environ.get("QPN_SESSIONS_DIR")
    root = Path(custom) if custom else DEFAULT_DATA_DIR
    root.mkdir(parents=True, exist_ok=True)
    return root


def _safe_id(value: str) -> str:
    if not re.fullmatch(r"[A-Za-z0-9_-]{1,80}", value):
        raise ValueError("Invalid identifier")
    return value


def create_session_dir() -> tuple[str, Path]:
    session_id = str(uuid.uuid4())
    sdir = get_sessions_root() / session_id
    (sdir / "media").mkdir(parents=True, exist_ok=True)
    return session_id, sdir


def cleanup_old_sessions(keep_session_id: str) -> None:
    root = get_sessions_root()
    for entry in root.iterdir():
        if entry.is_dir() and entry.name != keep_session_id:
            shutil.rmtree(entry, ignore_errors=True)


def get_session_dir(session_id: str) -> Path:
    sid = _safe_id(session_id)
    sdir = get_sessions_root() / sid
    if not sdir.is_dir():
        raise FileNotFoundError(f"Session {session_id} not found")
    return sdir


def save_source_pptx(session_id: str, data: bytes) -> Path:
    sdir = get_session_dir(session_id)
    path = sdir / "source.pptx"
    path.write_bytes(data)
    return path


def get_source_pptx_path(session_id: str) -> Path:
    path = get_session_dir(session_id) / "source.pptx"
    if not path.is_file():
        raise FileNotFoundError("source.pptx not found")
    return path


def save_media_bytes(session_id: str, data: bytes, ext: str) -> tuple[str, Path]:
    sdir = get_session_dir(session_id)
    clean_ext = ext.lower() if ext.startswith(".") else f".{ext.lower()}"
    if clean_ext not in {".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".tiff", ".emf", ".wmf"}:
        clean_ext = ".png"
    media_id = f"{uuid.uuid4().hex}{clean_ext}"
    out = sdir / "media" / media_id
    out.write_bytes(data)
    return media_id, out


def resolve_media_path(session_id: str, media_id: str) -> Optional[Path]:
    sdir = get_session_dir(session_id)
    safe_name = Path(media_id).name
    if safe_name != media_id or ".." in media_id:
        return None
    candidate = sdir / "media" / safe_name
    return candidate if candidate.is_file() else None


def save_report(report: StandardizedReport) -> Path:
    sdir = get_session_dir(report.session_id)
    out = sdir / "report.json"
    out.write_text(report.model_dump_json(indent=2), encoding="utf-8")
    return out


def load_report(session_id: str) -> StandardizedReport:
    sdir = get_session_dir(session_id)
    path = sdir / "report.json"
    if not path.is_file():
        raise FileNotFoundError(f"Report for session {session_id} not found")
    return StandardizedReport.model_validate_json(path.read_text(encoding="utf-8"))
