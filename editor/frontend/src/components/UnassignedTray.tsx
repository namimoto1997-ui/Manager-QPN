import React from "react";
import { Trash2, ArrowRightLeft } from "lucide-react";
import type { ContentBlock, SectionType } from "../types/report";

interface Props {
  blocks: ContentBlock[];
  sectionTitles: { section_id: SectionType; title: string }[];
  onAssignBlock: (blockId: string, targetSectionId: SectionType) => void;
  onDeleteBlock: (blockId: string) => void;
}

export const UnassignedTray: React.FC<Props> = ({
  blocks,
  sectionTitles,
  onAssignBlock,
  onDeleteBlock,
}) => {
  if (blocks.length === 0) return null;

  return (
    <div
      style={{
        background: "var(--color-warning-soft)",
        border: "1px solid #fcd34d",
        borderRadius: "10px",
        padding: "12px",
        display: "flex",
        flexDirection: "column",
        gap: "8px",
      }}
    >
      <div style={{ fontWeight: 700, fontSize: "12px", color: "var(--color-warning)" }}>
        Chưa phân loại / Độ tin cậy thấp ({blocks.length})
      </div>
      {blocks.map((blk) => (
        <div
          key={blk.id}
          style={{
            background: "#ffffff",
            border: "1px solid #fde68a",
            borderRadius: "8px",
            padding: "8px",
            display: "flex",
            flexDirection: "column",
            gap: "6px",
            fontSize: "12px",
          }}
        >
          <div>
            <strong>{blk.kind.toUpperCase()}</strong>
            {blk.source_slide ? ` (Slide #${blk.source_slide})` : ""}:{" "}
            {blk.text
              ? blk.text.slice(0, 100) + (blk.text.length > 100 ? "..." : "")
              : blk.image_url
              ? "[Hình ảnh]"
              : "[Bảng biểu]"}
          </div>
          <div style={{ display: "flex", alignItems: "center", gap: "6px" }}>
            <ArrowRightLeft size={13} color="var(--color-warning)" />
            <select
              defaultValue=""
              onChange={(e) => {
                if (e.target.value) {
                  onAssignBlock(blk.id, e.target.value as SectionType);
                }
              }}
              style={{
                flex: 1,
                padding: "5px 6px",
                fontSize: "12px",
                borderRadius: "6px",
                border: "1px solid var(--color-border)",
              }}
            >
              <option value="" disabled>
                Gán vào mục...
              </option>
              {sectionTitles.map((st) => (
                <option key={st.section_id} value={st.section_id}>
                  {st.title}
                </option>
              ))}
            </select>
            <button
              type="button"
              title="Xóa khối này"
              aria-label="Xóa khối chưa phân loại"
              onClick={() => onDeleteBlock(blk.id)}
              style={{
                border: "none",
                background: "transparent",
                cursor: "pointer",
                color: "var(--color-destructive)",
                padding: "4px",
              }}
            >
              <Trash2 size={14} />
            </button>
          </div>
        </div>
      ))}
    </div>
  );
};
