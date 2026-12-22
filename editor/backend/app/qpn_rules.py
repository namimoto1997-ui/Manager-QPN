from __future__ import annotations

import json
import os
from pathlib import Path

from .models import RuleItem, SectionType
from .storage import get_sessions_root

# Extracted from real QPN reports (Tháng 11.zip — Dreamtech / DRT A185)
CANONICAL_FONT = "Times New Roman"
BODY_FONT_SIZE_PT = 12.0
BANNER_FONT_SIZE_PT = 16.0
TITLE_FONT_SIZE_PT = 24.0

BANNER_MAX_Y_CM = 2.4
BANNER_MIN_W_CM = 10.0
PILL_MAX_LEN = 38
PILL_MAX_X_CM = 6.5

BANNER_RULES: list[tuple[str, SectionType, float]] = [
    ("1. hiện trạng", SectionType.current_status, 10.0),
    ("1. nguyên nhân", SectionType.root_cause, 10.0),
    ("2. phương pháp xử lý tạm thời", SectionType.temporary_action, 10.0),
    ("2. xử lý tạm thời", SectionType.temporary_action, 10.0),
    ("3. cải tiến trong sản xuất", SectionType.improvement, 10.0),
    ("3. cải tiến trong sản xất", SectionType.improvement, 10.0),
    ("3. đối sách cải tiến công đoạn sản xuất", SectionType.improvement, 10.0),
    ("3. cải tiến trong kiểm tra", SectionType.control_measure, 10.0),
    ("4. cải tiến trong kiểm tra", SectionType.control_measure, 10.0),
    ("4. đối sách kiểm soát", SectionType.control_measure, 10.0),
    ("4. hiệu quả cải tiến và đối sách lâu dài", SectionType.effectiveness, 10.0),
    ("5. hiệu quả cải tiến và đối sách lâu dài", SectionType.effectiveness, 10.0),
    ("5. phân tích hiệu quả sau cải tiến", SectionType.effectiveness, 10.0),
]

PILL_RULES: list[tuple[str, SectionType, float]] = [
    ("hiện trạng", SectionType.current_status, 9.0),
    ("nguyên nhân", SectionType.root_cause, 9.0),
    ("xử lý tạm thời", SectionType.temporary_action, 9.0),
    ("xử lí tạm thời", SectionType.temporary_action, 9.0),
    ("cải tiến trong sản xuất", SectionType.improvement, 9.0),
    ("cải tiến trong sản xất", SectionType.improvement, 9.0),
    ("trước cải tiến", SectionType.improvement, 6.0),
    ("sau cải tiến", SectionType.improvement, 6.0),
    ("cải tiến trong kiểm tra", SectionType.control_measure, 9.0),
    ("hiệu quả cải tiến", SectionType.effectiveness, 9.0),
    ("đối sách lâu dài", SectionType.effectiveness, 9.0),
]


def get_rules_path() -> Path:
    custom = os.environ.get("QPN_RULES_PATH")
    if custom:
        return Path(custom)
    return get_sessions_root().parent / "rules.json"


def default_rules() -> list[RuleItem]:
    items: list[RuleItem] = []
    for idx, (pat, sec, w) in enumerate(BANNER_RULES, start=1):
        items.append(
            RuleItem(
                id=f"banner-{idx}",
                match_type="banner",
                pattern=pat,
                target_section=sec,
                weight=w,
                enabled=True,
            )
        )
    for idx, (pat, sec, w) in enumerate(PILL_RULES, start=1):
        items.append(
            RuleItem(
                id=f"pill-{idx}",
                match_type="pill",
                pattern=pat,
                target_section=sec,
                weight=w,
                enabled=True,
            )
        )
    return items


def load_rules() -> list[RuleItem]:
    path = get_rules_path()
    if not path.is_file():
        return default_rules()
    try:
        raw = json.loads(path.read_text(encoding="utf-8"))
        return [RuleItem.model_validate(item) for item in raw]
    except Exception:
        return default_rules()


def save_rules(rules: list[RuleItem]) -> list[RuleItem]:
    path = get_rules_path()
    path.parent.mkdir(parents=True, exist_ok=True)
    payload = [r.model_dump(mode="json") for r in rules]
    path.write_text(json.dumps(payload, ensure_ascii=False, indent=2), encoding="utf-8")
    return rules
