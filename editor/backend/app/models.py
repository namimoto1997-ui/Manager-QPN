from __future__ import annotations

import uuid
from enum import Enum
from typing import Literal, Optional

from pydantic import BaseModel, Field, model_validator


class SectionType(str, Enum):
    title = "title"
    current_status = "current_status"
    root_cause = "root_cause"
    temporary_action = "temporary_action"
    improvement = "improvement"
    control_measure = "control_measure"
    effectiveness = "effectiveness"


SECTION_ORDER: list[tuple[SectionType, int, str]] = [
    (SectionType.title, 1, "1. Trang tiêu đề"),
    (SectionType.current_status, 2, "2. Hiện trạng: Ảnh QPN"),
    (SectionType.root_cause, 3, "3. Nguyên nhân"),
    (SectionType.temporary_action, 4, "4. Phương pháp xử lí tạm thời"),
    (SectionType.improvement, 5, "5. Nội dung cải tiến"),
    (SectionType.control_measure, 6, "6. Đối sách kiểm soát"),
    (SectionType.effectiveness, 7, "7. Hiệu quả cải tiến"),
]

SECTION_TITLE_MAP: dict[SectionType, str] = {s: t for s, _, t in SECTION_ORDER}
SECTION_INDEX_MAP: dict[SectionType, int] = {s: o for s, o, _ in SECTION_ORDER}


class ContentBlock(BaseModel):
    cover_role: Optional[Literal["heading", "approval", "merged_defect"]] = None
    column: Literal[0, 1] = 0
    id: str = Field(default_factory=lambda: str(uuid.uuid4()))
    kind: Literal["text", "image", "table"]
    text: Optional[str] = None
    image_id: Optional[str] = None
    image_url: Optional[str] = None
    caption: Optional[str] = None
    rows: Optional[list[list[str]]] = None
    source_slide: Optional[int] = Field(default=None, ge=1)
    shape_id: Optional[int] = None
    x: float = 0.0
    y: float = 0.0
    w: float = 0.0
    h: float = 0.0
    fill_hex: Optional[str] = None
    text_hex: Optional[str] = None
    font_size: Optional[float] = None
    bold: bool = False
    confidence: float = Field(default=1.0, ge=0.0, le=1.0)
    language_hint: Optional[str] = None


class SectionSlide(BaseModel):
    template: Optional[Literal["improvement", "control_measure"]] = None
    id: str = Field(default_factory=lambda: str(uuid.uuid4()))
    subtitle: str = ""
    source_slide: Optional[int] = Field(default=None, ge=1)
    preview_image_url: Optional[str] = None
    preview_dirty: bool = False
    blocks: list[ContentBlock] = Field(default_factory=list)


class ReportSection(BaseModel):
    section_id: SectionType
    order: int = Field(ge=1, le=7)
    title: str
    status: Literal["populated", "missing", "needs_review", "edited"] = "missing"
    slides: list[SectionSlide] = Field(default_factory=lambda: [SectionSlide()], min_length=1)


class ReportMetadata(BaseModel):
    report_title: str = ""
    model_name: str = ""
    defect_name: str = ""
    supplier: str = ""
    report_date: str = ""
    issue_code: str = ""


class StandardizedReport(BaseModel):
    session_id: str
    source_filename: str
    classifier_mode: Literal["offline", "online"] = "offline"
    slide_w_cm: float = 25.4
    slide_h_cm: float = 14.3
    metadata: ReportMetadata = Field(default_factory=ReportMetadata)
    sections: list[ReportSection] = Field(min_length=7, max_length=7)
    unassigned_blocks: list[ContentBlock] = Field(default_factory=list)

    @model_validator(mode="after")
    def validate_sections_order(self) -> "StandardizedReport":
        expected = [s for s, _, _ in SECTION_ORDER]
        actual = [sec.section_id for sec in self.sections]
        if actual != expected:
            raise ValueError(f"sections must match fixed order {expected}, got {actual}")
        return self


class SourceSummary(BaseModel):
    session_id: str
    filename: str
    size_bytes: int
    slide_count: int
    image_count: int
    table_count: int
    has_korean: bool = False


class StandardizeRequest(BaseModel):
    mode: Literal["offline", "online"] = "offline"
    api_key: Optional[str] = None
    api_base_url: Optional[str] = None
    model: Optional[str] = None


class TranslateRequest(BaseModel):
    text: str = Field(min_length=1)
    target_lang: str = "vi"
    api_key: Optional[str] = None
    api_base_url: Optional[str] = None
    model: Optional[str] = None


class TranslateResponse(BaseModel):
    translated_text: str
    used_online: bool


class RuleItem(BaseModel):
    id: str = Field(default_factory=lambda: str(uuid.uuid4()))
    match_type: Literal["banner", "pill", "keyword"] = "keyword"
    pattern: str = Field(min_length=1)
    target_section: SectionType
    weight: float = Field(default=4.0, ge=0.5, le=20.0)
    enabled: bool = True


class ExtractedShape(BaseModel):
    kind: Literal["text", "image", "table"]
    shape_id: Optional[int] = None
    text: Optional[str] = None
    image_id: Optional[str] = None
    image_url: Optional[str] = None
    rows: Optional[list[list[str]]] = None
    x: float = 0.0
    y: float = 0.0
    w: float = 0.0
    h: float = 0.0
    fill_hex: Optional[str] = None
    text_hex: Optional[str] = None
    font_size: Optional[float] = None
    bold: bool = False
    language_hint: Optional[str] = None


class ExtractedSlide(BaseModel):
    slide_number: int
    shapes: list[ExtractedShape] = Field(default_factory=list)


class ExtractedPresentation(BaseModel):
    filename: str
    slide_w_cm: float = 25.4
    slide_h_cm: float = 14.3
    slides: list[ExtractedSlide] = Field(default_factory=list)
    image_count: int = 0
    table_count: int = 0
    has_korean: bool = False
