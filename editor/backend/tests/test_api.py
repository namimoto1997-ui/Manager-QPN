from __future__ import annotations

import io
from pathlib import Path

from fastapi.testclient import TestClient
from pptx import Presentation
from pptx.util import Cm

from app.main import app


def _make_pptx_bytes() -> bytes:
    prs = Presentation()
    prs.slide_width = Cm(25.4)
    prs.slide_height = Cm(14.3)
    s1 = prs.slides.add_slide(prs.slide_layouts[6])
    s1.shapes.add_textbox(Cm(1), Cm(1), Cm(15), Cm(2)).text_frame.text = "ĐỐI SÁCH MODEL A253 LỖI BỤI BẨN"
    s2 = prs.slides.add_slide(prs.slide_layouts[6])
    s2.shapes.add_textbox(Cm(1), Cm(1), Cm(15), Cm(2)).text_frame.text = "Hiện trạng: Dính bụi mặt A"
    s3 = prs.slides.add_slide(prs.slide_layouts[6])
    s3.shapes.add_textbox(Cm(1), Cm(1), Cm(15), Cm(2)).text_frame.text = "Nguyên nhân: Chưa bật ionizer"
    buf = io.BytesIO()
    prs.save(buf)
    return buf.getvalue()


def test_full_upload_standardize_edit_export_flow(tmp_path: Path, monkeypatch):
    monkeypatch.setenv("QPN_SESSIONS_DIR", str(tmp_path / "sessions"))
    client = TestClient(app)

    # 1. Invalid extension rejected
    bad = client.post("/api/sessions/upload", files={"file": ("bad.txt", b"hello", "text/plain")})
    assert bad.status_code == 400

    # 2. Valid upload
    up = client.post(
        "/api/sessions/upload",
        files={"file": ("sample.pptx", _make_pptx_bytes(), "application/vnd.openxmlformats-officedocument.presentationml.presentation")},
    )
    assert up.status_code == 200
    session_id = up.json()["session_id"]

    # 3. Standardize offline
    std = client.post(f"/api/sessions/{session_id}/standardize", json={"mode": "offline"})
    assert std.status_code == 200
    report = std.json()
    assert len(report["sections"]) == 7

    # 4. Update report
    report["sections"][3]["slides"][0]["blocks"].append(
        {
            "id": "b-temp-1",
            "kind": "text",
            "text": "Sàng lọc 100% lô hàng",
            "image_id": None,
            "image_url": None,
            "caption": None,
            "rows": None,
            "source_slide": None,
            "confidence": 1.0,
            "language_hint": "vi",
        }
    )
    put_res = client.put(f"/api/sessions/{session_id}/report", json=report)
    assert put_res.status_code == 200

    # 5. Export pptx
    exp = client.post(f"/api/sessions/{session_id}/export")
    assert exp.status_code == 200
    assert exp.headers["content-type"].startswith(
        "application/vnd.openxmlformats-officedocument.presentationml.presentation"
    )
    assert len(exp.content) > 1000
    report["sections"][3]["slides"][0]["blocks"][-1]["text"] = "Draft 98765"
    draft = client.post(f"/api/sessions/{session_id}/export-draft", json=report)
    assert draft.status_code == 200
    slides = Presentation(io.BytesIO(draft.content)).slides
    assert any("Draft 98765" in getattr(shape, "text", "") for slide in slides for shape in slide.shapes)
    assert client.post("/api/sessions/other/export-draft", json=report).status_code == 409


