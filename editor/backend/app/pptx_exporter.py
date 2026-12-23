from __future__ import annotations

import copy
import io
from pathlib import Path
from typing import Iterable

from PIL import Image
from pptx import Presentation
from pptx.dml.color import RGBColor
from pptx.enum.shapes import MSO_SHAPE_TYPE
from pptx.enum.text import MSO_AUTO_SIZE, PP_ALIGN
from pptx.util import Cm, Pt

from .cover import draw_cover, prepare_cover
from .models import ContentBlock, ReportSection, SectionSlide, SectionType, StandardizedReport
from .storage import get_source_pptx_path, resolve_media_path

SLIDE_W_CM = 25.4
SLIDE_H_CM = 14.3

PRIMARY_RGB = RGBColor(0x1E, 0x3A, 0x8A)
DARK_TEXT_RGB = RGBColor(0x17, 0x20, 0x30)
MUTED_TEXT_RGB = RGBColor(0x5A, 0x67, 0x7D)
LIGHT_BG_RGB = RGBColor(0xF1, 0xF5, 0xF9)
WHITE_RGB = RGBColor(0xFF, 0xFF, 0xFF)
DEFAULT_FONT = "Times New Roman"


def _iter_shapes_with_parent(shapes) -> Iterable:
    for shape in shapes:
        if shape.shape_type == MSO_SHAPE_TYPE.GROUP:
            yield from _iter_shapes_with_parent(shape.shapes)
        else:
            yield shape


def _clone_slide(prs: Presentation, template_slide):
    """Clone an existing slide in prs preserving its layout, shapes, styles, and media."""
    blank_layout = template_slide.slide_layout
    copied_slide = prs.slides.add_slide(blank_layout)

    # Clear any default placeholder shapes from layout
    for sp in list(copied_slide.shapes._spTree):
        tag = sp.tag.split("}")[-1]
        if tag in {"sp", "pic", "graphicFrame", "grpSp", "cxnSp"}:
            copied_slide.shapes._spTree.remove(sp)

    # Map relationships from template_slide to copied_slide
    rel_map: dict[str, str] = {}
    for r_id, rel in template_slide.part.rels.items():
        if "notesSlide" in rel.reltype or "slideLayout" in rel.reltype:
            continue
        try:
            new_r_id = copied_slide.part.relate_to(rel.target_part, rel.reltype)
            rel_map[r_id] = new_r_id
        except Exception:
            continue

    for el in template_slide.shapes._spTree:
        tag = el.tag.split("}")[-1]
        if tag in {"sp", "pic", "graphicFrame", "grpSp", "cxnSp"}:
            new_el = copy.deepcopy(el)
            # Remap r:embed / r:link attributes
            for attr_holder in new_el.iter():
                for attr_name in list(attr_holder.attrib.keys()):
                    if attr_name.endswith("}embed") or attr_name.endswith("}link"):
                        old_rid = attr_holder.attrib[attr_name]
                        if old_rid in rel_map:
                            attr_holder.attrib[attr_name] = rel_map[old_rid]
            copied_slide.shapes._spTree.append(new_el)

    return copied_slide


def _update_shape_text_preserving_style(shape, new_text: str) -> None:
    if not getattr(shape, "has_text_frame", False):
        return
    tf = shape.text_frame
    # Capture style of first run
    font_name = None
    font_size = None
    font_bold = None
    font_color = None
    for para in tf.paragraphs:
        for run in para.runs:
            font_name = run.font.name
            font_size = run.font.size
            font_bold = run.font.bold
            try:
                if run.font.color and run.font.color.rgb:
                    font_color = run.font.color.rgb
            except Exception:
                pass
            break
        if font_name or font_size or font_color:
            break

    lines = new_text.splitlines() or [""]
    # Clear paragraphs except first
    p_elems = list(tf._txBody.p_lst)
    for p_el in p_elems[1:]:
        tf._txBody.remove(p_el)

    for idx, line in enumerate(lines):
        p = tf.paragraphs[0] if idx == 0 else tf.add_paragraph()
        if idx == 0:
            p.clear()
        run = p.add_run()
        run.text = line
        if font_name:
            run.font.name = font_name
        if font_size:
            run.font.size = font_size
        if font_bold is not None:
            run.font.bold = font_bold
        if font_color:
            run.font.color.rgb = font_color


def _update_table_in_place(shape, rows_data: list[list[str]]) -> None:
    if not getattr(shape, "has_table", False):
        return
    tbl = shape.table
    for r_i, row in enumerate(tbl.rows):
        if r_i >= len(rows_data):
            break
        for c_i, cell in enumerate(row.cells):
            if c_i >= len(rows_data[r_i]):
                break
            if cell.text != rows_data[r_i][c_i]:
                _update_shape_text_preserving_style(cell, rows_data[r_i][c_i])


