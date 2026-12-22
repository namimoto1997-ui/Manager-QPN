from __future__ import annotations

import json
import re
from typing import Optional

import httpx

from .models import (
    SECTION_ORDER,
    SECTION_TITLE_MAP,
    ContentBlock,
    ExtractedPresentation,
    ExtractedShape,
    ExtractedSlide,
    ReportMetadata,
    ReportSection,
    SectionSlide,
    SectionType,
    StandardizedReport,
)
from .qpn_rules import (
    BANNER_MAX_Y_CM,
    BANNER_MIN_W_CM,
    PILL_MAX_LEN,
    PILL_MAX_X_CM,
    load_rules,
)

LOW_CONFIDENCE_THRESHOLD = 0.45

SECTION_KEYWORDS: dict[SectionType, list[tuple[str, float]]] = {
    SectionType.title: [
        ("đối sách cải tiến", 2.0),
        ("báo cáo đối sách", 2.0),
        ("model", 0.8),
        ("개선 대책", 1.5),
    ],
    SectionType.current_status: [
        ("hiện trạng", 3.0),
        ("현황", 3.0),
        ("ảnh qpn", 3.0),
        ("qpn", 2.0),
        ("tình trạng lỗi", 2.5),
        ("phát sinh lỗi", 2.2),
        ("tỷ lệ lỗi", 1.8),
        ("hiện tượng", 2.0),
        ("불량", 1.8),
        ("defect", 1.5),
    ],
    SectionType.root_cause: [
        ("nguyên nhân", 3.2),
        ("원인", 3.2),
        ("root cause", 3.0),
        ("phân tích nguyên nhân", 3.5),
        ("5why", 2.5),
        ("4m", 2.0),
        ("nguyên do", 2.5),
        ("tại sao", 1.5),
    ],
    SectionType.temporary_action: [
        ("tạm thời", 3.5),
        ("xử lý tạm", 3.5),
        ("xử lí tạm", 3.5),
        ("임시", 3.2),
        ("temporary", 3.0),
        ("khoanh vùng", 2.2),
        ("sàng lọc", 2.2),
        ("sorting", 2.0),
        ("tồn kho", 1.8),
        ("containment", 2.5),
    ],
    SectionType.improvement: [
        ("nội dung cải tiến", 3.5),
        ("đối sách cải tiến", 2.8),
        ("cải tiến trong sản xuất", 3.5),
        ("cải tiến trong sản xất", 3.5),
        ("công đoạn sản xuất", 2.8),
        ("개선", 2.5),
        ("before", 1.5),
        ("after", 1.5),
        ("trước cải tiến", 2.2),
        ("sau cải tiến", 1.8),
        ("khắc phục", 2.0),
        ("biện pháp cải tiến", 3.0),
    ],
    SectionType.control_measure: [
        ("đối sách kiểm soát", 3.8),
        ("kiểm soát", 3.0),
        ("cải tiến trong kiểm tra", 3.2),
        ("công đoạn kiểm tra", 3.0),
        ("관리", 2.5),
        ("검사", 2.2),
        ("check sheet", 2.0),
        ("tiêu chuẩn kiểm tra", 2.5),
        ("pqc", 1.8),
        ("iqc", 1.8),
        ("oqc", 1.8),
    ],
    SectionType.effectiveness: [
        ("hiệu quả cải tiến", 3.8),
        ("hiệu quả", 3.2),
        ("phân tích hiệu quả", 3.5),
        ("효과", 3.2),
        ("đối sách lâu dài", 2.5),
        ("quản lí sau này", 2.5),
        ("quản lý sau này", 2.5),
        ("kết quả sau cải tiến", 2.8),
        ("theo dõi", 1.8),
    ],
}


def _score_text(text: str) -> dict[SectionType, float]:
    low = text.lower()
    scores: dict[SectionType, float] = {s: 0.0 for s, _, _ in SECTION_ORDER}
    for sec, kws in SECTION_KEYWORDS.items():
        for kw, weight in kws:
            if kw in low:
                scores[sec] += weight
    return scores


