from __future__ import annotations

import re
from pathlib import Path
from typing import Iterable, Optional

from pptx import Presentation
from pptx.enum.shapes import MSO_SHAPE_TYPE

from .models import ExtractedPresentation, ExtractedShape, ExtractedSlide
from .storage import save_media_bytes

EMU_PER_CM = 360000.0
KOREAN_RE = re.compile(r"[\uac00-\ud7af\u1100-\u11ff\u3130-\u318f]")
VIET_RE = re.compile(
    r"[àáạảãâầấậẩẫăằắặẳẵèéẹẻẽêềếệểễìíịỉĩòóọỏõôồốộổỗơờớợởỡùúụủũưừứựửữỳýỵỷỹđ"
    r"ÀÁẠẢÃÂẦẤẬẨẪĂẰẮẶẲẴÈÉẸẺẼÊỀẾỆỂỄÌÍỊỈĨÒÓỌỎÕÔỒỐỘỔỖƠỜỚỢỞỠÙÚỤỦŨƯỪỨỰỬỮỲÝỴỶỸĐ]"
)


def detect_language_hint(text: str) -> str:
    has_ko = bool(KOREAN_RE.search(text))
    has_vi = bool(VIET_RE.search(text))
    if has_ko and has_vi:
        return "mixed"
    if has_ko:
        return "ko"
    if has_vi:
        return "vi"
    return "en"


def _iter_shapes(shapes: Iterable) -> Iterable:
    for shape in shapes:
        if shape.shape_type == MSO_SHAPE_TYPE.GROUP:
            yield from _iter_shapes(shape.shapes)
        else:
            yield shape


def _extract_text(shape) -> str:
    if not getattr(shape, "has_text_frame", False):
        return ""
    lines: list[str] = []
    for para in shape.text_frame.paragraphs:
        line = "".join(run.text for run in para.runs)
        if not line:
            line = para.text
        if line and line.strip():
            lines.append(line.strip())
    return "\n".join(lines).strip()


def _extract_style(shape) -> tuple[Optional[str], Optional[str], Optional[float], bool]:
    fill_hex: Optional[str] = None
    text_hex: Optional[str] = None
    font_size: Optional[float] = None
    bold = False
    try:
        if shape.fill and shape.fill.type == 1 and shape.fill.fore_color and shape.fill.fore_color.rgb:
            fill_hex = f"#{shape.fill.fore_color.rgb}"
    except Exception:
        pass
    try:
        if getattr(shape, "has_text_frame", False):
            for para in shape.text_frame.paragraphs:
                for run in para.runs:
                    if run.text.strip():
                        if run.font.size:
                            font_size = round(run.font.size.pt, 1)
                        bold = bool(run.font.bold)
                        if run.font.color and run.font.color.rgb:
                            text_hex = f"#{run.font.color.rgb}"
                        return fill_hex, text_hex, font_size, bold
    except Exception:
        pass
    return fill_hex, text_hex, font_size, bold


def _extract_table(shape) -> list[list[str]]:
    rows: list[list[str]] = []
    for row in shape.table.rows:
        cells = [cell.text.strip() for cell in row.cells]
        rows.append(cells)
    return rows


def parse_pptx_file(pptx_path: Path, session_id: str) -> ExtractedPresentation:
    prs = Presentation(str(pptx_path))
    slide_w_cm = round((prs.slide_width or 9144000) / EMU_PER_CM, 2)
    slide_h_cm = round((prs.slide_height or 5143500) / EMU_PER_CM, 2)

    extracted_slides: list[ExtractedSlide] = []
    total_images = 0
    total_tables = 0
    has_korean = False

    for idx, slide in enumerate(prs.slides, start=1):
        shapes_out: list[ExtractedShape] = []
        for shape in _iter_shapes(slide.shapes):
            x = round((shape.left or 0) / EMU_PER_CM, 2)
            y = round((shape.top or 0) / EMU_PER_CM, 2)
            w = round((shape.width or 0) / EMU_PER_CM, 2)
            h = round((shape.height or 0) / EMU_PER_CM, 2)
            sid = getattr(shape, "shape_id", None)

            if shape.shape_type == MSO_SHAPE_TYPE.PICTURE:
                try:
                    img = shape.image
                    ext = f".{img.ext}" if img.ext else ".png"
                    media_id, _ = save_media_bytes(session_id, img.blob, ext)
                    total_images += 1
                    shapes_out.append(
                        ExtractedShape(
                            kind="image",
                            shape_id=sid,
                            image_id=media_id,
                            image_url=f"/api/sessions/{session_id}/media/{media_id}",
                            x=x,
                            y=y,
                            w=w,
                            h=h,
                        )
                    )
                except Exception:
                    continue
            elif getattr(shape, "has_table", False):
                rows = _extract_table(shape)
                if rows:
                    total_tables += 1
                    flat = " ".join(c for r in rows for c in r)
                    if KOREAN_RE.search(flat):
                        has_korean = True
                    shapes_out.append(
                        ExtractedShape(
                            kind="table",
                            shape_id=sid,
                            rows=rows,
                            x=x,
                            y=y,
                            w=w,
                            h=h,
                            language_hint=detect_language_hint(flat),
                        )
                    )
            elif getattr(shape, "has_text_frame", False):
                text = _extract_text(shape)
                if text:
                    if KOREAN_RE.search(text):
                        has_korean = True
                    fill_hex, text_hex, font_size, bold = _extract_style(shape)
                    shapes_out.append(
                        ExtractedShape(
                            kind="text",
                            shape_id=sid,
                            text=text,
                            x=x,
                            y=y,
                            w=w,
                            h=h,
                            fill_hex=fill_hex,
                            text_hex=text_hex,
                            font_size=font_size,
                            bold=bold,
                            language_hint=detect_language_hint(text),
                        )
                    )

        extracted_slides.append(ExtractedSlide(slide_number=idx, shapes=shapes_out))

    return ExtractedPresentation(
        filename=pptx_path.name,
        slide_w_cm=slide_w_cm,
        slide_h_cm=slide_h_cm,
        slides=extracted_slides,
        image_count=total_images,
        table_count=total_tables,
        has_korean=has_korean,
    )


def inspect_pptx_summary(pptx_path: Path) -> tuple[int, int, int, bool]:
    prs = Presentation(str(pptx_path))
    slide_count = len(prs.slides)
    image_count = 0
    table_count = 0
    has_korean = False
    for slide in prs.slides:
        for shape in _iter_shapes(slide.shapes):
            if shape.shape_type == MSO_SHAPE_TYPE.PICTURE:
                image_count += 1
            elif getattr(shape, "has_table", False):
                table_count += 1
                for row in shape.table.rows:
                    for cell in row.cells:
                        if KOREAN_RE.search(cell.text):
                            has_korean = True
            elif getattr(shape, "has_text_frame", False):
                txt = _extract_text(shape)
                if txt and KOREAN_RE.search(txt):
                    has_korean = True
    return slide_count, image_count, table_count, has_korean
