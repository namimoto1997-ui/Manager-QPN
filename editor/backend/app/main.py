from __future__ import annotations

import os
import sys
from pathlib import Path
from typing import Optional
from urllib.parse import quote

from fastapi import FastAPI, File, HTTPException, UploadFile, Request
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import FileResponse, Response
from fastapi.staticfiles import StaticFiles

from .cover import prepare_cover
from .classifier import classify_offline, classify_online_with_fallback, translate_text_optional
from .models import (
    RuleItem,
    SourceSummary,
    StandardizedReport,
    StandardizeRequest,
    TranslateRequest,
    TranslateResponse,
)
from .pptx_exporter import export_report_to_pptx
from .pptx_parser import inspect_pptx_summary, parse_pptx_file
from .qpn_rules import default_rules, load_rules, save_rules
from .slide_renderer import render_pptx_slides_to_media
from .storage import (
    ALLOWED_IMAGE_EXTS,
    MAX_IMAGE_BYTES,
    MAX_PPTX_BYTES,
    cleanup_old_sessions,
    create_session_dir,
    get_source_pptx_path,
    load_report,
    resolve_media_path,
    save_media_bytes,
    save_report,
    save_source_pptx,
)

app = FastAPI(title="QPN Report Standardizer API", version="1.0.0")

app.add_middleware(
    CORSMiddleware,
    allow_origins=["*"],
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)


@app.get("/api/health")
def health() -> dict[str, str]:
    return {"status": "ok"}


@app.get("/api/rules", response_model=list[RuleItem])
def get_rules() -> list[RuleItem]:
    return load_rules()


@app.put("/api/rules", response_model=list[RuleItem])
def update_rules(rules: list[RuleItem]) -> list[RuleItem]:
    return save_rules(rules)


@app.post("/api/rules/reset", response_model=list[RuleItem])
def reset_rules() -> list[RuleItem]:
    return save_rules(default_rules())


@app.post("/api/sessions/upload", response_model=SourceSummary)
async def upload_pptx(file: UploadFile = File(...)) -> SourceSummary:
    filename = file.filename or "report.pptx"
    if not filename.lower().endswith(".pptx"):
        raise HTTPException(status_code=400, detail="Chỉ hỗ trợ định dạng .pptx")

    data = await file.read()
    if not data:
        raise HTTPException(status_code=400, detail="File tải lên bị rỗng")
    if len(data) > MAX_PPTX_BYTES:
        raise HTTPException(status_code=413, detail="File .pptx vượt quá giới hạn 50 MB")

    session_id, _ = create_session_dir()
    cleanup_old_sessions(keep_session_id=session_id)
    pptx_path = save_source_pptx(session_id, data)

    try:
        slide_count, image_count, table_count, has_korean = inspect_pptx_summary(pptx_path)
    except Exception as exc:
        raise HTTPException(status_code=400, detail=f"File .pptx không hợp lệ hoặc bị hỏng: {exc}") from exc

    return SourceSummary(
        session_id=session_id,
        filename=filename,
        size_bytes=len(data),
        slide_count=slide_count,
        image_count=image_count,
        table_count=table_count,
        has_korean=has_korean,
    )


@app.post("/api/sessions/{session_id}/supplement")
async def extract_supplement(session_id: str, file: UploadFile = File(...)):
    from tempfile import TemporaryDirectory
    from .models import ContentBlock

    try:
        get_source_pptx_path(session_id)
    except (FileNotFoundError, ValueError) as exc:
        raise HTTPException(404, "Hãy nạp tệp chính trước.") from exc
    if not (file.filename or "").lower().endswith(".pptx"):
        raise HTTPException(400, "Tệp phụ phải là PPTX.")
    data = await file.read(MAX_PPTX_BYTES + 1)
    if len(data) > MAX_PPTX_BYTES:
        raise HTTPException(413, "Tệp phụ vượt quá 50 MB.")
    with TemporaryDirectory() as folder:
        path = Path(folder) / "supplement.pptx"
        path.write_bytes(data)
        try:
            parsed = parse_pptx_file(path, session_id)
        except Exception as exc:
            raise HTTPException(400, "Không đọc được PPTX phụ.") from exc
    return [ContentBlock(kind=item.kind, text=item.text, rows=item.rows,
                         image_id=item.image_id, image_url=item.image_url,
                         source_slide=slide.slide_number)
            for slide in parsed.slides for item in slide.shapes]