def _extract_metadata(extracted: ExtractedPresentation, source_filename: str) -> ReportMetadata:
    slide1_texts = []
    if extracted.slides:
        slide1_texts = [sh.text for sh in extracted.slides[0].shapes if sh.kind == "text" and sh.text]
    joined = " | ".join(slide1_texts)
    combined = f"{source_filename} {joined}"

    model_match = re.search(r"\b([AF]\d{3}|DX\d{3}|[A-Z]{1,2}\d{3,4})\b", combined, re.IGNORECASE)
    date_match = re.search(r"(\d{1,2}[./-]\d{1,2}(?:[./-]\d{2,4})?)", combined)
    code_match = re.search(r"(\d{6,9}(?:-VOC)?)", combined, re.IGNORECASE)
    supplier_match = re.search(r"\b(Dreamtech|DRT|K\s*Tech|IQC\s*SEV|SEV)\b", combined, re.IGNORECASE)

    defect = ""
    defect_match = re.search(r"lỗi\s+([^\n.(]+)", combined, re.IGNORECASE)
    if defect_match:
        defect = defect_match.group(1).strip(" ,-_")

    report_title = slide1_texts[0] if slide1_texts else source_filename.rsplit(".", 1)[0]
    return ReportMetadata(
        report_title=report_title[:200],
        model_name=model_match.group(1).upper() if model_match else "",
        defect_name=defect[:120],
        supplier=supplier_match.group(1).strip() if supplier_match else "",
        report_date=date_match.group(1) if date_match else "",
        issue_code=code_match.group(1) if code_match else "",
    )


def _shape_to_block(shape: ExtractedShape, slide_num: int, confidence: float) -> ContentBlock:
    return ContentBlock(
        kind=shape.kind,
        text=shape.text,
        image_id=shape.image_id,
        image_url=shape.image_url,
        rows=shape.rows,
        source_slide=slide_num,
        shape_id=shape.shape_id,
        x=shape.x,
        y=shape.y,
        w=shape.w,
        h=shape.h,
        fill_hex=shape.fill_hex,
        text_hex=shape.text_hex,
        font_size=shape.font_size,
        bold=shape.bold,
        confidence=round(min(max(confidence, 0.0), 1.0), 2),
        language_hint=shape.language_hint,
    )


def _is_merged_banner(text: str) -> bool:
    low = text.lower()
    return ("hiện trạng" in low and "nguyên nhân" in low) and len(text) < 90