def _make_merged_korean_table_pptx_bytes() -> bytes:
    prs = Presentation()
    prs.slide_width = Cm(25.4)
    prs.slide_height = Cm(14.3)

    s1 = prs.slides.add_slide(prs.slide_layouts[6])
    s1.shapes.add_textbox(Cm(1), Cm(1), Cm(18), Cm(2)).text_frame.text = (
        "ĐỐI SÁCH CẢI TIẾN MODEL A165 LỖI XƯỚC 26.06.2026 (DRT)"
    )

    s2 = prs.slides.add_slide(prs.slide_layouts[6])
    s2.shapes.add_textbox(Cm(1), Cm(0.5), Cm(18), Cm(1.2)).text_frame.text = "1. HIỆN TRẠNG & NGUYÊN NHÂN"
    s2.shapes.add_textbox(Cm(1), Cm(2.0), Cm(12), Cm(2)).text_frame.text = (
        "Hiện trạng: Phát sinh lỗi xước bề mặt (외관 불량)"
    )
    s2.shapes.add_textbox(Cm(1), Cm(6.5), Cm(12), Cm(2)).text_frame.text = (
        "Nguyên nhân: Do khay nhựa cọ xát (원인: 트레이 마찰)"
    )
    tbl = s2.shapes.add_table(2, 2, Cm(14), Cm(2.0), Cm(9), Cm(3)).table
    tbl.cell(0, 0).text = "Lỗi"
    tbl.cell(0, 1).text = "Tỷ lệ"
    tbl.cell(1, 0).text = "Xước"
    tbl.cell(1, 1).text = "1.5%"

    s3 = prs.slides.add_slide(prs.slide_layouts[6])
    s3.shapes.add_textbox(Cm(1), Cm(1), Cm(18), Cm(2)).text_frame.text = "2. XỬ LÝ TẠM THỜI: Sàng lọc 100%"

    s4 = prs.slides.add_slide(prs.slide_layouts[6])
    s4.shapes.add_textbox(Cm(1), Cm(1), Cm(18), Cm(2)).text_frame.text = "3. ĐỐI SÁCH CẢI TIẾN: Bọc xốp khay"

    s5 = prs.slides.add_slide(prs.slide_layouts[6])
    s5.shapes.add_textbox(Cm(1), Cm(1), Cm(18), Cm(2)).text_frame.text = "4. ĐỐI SÁCH KIỂM SOÁT: Check sheet OQC"

    s6 = prs.slides.add_slide(prs.slide_layouts[6])
    s6.shapes.add_textbox(Cm(1), Cm(1), Cm(18), Cm(2)).text_frame.text = "5. HIỆU QUẢ CẢI TIẾN: Giảm về 0%"

    buf = io.BytesIO()
    prs.save(buf)
    return buf.getvalue()


def test_merged_korean_table_roundtrip_via_api(tmp_path: Path, monkeypatch):
    monkeypatch.setenv("QPN_SESSIONS_DIR", str(tmp_path / "sessions"))
    client = TestClient(app)

    up = client.post(
        "/api/sessions/upload",
        files={
            "file": (
                "(CTMS)_00001_990101001-VOC_A165 (DRT).pptx",
                _make_merged_korean_table_pptx_bytes(),
                "application/vnd.openxmlformats-officedocument.presentationml.presentation",
            )
        },
    )
    assert up.status_code == 200
    assert up.json()["has_korean"] is True
    assert up.json()["table_count"] == 1
    sid = up.json()["session_id"]

    std = client.post(f"/api/sessions/{sid}/standardize", json={"mode": "offline"})
    assert std.status_code == 200
    sections = {s["section_id"]: s for s in std.json()["sections"]}
    assert sections["current_status"]["status"] != "missing"
    assert sections["root_cause"]["status"] != "missing"

    exp = client.post(f"/api/sessions/{sid}/export")
    assert exp.status_code == 200
    exported_prs = Presentation(io.BytesIO(exp.content))
    assert len(exported_prs.slides) == 7
    all_exported_text = "\n".join(
        sh.text_frame.text
        for sl in exported_prs.slides
        for sh in sl.shapes
        if getattr(sh, "has_text_frame", False)
    )
    assert "외관 불량" in all_exported_text
    assert "트레이 마찰" in all_exported_text