def _place_fitted_image(
    slide, session_id: str, block: ContentBlock, left: int, top: int, max_w: int, max_h: int
) -> None:
    if not block.image_id:
        return
    img_path = resolve_media_path(session_id, block.image_id)
    if not img_path:
        return

    caption_h = Cm(0.75) if block.caption else Cm(0)
    avail_h = max(max_h - caption_h, 1)

    try:
        with Image.open(img_path) as im:
            iw, ih = im.size
            if im.format not in {"PNG", "JPEG", "GIF", "BMP", "TIFF"}:
                buf = io.BytesIO()
                im.convert("RGB").save(buf, format="PNG")
                buf.seek(0)
                src: Path | io.BytesIO = buf
            else:
                src = img_path
    except Exception:
        return

    if iw <= 0 or ih <= 0:
        return

    scale = min(max_w / iw, avail_h / ih)
    draw_w = int(iw * scale)
    draw_h = int(ih * scale)
    draw_x = left + (max_w - draw_w) // 2
    draw_y = top + (avail_h - draw_h) // 2

    slide.shapes.add_picture(
        src if isinstance(src, io.BytesIO) else str(src),
        draw_x,
        draw_y,
        width=draw_w,
        height=draw_h,
    )

    if block.caption:
        cap = slide.shapes.add_textbox(left, top + avail_h + Cm(0.05), max_w, caption_h)
        tf = cap.text_frame
        tf.word_wrap = True
        p = tf.paragraphs[0]
        p.alignment = PP_ALIGN.CENTER
        r = p.add_run()
        r.text = block.caption
        r.font.name = DEFAULT_FONT
        r.font.size = Pt(9.5)
        r.font.color.rgb = MUTED_TEXT_RGB


def _read_shape_text_normalized(shape) -> str:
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


def _read_table_normalized(shape) -> list[list[str]]:
    if not getattr(shape, "has_table", False):
        return []
    return [[cell.text.strip() for cell in row.cells] for row in shape.table.rows]


def _patch_slide_with_blocks(slide, report: StandardizedReport, slide_obj: SectionSlide) -> None:
    """Update ONLY shapes whose content was actually edited, preserving untouched XML 100%."""
    blocks_by_sid = {
        b.shape_id: b for b in slide_obj.blocks if b.shape_id is not None
    }
    new_blocks = [b for b in slide_obj.blocks if b.shape_id is None]

    for shape in _iter_shapes_with_parent(slide.shapes):
        sid = getattr(shape, "shape_id", None)
        if sid in blocks_by_sid:
            blk = blocks_by_sid[sid]
            if blk.kind == "text" and blk.text is not None:
                if _read_shape_text_normalized(shape) != blk.text.strip():
                    _update_shape_text_preserving_style(shape, blk.text)
            elif blk.kind == "table" and blk.rows is not None:
                if _read_table_normalized(shape) != blk.rows:
                    _update_table_in_place(shape, blk.rows)

    # Append any newly added blocks (e.g. user added text/photo/table)
    if new_blocks:
        w_cm = report.slide_w_cm or SLIDE_W_CM
        h_cm = report.slide_h_cm or SLIDE_H_CM
        cur_y = Cm(h_cm * 0.62)
        for blk in new_blocks:
            if blk.kind == "text" and blk.text:
                tb = slide.shapes.add_textbox(Cm(1.0), cur_y, Cm(w_cm - 2.0), Cm(2.5))
                tf = tb.text_frame
                tf.word_wrap = True
                r = tf.paragraphs[0].add_run()
                r.text = blk.text
                r.font.name = DEFAULT_FONT
                r.font.size = Pt(11)
                r.font.color.rgb = DARK_TEXT_RGB
                cur_y += Cm(2.7)
            elif blk.kind == "image" and blk.image_id:
                _place_fitted_image(
                    slide,
                    report.session_id,
                    blk,
                    Cm(w_cm * 0.52),
                    Cm(h_cm * 0.25),
                    Cm(w_cm * 0.44),
                    Cm(h_cm * 0.65),
                )
            elif blk.kind == "table" and blk.rows:
                n_rows = len(blk.rows)
                n_cols = max((len(r) for r in blk.rows), default=1)
                tbl_shape = slide.shapes.add_table(
                    n_rows, n_cols, Cm(1.0), cur_y, Cm(w_cm * 0.48), Cm(3.2)
                )
                for r_i, rv in enumerate(blk.rows):
                    for c_i in range(n_cols):
                        tbl_shape.table.cell(r_i, c_i).text = rv[c_i] if c_i < len(rv) else ""
                cur_y += Cm(3.4)