def _classify_slide_offline(
    slide: ExtractedSlide, total_slides: int
) -> tuple[SectionType, float, bool]:
    """Return (primary_section, confidence, is_merged_status_and_cause)."""
    if slide.slide_number == 1:
        return SectionType.title, 0.98, False

    active_rules = [r for r in load_rules() if r.enabled]
    banner_rules = [r for r in active_rules if r.match_type == "banner"]
    pill_rules = [r for r in active_rules if r.match_type == "pill"]
    keyword_rules = [r for r in active_rules if r.match_type == "keyword"]

    structural_scores: dict[SectionType, float] = {s: 0.0 for s, _, _ in SECTION_ORDER}
    for sh in slide.shapes:
        if sh.kind != "text" or not sh.text:
            continue
        low = sh.text.strip().lower()
        if sh.y <= BANNER_MAX_Y_CM and sh.w >= BANNER_MIN_W_CM:
            for r in banner_rules:
                if r.pattern.lower() in low:
                    structural_scores[r.target_section] += r.weight
        if len(low) <= PILL_MAX_LEN and sh.x <= PILL_MAX_X_CM:
            for r in pill_rules:
                pat = r.pattern.lower()
                if pat == low or pat in low:
                    structural_scores[r.target_section] += r.weight

    non_banner_texts = [
        sh.text
        for sh in slide.shapes
        if sh.kind == "text" and sh.text and not _is_merged_banner(sh.text)
    ]
    all_text = "\n".join(non_banner_texts)
    if not all_text.strip():
        if slide.slide_number == 2:
            return SectionType.current_status, 0.55, False
        return SectionType.improvement, 0.35, False

    scores = _score_text(all_text)
    low_all = all_text.lower()
    for r in keyword_rules:
        if r.pattern.lower() in low_all:
            scores[r.target_section] += r.weight
    for sec, val in structural_scores.items():
        scores[sec] += val

    # Check if slide has explicit single-section pill (Hiện trạng XOR Nguyên nhân)
    has_status_pill = structural_scores[SectionType.current_status] >= 9.0
    has_cause_pill = structural_scores[SectionType.root_cause] >= 9.0
    if has_cause_pill and not has_status_pill:
        return SectionType.root_cause, 0.97, False
    if has_status_pill and not has_cause_pill:
        return SectionType.current_status, 0.97, False

    has_status = scores[SectionType.current_status] >= 2.0
    has_cause = scores[SectionType.root_cause] >= 2.0

    # True merged slide: both Hiện trạng AND Nguyên nhân appear in non-banner content
    if has_status and has_cause:
        return SectionType.current_status, 0.92, True

    if total_slides >= 5:
        ratio = slide.slide_number / total_slides
        if slide.slide_number == 2:
            scores[SectionType.current_status] += 0.6
        elif ratio >= 0.85:
            scores[SectionType.effectiveness] += 0.5
        elif 0.4 <= ratio <= 0.75:
            scores[SectionType.improvement] += 0.4

    scores.pop(SectionType.title, None)
    best_sec = max(scores, key=lambda k: scores[k])
    best_score = scores[best_sec]

    if best_score < 0.8:
        return best_sec, 0.35, False

    conf = min(0.96, 0.55 + (best_score / 8.0))
    return best_sec, conf, False


def _split_merged_status_cause_slide(
    slide: ExtractedSlide,
) -> tuple[list[ContentBlock], list[ContentBlock]]:
    """Split shapes of a merged Hiện trạng & Nguyên nhân slide into Section 2 and Section 3."""
    status_blocks: list[ContentBlock] = []
    cause_blocks: list[ContentBlock] = []

    cause_header_y: Optional[float] = None
    for sh in slide.shapes:
        if sh.kind == "text" and sh.text:
            low = sh.text.lower()
            if ("nguyên nhân" in low or "원인" in low) and "hiện trạng" not in low:
                if cause_header_y is None or sh.y < cause_header_y:
                    cause_header_y = sh.y

    for sh in slide.shapes:
        if sh.kind == "text" and sh.text:
            if _is_merged_banner(sh.text):
                continue
            sc = _score_text(sh.text)
            if sc[SectionType.root_cause] > sc[SectionType.current_status]:
                cause_blocks.append(_shape_to_block(sh, slide.slide_number, 0.88))
            elif sc[SectionType.current_status] > sc[SectionType.root_cause]:
                status_blocks.append(_shape_to_block(sh, slide.slide_number, 0.88))
            elif cause_header_y is not None and sh.y >= cause_header_y:
                cause_blocks.append(_shape_to_block(sh, slide.slide_number, 0.78))
            else:
                status_blocks.append(_shape_to_block(sh, slide.slide_number, 0.78))
        elif sh.kind == "image":
            if cause_header_y is not None and sh.y >= cause_header_y + 0.5:
                cause_blocks.append(_shape_to_block(sh, slide.slide_number, 0.75))
            else:
                status_blocks.append(_shape_to_block(sh, slide.slide_number, 0.85))
        elif sh.kind == "table":
            if cause_header_y is not None and sh.y >= cause_header_y:
                cause_blocks.append(_shape_to_block(sh, slide.slide_number, 0.78))
            else:
                status_blocks.append(_shape_to_block(sh, slide.slide_number, 0.78))

    return status_blocks, cause_blocks


