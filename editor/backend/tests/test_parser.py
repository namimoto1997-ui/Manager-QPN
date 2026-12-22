from __future__ import annotations

import io
from pathlib import Path

from PIL import Image
from pptx import Presentation
from pptx.util import Cm

from app.pptx_parser import inspect_pptx_summary, parse_pptx_file
from app.storage import create_session_dir


def _build_sample_pptx(path: Path, with_korean: bool = True) -> None:
    prs = Presentation()
    prs.slide_width = Cm(25.4)
    prs.slide_height = Cm(14.3)

    # Slide 1: Title
    s1 = prs.slides.add_slide(prs.slide_layouts[6])
    tb1 = s1.shapes.add_textbox(Cm(1), Cm(1), Cm(20), Cm(3))
    tb1.text_frame.text = "ĐỐI SÁCH CẢI TIẾN MODEL A165 CAM DECO LỖI XƯỚC 26.06.2026 (DRT)"

    # Slide 2: Merged Hiện trạng & Nguyên nhân + image + table
    s2 = prs.slides.add_slide(prs.slide_layouts[6])
    tb2 = s2.shapes.add_textbox(Cm(1), Cm(0.5), Cm(20), Cm(1.5))
    tb2.text_frame.text = "1. HIỆN TRẠNG & NGUYÊN NHÂN"

    st_box = s2.shapes.add_textbox(Cm(1), Cm(2.5), Cm(10), Cm(3))
    st_box.text_frame.text = "Hiện trạng: Phát sinh lỗi xước bề mặt deco tỷ lệ 1.2%"

    ca_box = s2.shapes.add_textbox(Cm(1), Cm(7.5), Cm(10), Cm(3))
    ca_box.text_frame.text = "Nguyên nhân: Do khay nhựa cọ xát vào linh kiện" + (" (원인 분석)" if with_korean else "")

    img_buf = io.BytesIO()
    Image.new("RGB", (120, 80), color=(220, 40, 40)).save(img_buf, format="PNG")
    img_buf.seek(0)
    s2.shapes.add_picture(img_buf, Cm(13), Cm(2.5), width=Cm(6), height=Cm(4))

    tbl_shape = s2.shapes.add_table(2, 2, Cm(13), Cm(8), Cm(8), Cm(3))
    tbl_shape.table.cell(0, 0).text = "Hạng mục"
    tbl_shape.table.cell(0, 1).text = "Số lượng"
    tbl_shape.table.cell(1, 0).text = "Xước"
    tbl_shape.table.cell(1, 1).text = "12"

    prs.save(str(path))


def test_parse_pptx_extracts_text_image_table_and_korean(tmp_path: Path, monkeypatch):
    monkeypatch.setenv("QPN_SESSIONS_DIR", str(tmp_path / "sessions"))
    session_id, sdir = create_session_dir()
    pptx_path = sdir / "source.pptx"
    _build_sample_pptx(pptx_path, with_korean=True)

    slides_cnt, img_cnt, tbl_cnt, has_ko = inspect_pptx_summary(pptx_path)
    assert slides_cnt == 2
    assert img_cnt == 1
    assert tbl_cnt == 1
    assert has_ko is True

    extracted = parse_pptx_file(pptx_path, session_id)
    assert len(extracted.slides) == 2
    assert extracted.image_count == 1
    assert extracted.table_count == 1
    assert extracted.has_korean is True
    assert any(sh.kind == "table" and sh.rows == [["Hạng mục", "Số lượng"], ["Xước", "12"]] for sh in extracted.slides[1].shapes)