def _cover(slide, report, draft):
    draw_cover(slide, report, draft, _iter_shapes_with_parent(slide.shapes))
    extras = [b for b in draft.blocks if not b.cover_role]
    _patch_slide_with_blocks(slide, report, draft.model_copy(update={"blocks": extras}))


def _export_preserving_source(source_path: Path, report: StandardizedReport) -> bytes:
    prs = Presentation(str(source_path))
    orig_slides = list(prs.slides)
    used_source_indices: set[int] = set()
    target_slides = []

    for section in report.sections:
        for slide_obj in section.slides:
            # Skip completely empty placeholder slides for missing sections unless it's Title
            if (
                section.status == "missing"
                and not slide_obj.template
                and not slide_obj.blocks
                and slide_obj.source_slide is None
                and section.section_id != SectionType.title
            ):
                continue

            src_idx = slide_obj.source_slide
            if src_idx is not None and 1 <= src_idx <= len(orig_slides):
                if src_idx not in used_source_indices:
                    used_source_indices.add(src_idx)
                    sl = orig_slides[src_idx - 1]
                else:
                    sl = _clone_slide(prs, orig_slides[src_idx - 1])
                if slide_obj is report.sections[0].slides[0]:
                    _cover(sl, report, slide_obj)
                else:
                    _patch_slide_with_blocks(sl, report, slide_obj)
                target_slides.append(sl)
            else:
                # Newly added slide in Section 5 or filled missing section:
                # clone an existing content slide shell if available, else blank
                blank_layout = min(prs.slide_layouts, key=lambda layout: len(layout.placeholders)) if slide_obj.template else orig_slides[-1].slide_layout
                sl = prs.slides.add_slide(blank_layout)
                _add_fallback_header_and_blocks(sl, section, slide_obj, report)
                target_slides.append(sl)

    # Reorder sldIdLst to contain ONLY target_slides in exact 7-section order
    sld_id_lst = prs.slides._sldIdLst
    id_by_part = {sl.part: sld_id for sl, sld_id in zip(prs.slides, list(sld_id_lst))}
    for sld_id in list(sld_id_lst):
        sld_id_lst.remove(sld_id)
    for sl in target_slides:
        if sl.part in id_by_part:
            sld_id_lst.append(id_by_part[sl.part])

    out = io.BytesIO()
    prs.save(out)
    return out.getvalue()


