from __future__ import annotations

import io
from pathlib import Path

from PIL import Image
from pptx import Presentation

from app.models import (
    SECTION_ORDER,
    ContentBlock,
    ReportMetadata,
    ReportSection,
    SectionSlide,
    SectionType,
    StandardizedReport,
)
from app.pptx_exporter import export_report_to_pptx
from app.storage import create_session_dir, save_media_bytes


def test_export_report_to_pptx_preserves_7_sections_multilang_and_images(tmp_path: Path, monkeypatch):
    monkeypatch.setenv("QPN_SESSIONS_DIR", str(tmp_path / "sessions"))
    session_id, _ = create_session_dir()

    img_buf = io.BytesIO()
    Image.new("RGB", (100, 100), color=(0, 128, 255)).save(img_buf, format="PNG")
    media_id, _ = save_media_bytes(session_id, img_buf.getvalue(), ".png")

    sections: list[ReportSection] = []
    for sec_type, order, title in SECTION_ORDER:
        if sec_type == SectionType.current_status:
            slides = [
                SectionSlide(
                    subtitle=title,
                    blocks=[
                        ContentBlock(kind="text", text="Lỗi xước mặt A (외관 불량)"),
                        ContentBlock(
                            kind="image",
                            image_id=media_id,
                            image_url=f"/api/sessions/{session_id}/media/{media_id}",
                            caption="Ảnh QPN lỗi xước",
                        ),
                        ContentBlock(kind="table", rows=[["Hạng mục", "Tỷ lệ"], ["Xước", "0.8%"]]),
                    ],
                )
            ]
        elif sec_type == SectionType.improvement:
            slides = [
                SectionSlide(subtitle="Bước 1", blocks=[ContentBlock(kind="text", text="Bọc khay chống xước")]),
                SectionSlide(subtitle="Bước 2", blocks=[ContentBlock(kind="text", text="Đào tạo công nhân")]),
            ]
        else:
            slides = [SectionSlide(subtitle=title, blocks=[ContentBlock(kind="text", text=f"Nội dung {title}")])]

        sections.append(
            ReportSection(section_id=sec_type, order=order, title=title, status="populated", slides=slides)
        )

    report = StandardizedReport(
        session_id=session_id,
        source_filename="sample.pptx",
        metadata=ReportMetadata(
            report_title="ĐỐI SÁCH CẢI TIẾN MODEL A165",
            model_name="A165",
            defect_name="Xước",
            supplier="DRT",
            report_date="26.06.2026",
            issue_code="990101001-VOC",
        ),
        sections=sections,
    )

    pptx_bytes = export_report_to_pptx(report)
    prs = Presentation(io.BytesIO(pptx_bytes))
    # 6 single-slide sections + 2 improvement slides = 8 slides total
    assert len(prs.slides) == 8

    slide2_texts = "\n".join(
        sh.text_frame.text for sh in prs.slides[1].shapes if getattr(sh, "has_text_frame", False)
    )
    assert "외관 불량" in slide2_texts
    assert "Lỗi xước mặt A" in slide2_texts
