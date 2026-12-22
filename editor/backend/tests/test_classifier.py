from __future__ import annotations

from app.classifier import classify_offline
from app.models import ExtractedPresentation, ExtractedShape, ExtractedSlide, SectionType


def test_classify_offline_splits_merged_status_cause_and_keeps_multi_improvement():
    extracted = ExtractedPresentation(
        filename="(CTMS)_00001_990101001-VOC_ĐỐI SÁCH CẢI TIẾN MODEL A165 CAM DECO LỖI XƯỚC 26.06.2026 (DRT).pptx",
        slides=[
            ExtractedSlide(
                slide_number=1,
                shapes=[
                    ExtractedShape(
                        kind="text",
                        text="ĐỐI SÁCH CẢI TIẾN MODEL A165 CAM DECO LỖI XƯỚC",
                        x=1.0,
                        y=1.0,
                    )
                ],
            ),
            ExtractedSlide(
                slide_number=2,
                shapes=[
                    ExtractedShape(kind="text", text="1. HIỆN TRẠNG & NGUYÊN NHÂN", x=0.5, y=0.5),
                    ExtractedShape(kind="text", text="Hiện trạng: Lỗi xước cam deco", x=1.0, y=2.0),
                    ExtractedShape(kind="image", image_id="img1.png", image_url="/api/sessions/s1/media/img1.png", x=12.0, y=2.0),
                    ExtractedShape(kind="text", text="Nguyên nhân: Do thao tác gá lắp", x=1.0, y=7.0),
                    ExtractedShape(kind="text", text="Nguyên nhân gốc: Chưa có lớp lót", x=1.0, y=8.5),
                ],
            ),
            ExtractedSlide(
                slide_number=3,
                shapes=[ExtractedShape(kind="text", text="2. XỬ LÝ TẠM THỜI: Sàng lọc 100% tồn kho")],
            ),
            ExtractedSlide(
                slide_number=4,
                shapes=[ExtractedShape(kind="text", text="3. ĐỐI SÁCH CẢI TIẾN SẢN XUẤT - Bọc xốp khay")],
            ),
            ExtractedSlide(
                slide_number=5,
                shapes=[ExtractedShape(kind="text", text="3. ĐỐI SÁCH CẢI TIẾN SẢN XUẤT - Thay đổi jig")],
            ),
            ExtractedSlide(
                slide_number=6,
                shapes=[ExtractedShape(kind="text", text="4. ĐỐI SÁCH KIỂM SOÁT CÔNG ĐOẠN KIỂM TRA OQC")],
            ),
            ExtractedSlide(
                slide_number=7,
                shapes=[ExtractedShape(kind="text", text="5. HIỆU QUẢ CẢI TIẾN: Tỷ lệ lỗi giảm về 0%")],
            ),
        ],
        image_count=1,
        table_count=0,
    )

    report = classify_offline(extracted, session_id="s1", source_filename=extracted.filename)
    assert len(report.sections) == 7
    by_id = {s.section_id: s for s in report.sections}

    assert report.metadata.model_name == "A165"
    assert report.metadata.supplier == "DRT"
    assert any(b.kind == "image" for b in by_id[SectionType.current_status].slides[0].blocks)
    assert any("thao tác gá lắp" in (b.text or "") for b in by_id[SectionType.root_cause].slides[0].blocks)
    assert len(by_id[SectionType.temporary_action].slides[0].blocks) == 1
    assert len(by_id[SectionType.improvement].slides) == 2
    assert len(by_id[SectionType.control_measure].slides[0].blocks) == 1
    assert len(by_id[SectionType.effectiveness].slides[0].blocks) == 1
