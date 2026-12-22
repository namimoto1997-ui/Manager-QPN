"""Generate non-confidential test inputs locally using the editor dependencies."""
from pathlib import Path
from pptx import Presentation
from pptx.util import Cm, Pt

root = Path(__file__).resolve().parents[1] / "doi-sach/Source-Multi-UI/DoiSach.Tests"
(root / "Fixtures").mkdir(exist_ok=True)


def write(name, titles, mapping=False):
    dest = root / name
    if dest.exists():
        return
    deck = Presentation()
    if not mapping:
        deck.slide_width, deck.slide_height = Cm(33.8667), Cm(19.05)
    for i, title in enumerate(titles):
        slide = deck.slides.add_slide(deck.slide_layouts[6])
        box = (1, .25, 16, 1) if mapping else (2.82, 2.82, 28.22, 1.03)
        frame = slide.shapes.add_textbox(*map(Cm, box)).text_frame
        frame.text = title
        frame.paragraphs[0].runs[0].font.size = Pt(18)
        if mapping and i == 1:
            body = slide.shapes.add_textbox(Cm(4), Cm(4), Cm(14), Cm(4)).text_frame
            body.text = "Kiểm tra lô hàng"
            body.paragraphs[0].runs[0].font.size = Pt(18)
    with dest.open("xb") as output:
        deck.save(output)


write("mapping.pptx", ["BÁO CÁO ĐỐI SÁCH", "BIỆN PHÁP KHẨN", "KIỂM SOÁT",
                       "KIỂM TRA", "HIỆU QUẢ CẢI TIẾN"], mapping=True)
for suffix, title in {
    "one-line": "MODEL A185 LỖI MẺ REAR",
    "without-model-label": "A276 FRONT LỖI TRẦY MẶT",
    "no-model": "LỖI MẺ REAR",
    "ambiguous-model": "A276 PHẦN CHƯA RÕ LỖI TRẦY MẶT",
    "model-in-defect": "LỖI MODEL A276",
}.items():
    write(f"Fixtures/cover-{suffix}.pptx",
          ["ĐỐI SÁCH CẢI TIẾN " + title, "1. HIỆN TRẠNG", "2. NGUYÊN NHÂN"])