def apply_workspace_settings(req, request: Request):
    if req.api_key != "workspace":
        return
    import secrets
    expected = os.environ.get("QPN_AI_SESSION")
    if not expected or not secrets.compare_digest(request.headers.get("x-workspace-session", ""), expected):
        raise HTTPException(status_code=403, detail="Không có quyền sử dụng khóa chung.")
    req.api_key = os.environ.get("QPN_AI_KEY")
    req.api_base_url = os.environ.get("QPN_AI_URL")
    req.model = os.environ.get("QPN_AI_MODEL")


@app.post("/api/sessions/{session_id}/standardize", response_model=StandardizedReport)
async def standardize_session(
    session_id: str,
    request: Request,
    body: Optional[StandardizeRequest] = None,
) -> StandardizedReport:
    try:
        pptx_path = get_source_pptx_path(session_id)
    except (FileNotFoundError, ValueError) as exc:
        raise HTTPException(status_code=404, detail=str(exc)) from exc

    req = body or StandardizeRequest()
    extracted = parse_pptx_file(pptx_path, session_id)

    if req.mode == "online":
        apply_workspace_settings(req, request)
        report, _ = await classify_online_with_fallback(
            extracted=extracted,
            session_id=session_id,
            source_filename=pptx_path.name,
            api_key=req.api_key,
            api_base_url=req.api_base_url,
            model=req.model,
        )
    else:
        report = classify_offline(extracted, session_id=session_id, source_filename=pptx_path.name)

    preview_map = render_pptx_slides_to_media(pptx_path, session_id)
    if preview_map:
        for sec in report.sections:
            for sl in sec.slides:
                if sl.source_slide and sl.source_slide in preview_map:
                    sl.preview_image_url = preview_map[sl.source_slide]
                    sl.preview_dirty = False

    prepare_cover(report)
    save_report(report)
    return report


@app.post("/api/sessions/{session_id}/render-preview", response_model=StandardizedReport)
def render_report_preview(session_id: str) -> StandardizedReport:
    try:
        report = load_report(session_id)
        sdir = get_source_pptx_path(session_id).parent
    except (FileNotFoundError, ValueError) as exc:
        raise HTTPException(status_code=404, detail=str(exc)) from exc

    tmp_pptx = sdir / "_preview_render.pptx"
    tmp_pptx.write_bytes(export_report_to_pptx(report))
    try:
        preview_map = render_pptx_slides_to_media(tmp_pptx, session_id)
    finally:
        tmp_pptx.unlink(missing_ok=True)

    if preview_map:
        idx = 1
        for sec in report.sections:
            for sl in sec.slides:
                if sec.status == "missing" and not sl.blocks and sl.source_slide is None and sec.section_id.value != "title":
                    continue
                if idx in preview_map:
                    sl.preview_image_url = preview_map[idx]
                    sl.preview_dirty = False
                idx += 1
        save_report(report)

    return report


@app.post("/api/sessions/{session_id}/open-in-powerpoint")
def open_in_powerpoint(session_id: str) -> dict[str, str]:
    try:
        report = load_report(session_id)
        sdir = get_source_pptx_path(session_id).parent
    except (FileNotFoundError, ValueError) as exc:
        raise HTTPException(status_code=404, detail=str(exc)) from exc

    live_pptx = sdir / f"{report.metadata.model_name or 'QPN_Report'}_Preview.pptx"
    live_pptx.write_bytes(export_report_to_pptx(report))
    try:
        if hasattr(os, "startfile"):
            os.startfile(str(live_pptx))
    except Exception as exc:
        raise HTTPException(status_code=500, detail=f"Không thể mở PowerPoint: {exc}") from exc
    return {"status": "opened", "path": str(live_pptx)}


@app.get("/api/sessions/{session_id}", response_model=StandardizedReport)
def get_session_report(session_id: str) -> StandardizedReport:
    try:
        return load_report(session_id)
    except (FileNotFoundError, ValueError) as exc:
        raise HTTPException(status_code=404, detail=str(exc)) from exc


@app.put("/api/sessions/{session_id}/report", response_model=StandardizedReport)
def update_session_report(session_id: str, report: StandardizedReport) -> StandardizedReport:
    if report.session_id != session_id:
        raise HTTPException(status_code=400, detail="session_id mismatch")
    try:
        save_report(report)
    except (FileNotFoundError, ValueError) as exc:
        raise HTTPException(status_code=404, detail=str(exc)) from exc
    return report


