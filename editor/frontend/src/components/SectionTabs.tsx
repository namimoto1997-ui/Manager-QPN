import React from "react";
import type { ReportSection, SectionStatus, SectionType } from "../types/report";

interface Props {
  sections: ReportSection[];
  activeSectionId: SectionType;
  onSelect: (sectionId: SectionType) => void;
}

const STATUS_BADGE: Record<
  SectionStatus,
  { label: string; bg: string; color: string }
> = {
  populated: { label: "Có dữ liệu", bg: "var(--success-soft)", color: "var(--success)" },
  edited: { label: "Đã sửa", bg: "var(--primary-soft)", color: "var(--primary)" },
  needs_review: { label: "Cần rà soát", bg: "var(--warning-soft)", color: "var(--warning)" },
  missing: { label: "Thiếu", bg: "var(--destructive-soft)", color: "var(--destructive)" },
};

export const SectionTabs: React.FC<Props> = ({
  sections,
  activeSectionId,
  onSelect,
}) => {
  const completedCount = sections.filter((s) => s.status !== "missing").length;

  const handleKeyDown = (e: React.KeyboardEvent, idx: number) => {
    if (e.key === "ArrowDown" || e.key === "ArrowRight") {
      e.preventDefault();
      const next = sections[(idx + 1) % sections.length];
      onSelect(next.section_id);
    } else if (e.key === "ArrowUp" || e.key === "ArrowLeft") {
      e.preventDefault();
      const prev = sections[(idx - 1 + sections.length) % sections.length];
      onSelect(prev.section_id);
    }
  };

  return (
    <div className="qpn-card" style={{ padding: "12px" }}>
      <div
        style={{
          display: "flex",
          justifyContent: "space-between",
          alignItems: "center",
          marginBottom: "8px",
          fontSize: "12px",
        }}
      >
        <span style={{ fontWeight: 700, color: "var(--color-foreground)" }}>
          Cấu trúc 7 mục chuẩn
        </span>
        <span style={{ fontWeight: 700, color: "var(--color-primary)" }}>
          {completedCount}/7 hoàn thiện
        </span>
      </div>

      <div
        style={{
          height: "6px",
          borderRadius: "999px",
          background: "var(--color-muted)",
          overflow: "hidden",
          marginBottom: "10px",
        }}
      >
        <div
          style={{
            height: "100%",
            width: `${Math.round((completedCount / 7) * 100)}%`,
            background: "var(--color-primary)",
            transition: "width 240ms ease",
          }}
        />
      </div>

      <div
        role="tablist"
        aria-label="7 mục báo cáo QPN"
        style={{
          display: "flex",
          flexDirection: "column",
          gap: "6px",
        }}
      >
        {sections.map((sec, idx) => {
          const active = sec.section_id === activeSectionId;
          const badge = STATUS_BADGE[sec.status];
          const cleanLabel = ["Tiêu đề","Hiện trạng","Nguyên nhân","Tạm thời","Cải tiến","Kiểm soát","Hiệu quả"][idx];
          return (
            <button
              key={sec.section_id}
              role="tab"
              aria-label={sec.title}
              aria-selected={active}
              type="button"
              onClick={() => onSelect(sec.section_id)}
              onKeyDown={(e) => handleKeyDown(e, idx)}
              style={{
                display: "flex",
                alignItems: "center",
                justifyContent: "space-between",
                gap: "8px",
                width: "100%",
                padding: "9px 10px",
                borderRadius: "8px",
                border: `1px solid ${active ? "var(--color-primary)" : "transparent"}`,
                background: active ? "var(--color-primary-soft)" : "var(--color-surface-alt)",
                color: active ? "var(--color-primary-hover)" : "var(--color-foreground)",
                fontWeight: active ? 700 : 500,
                fontSize: "13px",
                textAlign: "left",
                cursor: "pointer",
                transition: "all 150ms ease",
              }}
            >
              <span
                style={{
                  display: "flex",
                  alignItems: "center",
                  gap: "8px",
                  minWidth: 0,
                  flex: 1,
                }}
              >
                <span
                  style={{
                    width: "22px",
                    height: "22px",
                    borderRadius: "6px",
                    background: active ? "var(--color-primary)" : "var(--color-muted)",
                    color: active ? "#ffffff" : "var(--color-foreground)",
                    fontSize: "11px",
                    fontWeight: 700,
                    display: "inline-flex",
                    alignItems: "center",
                    justifyContent: "center",
                    flexShrink: 0,
                  }}
                >
                  {sec.order}
                </span>
                <span
                  title={sec.title}
                  style={{
                    overflow: "hidden",
                    textOverflow: "ellipsis",
                    whiteSpace: "nowrap",
                  }}
                >
                  {cleanLabel}
                  {sec.section_id === "improvement" ? ` (${sec.slides.length})` : ""}
                </span>
              </span>
              <span
                style={{
                  flexShrink: 0,
                  fontSize: "11px",
                  padding: "2px 7px",
                  borderRadius: "999px",
                  background: badge.bg,
                  color: badge.color,
                  fontWeight: 600,
                }}
              >
                {badge.label}
              </span>
            </button>
          );
        })}
      </div>
    </div>
  );
};