def test_uploading_new_file_deletes_old_session(tmp_path: Path, monkeypatch):
    sessions_dir = tmp_path / "sessions"
    monkeypatch.setenv("QPN_SESSIONS_DIR", str(sessions_dir))
    client = TestClient(app)

    r1 = client.post(
        "/api/sessions/upload",
        files={"file": ("first.pptx", _make_pptx_bytes(), "application/vnd.openxmlformats-officedocument.presentationml.presentation")},
    )
    assert r1.status_code == 200
    sid1 = r1.json()["session_id"]
    assert (sessions_dir / sid1).is_dir()

    r2 = client.post(
        "/api/sessions/upload",
        files={"file": ("second.pptx", _make_pptx_bytes(), "application/vnd.openxmlformats-officedocument.presentationml.presentation")},
    )
    assert r2.status_code == 200
    sid2 = r2.json()["session_id"]
    assert (sessions_dir / sid2).is_dir()
    assert not (sessions_dir / sid1).exists()


def test_rules_crud_and_reset(tmp_path: Path, monkeypatch):
    monkeypatch.setenv("QPN_SESSIONS_DIR", str(tmp_path / "sessions"))
    monkeypatch.setenv("QPN_RULES_PATH", str(tmp_path / "rules.json"))
    client = TestClient(app)

    r_get = client.get("/api/rules")
    assert r_get.status_code == 200
    rules = r_get.json()
    assert len(rules) >= 10

    rules.insert(
        0,
        {
            "id": "custom-1",
            "match_type": "keyword",
            "pattern": "quy tắc riêng của operator",
            "target_section": "control_measure",
            "weight": 8.0,
            "enabled": True,
        },
    )
    r_put = client.put("/api/rules", json=rules)
    assert r_put.status_code == 200
    assert any(x["id"] == "custom-1" for x in client.get("/api/rules").json())

    r_reset = client.post("/api/rules/reset")
    assert r_reset.status_code == 200
    assert not any(x["id"] == "custom-1" for x in r_reset.json())


def test_supplement_selective_export(tmp_path, monkeypatch):
    from PIL import Image
    from app.storage import get_source_pptx_path
    monkeypatch.setenv("QPN_SESSIONS_DIR", str(tmp_path))
    monkeypatch.setenv("QPN_DISABLE_COM_RENDER", "1")
    client = TestClient(app)
    main = _make_pptx_bytes()
    sid = client.post("/api/sessions/upload", files={"file": ("main.pptx", main)}).json()["session_id"]
    base = "/api/sessions/" + sid
    extra = Presentation()
    slide = extra.slides.add_slide(extra.slide_layouts[6])
    for label in ("SELECTED", "EXCLUDED"):
        slide.shapes.add_textbox(0, 0, Cm(4), Cm(1)).text = label
    image = io.BytesIO()
    Image.new("RGB", (80, 40), "red").save(image, "PNG")
    slide.shapes.add_picture(image, 0, 0)
    slide.shapes.add_table(1, 1, 0, 0, Cm(3), Cm(2)).table.cell(0, 0).text = "CHECK"
    data = io.BytesIO()
    extra.save(data)
    assert client.post(base+"/supplement", files={"file": ("bad.pptx", b"bad")}).status_code == 400
    items = client.post(base+"/supplement", files={"file": ("extra.pptx", data.getvalue())}).json()
    assert [b["kind"] for b in items] == ["text", "text", "image", "table"]
    assert all(b["shape_id"] is None for b in items)
    assert get_source_pptx_path(sid).read_bytes() == main
    report = client.post(base+"/standardize", json={"mode":"offline"}).json()
    for i in (4, 5):
        section = report["sections"][i]
        section["slides"] = [{"template":section["section_id"], "blocks":[]}]
    def export():
        result = client.post(base+"/export-draft", json=report)
        assert result.status_code == 200
        return Presentation(io.BytesIO(result.content))
    empty = export()
    report["sections"][4]["slides"][0]["blocks"] = [items[0], dict(items[2], column=1)]
    report["sections"][5]["slides"][0]["blocks"] = [items[3]]
    output = export()
    assert len(empty.slides) == len(output.slides)
    shapes = [s for page in output.slides for s in page.shapes]
    texts = [s.text for s in shapes if s.has_text_frame]
    assert "4. ĐỐI SÁCH CẢI TIẾN" in texts and "5. ĐỐI SÁCH KIỂM SOÁT" in texts
    for page in list(empty.slides)[-2:]:
        assert len([s for s in page.shapes if s.has_text_frame and s.text]) == 2
        assert any(s.name == "INTOPS" for s in page.shapes)
        assert len([s for s in page.shapes if s.shape_type == 9]) == 3
    assert "SELECTED" in texts and "EXCLUDED" not in texts
    assert any(s.has_table and s.table.cell(0, 0).text == "CHECK" for s in shapes)
    assert any(s.shape_type == 13 and s.name != "INTOPS" and s.left > output.slide_width/2 for s in shapes)