def classify_offline(
    extracted: ExtractedPresentation, session_id: str, source_filename: str
) -> StandardizedReport:
    metadata = _extract_metadata(extracted, source_filename)
    section_slides: dict[SectionType, list[SectionSlide]] = {
        s: [] for s, _, _ in SECTION_ORDER
    }
    unassigned: list[ContentBlock] = []

    total = len(extracted.slides)
    for slide in extracted.slides:
        primary_sec, conf, is_merged = _classify_slide_offline(slide, total)

        if is_merged:
            st_blocks, ca_blocks = _split_merged_status_cause_slide(slide)
            if st_blocks:
                section_slides[SectionType.current_status].append(
                    SectionSlide(
                        subtitle="Hiện trạng",
                        source_slide=slide.slide_number,
                        blocks=st_blocks,
                    )
                )
            if ca_blocks:
                section_slides[SectionType.root_cause].append(
                    SectionSlide(
                        subtitle="Nguyên nhân",
                        source_slide=slide.slide_number,
                        blocks=ca_blocks,
                    )
                )
            continue

        if conf < LOW_CONFIDENCE_THRESHOLD:
            for sh in slide.shapes:
                unassigned.append(_shape_to_block(sh, slide.slide_number, conf))
            continue

        blocks = [_shape_to_block(sh, slide.slide_number, conf) for sh in slide.shapes]
        if blocks:
            subtitle = next(
                (b.text.splitlines()[0][:80] for b in blocks if b.kind == "text" and b.text),
                SECTION_TITLE_MAP[primary_sec],
            )
            section_slides[primary_sec].append(
                SectionSlide(
                    subtitle=subtitle,
                    source_slide=slide.slide_number,
                    blocks=blocks,
                )
            )

    sections: list[ReportSection] = []
    for sec_type, order, title in SECTION_ORDER:
        slides_for_sec = section_slides[sec_type]
        if not slides_for_sec:
            sections.append(
                ReportSection(
                    section_id=sec_type,
                    order=order,
                    title=title,
                    status="missing",
                    slides=[SectionSlide(subtitle=title, blocks=[])],
                )
            )
        elif sec_type == SectionType.improvement:
            sections.append(
                ReportSection(
                    section_id=sec_type,
                    order=order,
                    title=title,
                    status="populated",
                    slides=slides_for_sec,
                )
            )
        else:
            all_blocks = [b for sl in slides_for_sec for b in sl.blocks]
            min_conf = min((b.confidence for b in all_blocks), default=1.0)
            status = "needs_review" if min_conf < 0.6 else "populated"
            sections.append(
                ReportSection(
                    section_id=sec_type,
                    order=order,
                    title=title,
                    status=status,
                    slides=slides_for_sec,
                )
            )

    return StandardizedReport(
        session_id=session_id,
        source_filename=source_filename,
        classifier_mode="offline",
        slide_w_cm=extracted.slide_w_cm,
        slide_h_cm=extracted.slide_h_cm,
        metadata=metadata,
        sections=sections,
        unassigned_blocks=unassigned,
    )


