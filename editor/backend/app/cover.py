"""Fixed cover layout shared by source-backed and standalone exports."""
import re

from pptx.dml.color import RGBColor
from pptx.enum.shapes import MSO_CONNECTOR, MSO_SHAPE_TYPE
from pptx.enum.text import MSO_ANCHOR, MSO_AUTO_SIZE, PP_ALIGN
from pptx.oxml.xmlchemy import OxmlElement
from pptx.util import Cm, Pt

from .models import ContentBlock

APPROVAL = [
    ["Approval", "Creator", "Check", "Confirm"],
    ["", "", "", ""],
    ["Position", "PIC", "Manager", "Manager"],
    ["Date", "", "", ""],
]


def prepare_cover(report):
    slide = report.sections[0].slides[0]
    meta = report.metadata
    texts = [b for b in slide.blocks if b.kind == "text" and b.text]
    heading = next((b for b in texts if re.match(r"^\s*ĐỐI SÁCH\b", b.text, re.I)), None)
    if heading is None:
        heading = next(iter(texts), None)
    if heading is None:
        heading = ContentBlock(kind="text", text=meta.report_title)
        slide.blocks.insert(0, heading)
    heading.cover_role = "heading"
    title = (heading.text or "").strip()
    defect_lines = [b for b in texts if b is not heading and re.match(r"^LỖI\s+", b.text, re.I)]
    if len(defect_lines) == 1 and title.upper().startswith("ĐỐI SÁCH") and "LỖI" not in title.upper():
        defect_lines[0].cover_role = "merged_defect"
        title += "\n" + defect_lines[0].text
    parts = re.split(r"\s*LỖI\s+", title, maxsplit=1, flags=re.I)
    match = re.fullmatch(r"ĐỐI SÁCH(?: CẢI TIẾN)?(?: MODEL)?\s+(.+)", parts[0].strip(), re.I)
    if match:
        model = match[1].strip()
        if re.match(r"^[A-Z]{1,4}\d{2,}", model, re.I) or "MODEL " in parts[0].upper():
            meta.model_name = model
            parts[0] = "ĐỐI SÁCH CẢI TIẾN MODEL " + model
    if len(parts) == 2:
        meta.defect_name = parts[1].strip()
        title = parts[0].strip() + "\nLỖI " + meta.defect_name
    elif meta.defect_name and meta.model_name and match:
        title = parts[0].strip() + "\nLỖI " + meta.defect_name
    elif not title and meta.model_name:
        title = "ĐỐI SÁCH CẢI TIẾN MODEL " + meta.model_name
        if meta.defect_name:
            title += "\nLỖI " + meta.defect_name
    heading.text = meta.report_title = title
    approval = next((b for b in slide.blocks if b.kind == "table" and b.rows
                     and len(b.rows) == 4 and all(len(r) == 4 for r in b.rows)
                     and b.rows[0][0].strip().lower() == "approval"), None)
    if approval is None:
        approval = ContentBlock(kind="table", rows=[r[:] for r in APPROVAL])
        slide.blocks.append(approval)
    approval.cover_role = "approval"
    slide.preview_image_url = None


def draw_cover(slide, report, draft, shapes):
    w, h = Cm(report.slide_w_cm), Cm(report.slide_h_cm)
    heading = next((b for b in draft.blocks if b.cover_role == "heading"), None)
    approval = next((b for b in draft.blocks if b.cover_role == "approval"), None)
    ids = {b.shape_id for b in draft.blocks if b.cover_role and b.shape_id is not None}
    for shape in list(shapes):
        rule = (shape.shape_type == MSO_SHAPE_TYPE.LINE and shape.width > .85*w
                and shape.height < .01*h and shape.top < .55*h)
        if shape.shape_id in ids or rule:
            shape._element.getparent().remove(shape._element)
    slide._element.set("showMasterSp", "0")
    bg = slide.background.fill
    bg.solid()
    bg.fore_color.rgb = RGBColor(255, 255, 255)
    for y in (.108, .5):
        line = slide.shapes.add_connector(MSO_CONNECTOR.STRAIGHT, int(.032*w), int(y*h),
                                          int(.968*w), int(y*h))
        line.line.color.rgb = RGBColor(135, 135, 135)
        line.line.width = Pt(.7)
        line.shadow.inherit = False

    def center(frame, value, size):
        frame.margin_left = frame.margin_right = frame.margin_top = frame.margin_bottom = 0
        frame.vertical_anchor = MSO_ANCHOR.MIDDLE
        frame.text = value
        for p in frame.paragraphs:
            p.alignment = PP_ALIGN.CENTER
            p.space_before = p.space_after = Pt(0)
            p.line_spacing = 1.0
            for run in p.runs:
                run.font.name = "Times New Roman"
                run.font.size = Pt(size * w / Cm(25.4))
                run.font.bold = True
                run.font.color.rgb = RGBColor(0, 0, 0)

    box = slide.shapes.add_textbox(int(.032*w), int(.108*h), int(.936*w), int(.392*h))
    box.name = "QPN Cover"
    box.text_frame.auto_size = MSO_AUTO_SIZE.NONE
    box.text_frame.word_wrap = True
    center(box.text_frame, (heading.text or "") if heading else report.metadata.report_title, 24)
    rows = approval.rows if approval and approval.rows else APPROVAL
    table = slide.shapes.add_table(len(rows), 4, int(.527*w), int(.587*h), int(.449*w), int(.349*h)).table
    table.first_row = table.horz_banding = False
    if len(rows) >= 2 and not rows[1][0]:
        table.cell(0, 0).merge(table.cell(1, 0))
    for j, width in enumerate([.124, .108, .108, .109]):
        table.columns[j].width = int(w*width)
    for i, row in enumerate(rows):
        table.rows[i].height = int(h * ([.07, .14, .067, .072][i] if len(rows)==4 else .349/len(rows)))
        for j, value in enumerate(row[:4]):
            cell = table.cell(i, j)
            cell.fill.solid()
            cell.fill.fore_color.rgb = RGBColor(255, 255, 255)
            cell.margin_left = cell.margin_right = cell.margin_top = cell.margin_bottom = 0
            cell.vertical_anchor = MSO_ANCHOR.MIDDLE
            center(cell.text_frame, value, 11)
            props = cell._tc.get_or_add_tcPr()
            for side in ("B", "T", "R", "L"):
                line = OxmlElement("a:ln" + side)
                line.set("w", str(Pt(.85)))
                fill = OxmlElement("a:solidFill")
                color = OxmlElement("a:srgbClr")
                color.set("val", "000000")
                fill.append(color)
                line.append(fill)
                props.insert(0, line)
