"""Generate synthetic raster-only and mixed Vietnamese PPTX fixtures for INT-09."""
from io import BytesIO
from pathlib import Path
import json
from PIL import Image, ImageDraw, ImageFont
from pptx import Presentation
from pptx.util import Inches, Pt

folder = Path(__file__).resolve().parents[1] / "artifacts" / "Mau-OCR"
folder.mkdir(parents=True, exist_ok=True)
cause, action = "Nguyên nhân", "Nội dung cải tiến"
cases = [
    ("Ảnh toàn slide", [(cause, "Đầu gá bị mòn."), (action, "Thay đầu gá mới.")]),
    ("Tiêu đề PowerPoint, nội dung ảnh", [(cause, "Bụi bám trên bề mặt."), (action, "Vệ sinh trước khi lắp ráp.")]),
    ("Hai mục trong cùng ảnh", [(cause, "Lực ép quá cao."), (action, "Giảm lực ép.")]),
    ("Cải tiến trên nhiều slide", [(cause, "Cảm biến bị lệch."), (action, "Căn chỉnh cảm biến."), (action, "Kiểm tra mỗi ngày.")]),
    ("Thiếu cải tiến, giữ nguyên ô cũ", [(cause, "Ốc vít bị lỏng."), ("Hiệu quả cải tiến", "Không còn lỗi.")])
]
expected = []
for index, (description, sections) in enumerate(cases, 1):
    code = f"26120100{index}"
    deck = Presentation()
    deck.slide_width, deck.slide_height = Inches(12), Inches(6.75)
    groups = [sections] if index == 3 else [[s] for s in sections]
    for group in groups:
        slide = deck.slides.add_slide(deck.slide_layouts[6])
        img = Image.new("RGB", (1440, 810), "white")
        draw = ImageDraw.Draw(img)
        draw.rectangle((0, 0, 22, 810), fill="#00796d")
        for j, (title, body) in enumerate(group):
            y = 95 + j * 310
            if index == 2:
                para = slide.shapes.add_textbox(Inches(.85), Inches(.6), Inches(10), Inches(1)).text_frame.paragraphs[0]
                para.text = title
                para.font.size = Pt(34)
            else:
                draw.text((110, y), title, font=ImageFont.truetype("C:/Windows/Fonts/arialbd.ttf", 56), fill="#054d56")
            draw.text((110, y + 112), body, font=ImageFont.truetype("C:/Windows/Fonts/arial.ttf", 52), fill="#15243a")
        buffer = BytesIO()
        if index == 2:
            img = img.crop((0, 182, 1440, 810))
        img.save(buffer, format="JPEG" if index == 2 else "PNG", quality=94)
        slide.shapes.add_picture(buffer, 0, Inches(182 / 120) if index == 2 else 0, width=deck.slide_width)
    name = code + "_Final.pptx"
    deck.save(folder / name)
    expected.append(dict(File=name, Case=description, Cause=sections[0][1],
                         Improvement="\n".join(b for t,b in sections if t == action), Images=len(groups)))
(folder / "expected.json").write_text(json.dumps(expected, ensure_ascii=False, indent=2), encoding="utf8")
(folder / "Danh-sach.txt").write_text("\n".join(r["File"][:9] for r in expected), encoding="utf-8-sig")
(folder / "Dap-an.txt").write_text("\n\n".join(f"{r['File']} — {r['Case']}\nNguyên nhân: {r['Cause']}\nCải tiến: {r['Improvement'] or '(giữ nguyên ô cũ)'}" for r in expected), encoding="utf-8-sig")