async def classify_online_with_fallback(
    extracted: ExtractedPresentation,
    session_id: str,
    source_filename: str,
    api_key: Optional[str],
    api_base_url: Optional[str] = None,
    model: Optional[str] = None,
) -> tuple[StandardizedReport, bool]:
    """Attempt online LLM slide classification; fall back cleanly to offline on any error."""
    base_report = classify_offline(extracted, session_id, source_filename)
    if not api_key or not api_key.strip():
        return base_report, False

    endpoint = (api_base_url or "https://api.openai.com/v1").rstrip("/") + "/chat/completions"
    model_name = model or "gpt-4o-mini"

    slide_summaries = []
    for sl in extracted.slides:
        texts = [sh.text[:250] for sh in sl.shapes if sh.kind == "text" and sh.text]
        slide_summaries.append(
            {
                "slide_number": sl.slide_number,
                "text_snippets": texts[:8],
                "image_count": sum(1 for sh in sl.shapes if sh.kind == "image"),
                "table_count": sum(1 for sh in sl.shapes if sh.kind == "table"),
            }
        )

    prompt = (
        "Classify each PowerPoint slide into one of the 7 QPN report sections: "
        "title, current_status, root_cause, temporary_action, improvement, control_measure, effectiveness. "
        "Return strict JSON: {\"slides\": [{\"slide_number\": 1, \"section\": \"title\"}]}.\n"
        f"Slides: {json.dumps(slide_summaries, ensure_ascii=False)}"
    )

    try:
        async with httpx.AsyncClient(timeout=15.0) as client:
            resp = await client.post(
                endpoint,
                headers={"Authorization": f"Bearer {api_key.strip()}"},
                json={
                    "model": model_name,
                    "messages": [{"role": "user", "content": prompt}],
                    "temperature": 0.0,
                    "response_format": {"type": "json_object"},
                },
            )
            resp.raise_for_status()
            content = resp.json()["choices"][0]["message"]["content"]
            parsed = json.loads(content)
            mapping = {
                int(item["slide_number"]): SectionType(item["section"])
                for item in parsed.get("slides", [])
                if item.get("section") in SECTION_TITLE_MAP
            }
    except Exception:
        return base_report, False

    if not mapping:
        return base_report, False

    section_slides: dict[SectionType, list[SectionSlide]] = {
        s: [] for s, _, _ in SECTION_ORDER
    }
    for slide in extracted.slides:
        sec = mapping.get(slide.slide_number)
        if not sec:
            continue
        blocks = [_shape_to_block(sh, slide.slide_number, 0.92) for sh in slide.shapes]
        if blocks:
            section_slides[sec].append(
                SectionSlide(
                    subtitle=SECTION_TITLE_MAP[sec],
                    source_slide=slide.slide_number,
                    blocks=blocks,
                )
            )

    sections: list[ReportSection] = []
    for sec_type, order, title in SECTION_ORDER:
        slides_for_sec = section_slides[sec_type]
        if not slides_for_sec:
            sections.append(
                ReportSection(
                    section_id=sec_type,
                    order=order,
                    title=title,
                    status="missing",
                    slides=[SectionSlide(subtitle=title, blocks=[])],
                )
            )
        elif sec_type == SectionType.improvement:
            sections.append(
                ReportSection(
                    section_id=sec_type,
                    order=order,
                    title=title,
                    status="populated",
                    slides=slides_for_sec,
                )
            )
        else:
            merged_blocks = [b for sl in slides_for_sec for b in sl.blocks]
            sections.append(
                ReportSection(
                    section_id=sec_type,
                    order=order,
                    title=title,
                    status="populated",
                    slides=[
                        SectionSlide(
                            subtitle=title,
                            source_slide=slides_for_sec[0].source_slide,
                            blocks=merged_blocks,
                        )
                    ],
                )
            )

    return (
        StandardizedReport(
            session_id=session_id,
            source_filename=source_filename,
            classifier_mode="online",
            slide_w_cm=extracted.slide_w_cm,
            slide_h_cm=extracted.slide_h_cm,
            metadata=base_report.metadata,
            sections=sections,
            unassigned_blocks=[],
        ),
        True,
    )


async def translate_text_optional(
    text: str,
    target_lang: str,
    api_key: Optional[str],
    api_base_url: Optional[str] = None,
    model: Optional[str] = None,
) -> tuple[str, bool]:
    if not api_key or not api_key.strip():
        return text, False

    endpoint = (api_base_url or "https://api.openai.com/v1").rstrip("/") + "/chat/completions"
    model_name = model or "gpt-4o-mini"
    try:
        async with httpx.AsyncClient(timeout=15.0) as client:
            resp = await client.post(
                endpoint,
                headers={"Authorization": f"Bearer {api_key.strip()}"},
                json={
                    "model": model_name,
                    "messages": [
                        {
                            "role": "system",
                            "content": f"Translate technical manufacturing QPN text accurately to {target_lang}. Return only the translation.",
                        },
                        {"role": "user", "content": text},
                    ],
                    "temperature": 0.1,
                },
            )
            resp.raise_for_status()
            translated = resp.json()["choices"][0]["message"]["content"].strip()
            return (translated or text), True
    except Exception:
        return text, False