def test_cover_layout_and_reimport(tmp_path, monkeypatch):
    monkeypatch.setenv("QPN_SESSIONS_DIR", str(tmp_path / "sessions"))
    monkeypatch.setenv("QPN_DISABLE_COM_RENDER", "1")
    client = TestClient(app)
    deck = Presentation(io.BytesIO(_make_pptx_bytes()))
    deck.slides[0].shapes[0].text = "ĐỐI SÁCH CẢI TIẾN B725 REAR LỖI XƯỚC VỎ REAR"
    buf = io.BytesIO()
    deck.save(buf)
    data = buf.getvalue()
    for iteration in range(2):
        sid = client.post("/api/sessions/upload", files={"file": ("demo.pptx", data)}).json()["session_id"]
        base = f"/api/sessions/{sid}"
        report = client.post(base+"/standardize", json={"mode":"offline"}).json()
        slide = report["sections"][0]["slides"][0]
        assert not slide["preview_image_url"]
        assert report["metadata"]["model_name"] == "B725 REAR"
        blocks = {b["cover_role"]: b for b in slide["blocks"]}
        assert len(slide["blocks"]) == 2
        assert blocks["heading"]["text"] == "ĐỐI SÁCH CẢI TIẾN MODEL B725 REAR\nLỖI XƯỚC VỎ REAR"
        if iteration:
            assert blocks["approval"]["rows"][1][1] == "TEST"
        blocks["approval"]["rows"][1][1] = "TEST"
        data = client.post(base+"/export-draft", json=report).content
        ppt = Presentation(io.BytesIO(data))
        shapes = ppt.slides[0].shapes
        assert len([s for s in shapes if s.shape_type == 9]) == 2
        assert len([s for s in shapes if s.has_table]) == 1
        table = next(s for s in shapes if s.has_table)
        assert table.left > ppt.slide_width/2 and table.top > ppt.slide_height/2
        assert table.table.cell(0,0).span_height == 2
        assert table.table.cell(1,1).text == "TEST"
        title = next(s for s in shapes if s.name == "QPN Cover")
        assert title.text == blocks["heading"]["text"]
        assert all(p.alignment == 2 and p.runs[0].font.bold and
                   p.runs[0].font.name == "Times New Roman" for p in title.text_frame.paragraphs)


def test_cover_two_source_boxes(tmp_path, monkeypatch):
    monkeypatch.setenv("QPN_SESSIONS_DIR", str(tmp_path / "sessions"))
    monkeypatch.setenv("QPN_DISABLE_COM_RENDER", "1")
    client = TestClient(app)
    deck = Presentation(io.BytesIO(_make_pptx_bytes()))
    page = deck.slides[0]
    page.shapes[0].text = "ĐỐI SÁCH CẢI TIẾN MODEL C555 FRONT"
    page.shapes.add_textbox(Cm(1), Cm(4), Cm(20), Cm(2)).text = "LỖI MẺ VỎ"
    buf = io.BytesIO()
    deck.save(buf)
    sid = client.post("/api/sessions/upload", files={"file": ("demo.pptx", buf.getvalue())}).json()["session_id"]
    base = f"/api/sessions/{sid}"
    client.post(base+"/standardize", json={"mode":"offline"}).raise_for_status()
    ppt = Presentation(io.BytesIO(client.post(base+"/export").content))
    assert [s.text for s in ppt.slides[0].shapes if s.has_text_frame and s.text] == [
        "ĐỐI SÁCH CẢI TIẾN MODEL C555 FRONT\nLỖI MẺ VỎ"
    ]