@app.post("/api/sessions/{session_id}/images")
async def upload_image(session_id: str, file: UploadFile = File(...)) -> dict[str, str]:
    ext = Path(file.filename or "image.png").suffix.lower()
    if ext not in ALLOWED_IMAGE_EXTS:
        raise HTTPException(status_code=400, detail="Chỉ hỗ trợ ảnh PNG, JPG, JPEG, WEBP")

    data = await file.read()
    if not data:
        raise HTTPException(status_code=400, detail="File ảnh bị rỗng")
    if len(data) > MAX_IMAGE_BYTES:
        raise HTTPException(status_code=413, detail="Ảnh vượt quá giới hạn 10 MB")

    try:
        media_id, _ = save_media_bytes(session_id, data, ext)
    except (FileNotFoundError, ValueError) as exc:
        raise HTTPException(status_code=404, detail=str(exc)) from exc

    return {
        "image_id": media_id,
        "image_url": f"/api/sessions/{session_id}/media/{media_id}",
    }


@app.get("/api/sessions/{session_id}/media/{media_id}")
def serve_media(session_id: str, media_id: str) -> FileResponse:
    try:
        path = resolve_media_path(session_id, media_id)
    except (FileNotFoundError, ValueError) as exc:
        raise HTTPException(status_code=404, detail=str(exc)) from exc
    if not path:
        raise HTTPException(status_code=404, detail="Media not found")
    return FileResponse(path)


@app.post("/api/sessions/{session_id}/translate", response_model=TranslateResponse)
async def translate_block(session_id: str, req: TranslateRequest, request: Request) -> TranslateResponse:
    apply_workspace_settings(req, request)
    try:
        load_report(session_id)
    except (FileNotFoundError, ValueError) as exc:
        raise HTTPException(status_code=404, detail=str(exc)) from exc

    translated, used_online = await translate_text_optional(
        text=req.text,
        target_lang=req.target_lang,
        api_key=req.api_key,
        api_base_url=req.api_base_url,
        model=req.model,
    )
    return TranslateResponse(translated_text=translated, used_online=used_online)


@app.post("/api/sessions/{session_id}/export-draft")
def export_draft(session_id: str, report: StandardizedReport) -> Response:
    if report.session_id != session_id:
        raise HTTPException(status_code=409, detail="Sai phiên chỉnh sửa")
    try:
        get_source_pptx_path(session_id)
    except (FileNotFoundError, ValueError) as exc:
        raise HTTPException(status_code=404, detail="Phiên không tồn tại") from exc
    return Response(content=export_report_to_pptx(report),
                    media_type="application/vnd.openxmlformats-officedocument.presentationml.presentation")


@app.post("/api/sessions/{session_id}/export")
def export_pptx(session_id: str) -> Response:
    try:
        report = load_report(session_id)
    except (FileNotFoundError, ValueError) as exc:
        raise HTTPException(status_code=404, detail=str(exc)) from exc

    pptx_bytes = export_report_to_pptx(report)
    base_name = report.metadata.model_name or "QPN_Report"
    filename = f"{base_name}_ChuanHoa_7Muc.pptx"
    encoded = quote(filename)
    return Response(
        content=pptx_bytes,
        media_type="application/vnd.openxmlformats-officedocument.presentationml.presentation",
        headers={"Content-Disposition": f"attachment; filename*=UTF-8''{encoded}"},
    )


def _resolve_frontend_dist() -> Optional[Path]:
    env_dir = os.environ.get("QPN_FRONTEND_DIR")
    if env_dir and Path(env_dir).is_dir():
        return Path(env_dir)
    if getattr(sys, "frozen", False) and hasattr(sys, "_MEIPASS"):
        meipass_dist = Path(getattr(sys, "_MEIPASS")) / "frontend_dist"
        if meipass_dist.is_dir():
            return meipass_dist
    repo_dist = Path(__file__).resolve().parents[2] / "frontend" / "dist"
    if repo_dist.is_dir():
        return repo_dist
    return None


_frontend_dist = _resolve_frontend_dist()
if _frontend_dist is not None:
    app.mount("/", StaticFiles(directory=str(_frontend_dist), html=True), name="frontend")