def _template_body(slide, report, draft):
    width, height = report.slide_w_cm, report.slide_h_cm
    from pptx.enum.shapes import MSO_SHAPE
    from pptx.enum.dml import MSO_LINE_DASH_STYLE
    from pptx.enum.text import MSO_ANCHOR
    import sys

    improvement = draft.template == "improvement"
    heading = "4. ĐỐI SÁCH CẢI TIẾN" if improvement else "5. ĐỐI SÁCH KIỂM SOÁT"
    badge = "Đối sách\ncải tiến" if improvement else "Đối sách\nkiểm soát"
    x = lambda n: Cm(width * n / 1340)
    y = lambda n: Cm(height * n / 754)
    slide._element.set("showMasterSp", "0")
    slide.background.fill.solid()
    slide.background.fill.fore_color.rgb = WHITE_RGB
    for placeholder in list(slide.placeholders):
        placeholder._element.getparent().remove(placeholder._element)

    def label(shape, text, size, color, align):
        frame = shape.text_frame
        frame.margin_top = frame.margin_bottom = frame.margin_left = frame.margin_right = 0
        frame.vertical_anchor = MSO_ANCHOR.MIDDLE
        frame.auto_size = MSO_AUTO_SIZE.NONE
        frame.word_wrap = False
        frame.text = text
        for paragraph in frame.paragraphs:
            paragraph.alignment = align
            paragraph.space_before = paragraph.space_after = Pt(0)
            paragraph.line_spacing = 1.0
            paragraph.font.name = DEFAULT_FONT
            paragraph.font.size = x(size)
            paragraph.font.bold = True
            paragraph.font.color.rgb = color

    for top in (23, 82):
        line = slide.shapes.add_connector(1, x(42), y(top), x(1298), y(top))
        line.shadow.inherit = False
        line.line.color.rgb = RGBColor.from_string("808080")
        line.line.width = x(1)
    label(slide.shapes.add_textbox(x(71), y(20), x(1220), y(58)),
          draft.subtitle or heading, 30, RGBColor(0, 0, 0), PP_ALIGN.LEFT)
    oval = slide.shapes.add_shape(MSO_SHAPE.OVAL, x(27), y(276), x(134), y(155))
    oval.shadow.inherit = False
    oval.fill.solid()
    oval.fill.fore_color.rgb = RGBColor.from_string("595959")
    oval.line.color.rgb = RGBColor.from_string("BFBFBF")
    oval.line.width = x(4)
    label(oval, badge, 22, WHITE_RGB, PP_ALIGN.CENTER)
    divider = slide.shapes.add_connector(1, x(180), y(93), x(179), y(705))
    divider.shadow.inherit = False
    divider.line.color.rgb = RGBColor.from_string("FFC000")
    divider.line.width = x(4)
    # sysDot with flat caps produces equal square marks and gaps.
    divider.line.dash_style = MSO_LINE_DASH_STYLE.ROUND_DOT
    divider._element.spPr.ln.set("cap", "flat")

    assets = Path(sys._MEIPASS) / "frontend_dist" if getattr(sys, "frozen", False) else Path(__file__).resolve().parents[2] / "frontend" / "public"
    logo = slide.shapes.add_picture(str(assets / "intops-reference.png"), x(1183), y(687), x(118), y(20))
    logo.crop_left, logo.crop_right = 1202/1372, 52/1372
    logo.crop_top, logo.crop_bottom = 695/771, 56/771
    logo.name = "INTOPS"

    columns = [0, 1] if any(b.column == 1 for b in draft.blocks) else [0]
    for index, col in enumerate(columns):
        left = width * (.153 + .413 * index)
        span = width * (.81 if len(columns) == 1 else .397)
        items = [b for b in draft.blocks if b.column == col]
        if not items:
            continue
        pitch = height * .76 / len(items)
        for i, block in enumerate(items):
            bounds = (Cm(left), Cm(height * .135 + i * pitch), Cm(span), Cm(pitch * .94))
            if block.kind == "image":
                _place_fitted_image(slide, report.session_id, block, *bounds)
            elif block.kind == "table" and block.rows and any(block.rows):
                table = slide.shapes.add_table(len(block.rows), max(map(len, block.rows)), *bounds).table
                for row, values in enumerate(block.rows):
                    for j, value in enumerate(values):
                        cell = table.cell(row, j)
                        cell.text = value
                        for paragraph in cell.text_frame.paragraphs:
                            paragraph.font.size = Pt(10)
            else:
                frame = slide.shapes.add_textbox(*bounds).text_frame
                frame.word_wrap = True
                frame.auto_size = MSO_AUTO_SIZE.TEXT_TO_FIT_SHAPE
                frame.text = block.text or ""
                for paragraph in frame.paragraphs:
                    paragraph.font.size = Pt(14)
                    paragraph.font.color.rgb = DARK_TEXT_RGB


def _add_fallback_header_and_blocks(
    slide, section: ReportSection, slide_obj: SectionSlide, report: StandardizedReport
) -> None:
    w_cm = report.slide_w_cm or SLIDE_W_CM
    if slide_obj is report.sections[0].slides[0]:
        _cover(slide, report, slide_obj)
        return
    if slide_obj.template:
        _template_body(slide, report, slide_obj)
        return
    banner = slide.shapes.add_shape(1, Cm(0), Cm(0), Cm(w_cm), Cm(1.4))
    banner.fill.solid()
    banner.fill.fore_color.rgb = PRIMARY_RGB
    banner.line.fill.background()
    p = banner.text_frame.paragraphs[0]
    r = p.add_run()
    r.text = section.title
    r.font.name = DEFAULT_FONT
    r.font.size = Pt(14)
    r.font.bold = True
    r.font.color.rgb = WHITE_RGB

    _patch_slide_with_blocks(
        slide,
        report,
        SectionSlide(
            id=slide_obj.id,
            subtitle=slide_obj.subtitle,
            blocks=[b.model_copy(update={"shape_id": None}) for b in slide_obj.blocks],
        ),
    )


def _export_standalone_fallback(report: StandardizedReport) -> bytes:
    prs = Presentation()
    prs.slide_width = Cm(report.slide_w_cm or SLIDE_W_CM)
    prs.slide_height = Cm(report.slide_h_cm or SLIDE_H_CM)
    for section in report.sections:
        for slide_obj in section.slides:
            sl = prs.slides.add_slide(prs.slide_layouts[6])
            _add_fallback_header_and_blocks(sl, section, slide_obj, report)
    out = io.BytesIO()
    prs.save(out)
    return out.getvalue()


def export_report_to_pptx(report: StandardizedReport) -> bytes:
    if not any(b.cover_role == "heading" for b in report.sections[0].slides[0].blocks):
        report = report.model_copy(deep=True)
        prepare_cover(report)
    try:
        source_path = get_source_pptx_path(report.session_id)
        return _export_preserving_source(source_path, report)
    except FileNotFoundError:
        return _export_standalone_fallback(report)
