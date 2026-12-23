import React, { useRef } from "react";
import {
  ArrowDown,
  ArrowUp,
  ImagePlus,
  Languages,
  Plus,
  Table2,
  Trash2,
} from "lucide-react";
import type {
  ContentBlock,
  ReportMetadata,
  ReportSection,
  SectionType,
} from "../types/report";

interface Props {
  section: ReportSection;
  slideIndex: number;
  linked?: boolean;
  metadata: ReportMetadata;
  sectionTitles: { section_id: SectionType; title: string }[];
  onSelectSlideIndex: (index: number) => void;
  onUpdateMetadata: (next: ReportMetadata) => void;
  onUpdateSlideSubtitle: (subtitle: string) => void;
  onAddImprovementSlide: () => void;
  onDeleteImprovementSlide: (index: number) => void;
  onMoveImprovementSlide: (index: number, delta: -1 | 1) => void;
  onAddTextBlock: () => void;
  onAddTableBlock: () => void;
  onUploadImage: (file: File) => Promise<void>;
  onUpdateBlock: (blockId: string, patch: Partial<ContentBlock>) => void;
  onDeleteBlock: (blockId: string) => void;
  onMoveBlockToSection: (blockId: string, targetSection: SectionType) => void;
  onTranslateBlock: (blockId: string, text: string) => Promise<void>;
}

export const SectionEditor: React.FC<Props> = ({
  section,
  slideIndex,
  linked,
  metadata,
  sectionTitles,
  onSelectSlideIndex,
  onUpdateMetadata,
  onUpdateSlideSubtitle,
  onAddImprovementSlide,
  onDeleteImprovementSlide,
  onMoveImprovementSlide,
  onAddTextBlock,
  onAddTableBlock,
  onUploadImage,
  onUpdateBlock,
  onDeleteBlock,
  onMoveBlockToSection,
  onTranslateBlock,
}) => {
  const fileRef = useRef<HTMLInputElement>(null);
  const safeIdx = Math.min(Math.max(slideIndex, 0), section.slides.length - 1);
  const slide = section.slides[safeIdx];

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "12px" }}>
      <div
        style={{
          display: "flex",
          justifyContent: "space-between",
          alignItems: "center",
          borderBottom: "1px solid var(--color-border)",
          paddingBottom: "10px",
          gap: "8px",
          flexWrap: "wrap",
        }}
      >
        <h3 style={{ margin: 0, fontSize: "15px", color: "var(--color-foreground)" }}>
          {section.title}
        </h3>
        <div style={{ display: "flex", gap: "6px", flexWrap: "wrap" }}>
          <button type="button" onClick={onAddTextBlock} className="qpn-btn qpn-btn-secondary" style={btnCompact}>
            <Plus size={13} /> Văn bản
          </button>
          <button
            type="button"
            onClick={() => fileRef.current?.click()}
            className="qpn-btn qpn-btn-secondary"
            style={btnCompact}
          >
            <ImagePlus size={13} /> Ảnh QPN
          </button>
          <button type="button" onClick={onAddTableBlock} className="qpn-btn qpn-btn-secondary" style={btnCompact}>
            <Table2 size={13} /> Bảng
          </button>
          <input
            ref={fileRef}
            type="file"
            accept=".png,.jpg,.jpeg,.webp"
            style={{ display: "none" }}
            onChange={(e) => {
              const f = e.target.files?.[0];
              if (f) void onUploadImage(f);
              e.target.value = "";
            }}
          />
        </div>
      </div>

      {!linked && section.section_id === "title" && (
        <div
          style={{
            display: "grid",
            gridTemplateColumns: "1fr 1fr",
            gap: "9px",
            background: "var(--color-surface-alt)",
            padding: "12px",
            borderRadius: "10px",
            border: "1px solid var(--color-border)",
            fontSize: "12px",
          }}
        >
          <label style={{ gridColumn: "1 / -1", display: "flex", flexDirection: "column", gap: "4px" }}>
            <span style={{ fontWeight: 600 }}>Tiêu đề báo cáo</span>
            <textarea rows={2}
              value={metadata.report_title}
              onChange={(e) => onUpdateMetadata({ ...metadata, report_title: e.target.value })}
              style={inputStyle}
            />
          </label>
          <label style={labelColStyle}>
            <span style={{ fontWeight: 600 }}>Model</span>
            <input
              type="text"
              value={metadata.model_name}
              onChange={(e) => onUpdateMetadata({ ...metadata, model_name: e.target.value })}
              style={inputStyle}
            />
          </label>
          <label style={labelColStyle}>
            <span style={{ fontWeight: 600 }}>Lỗi QPN</span>
            <input
              type="text"
              value={metadata.defect_name}
              onChange={(e) => onUpdateMetadata({ ...metadata, defect_name: e.target.value })}
              style={inputStyle}
            />
          </label>
          <label style={labelColStyle}>
            <span style={{ fontWeight: 600 }}>Nhà cung cấp / Bộ phận</span>
            <input
              type="text"
              value={metadata.supplier}
              onChange={(e) => onUpdateMetadata({ ...metadata, supplier: e.target.value })}
              style={inputStyle}
            />
          </label>
          <label style={labelColStyle}>
            <span style={{ fontWeight: 600 }}>Ngày báo cáo</span>
            <input
              type="text"
              value={metadata.report_date}
              onChange={(e) => onUpdateMetadata({ ...metadata, report_date: e.target.value })}
              style={inputStyle}
            />
          </label>
          <label style={{ ...labelColStyle, gridColumn: "1 / -1" }}>
            <span style={{ fontWeight: 600 }}>Mã CTMS / VOC</span>
            <input
              type="text"
              value={metadata.issue_code}
              onChange={(e) => onUpdateMetadata({ ...metadata, issue_code: e.target.value })}
              style={inputStyle}
            />
          </label>
        </div>
      )}

      {(section.section_id === "improvement" || section.section_id === "control_measure") && (
        <div
          style={{
            background: "var(--color-surface-alt)",
            border: "1px solid var(--color-border-teal)",
            borderRadius: "10px",
            padding: "10px 12px",
            display: "flex",
            flexDirection: "column",
            gap: "8px",
          }}
        >
          <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
            <span style={{ fontSize: "12px", fontWeight: 700, color: "var(--color-primary-hover)" }}>
              Danh sách slide ({section.slides.length})
            </span>
            <button
              type="button"
              onClick={onAddImprovementSlide}
              className="qpn-btn qpn-btn-primary"
              style={btnCompact}
            >
              <Plus size={13} /> Thêm theo mẫu
            </button>
          </div>
          <div style={{ display: "flex", flexWrap: "wrap", gap: "6px" }}>
            {section.slides.map((sl, idx) => (
              <div
                key={sl.id}
                style={{
                  display: "inline-flex",
                  alignItems: "center",
                  gap: "4px",
                  border: `1px solid ${idx === safeIdx ? "var(--color-primary)" : "var(--color-border)"}`,
                  background: idx === safeIdx ? "var(--color-primary-soft)" : "#ffffff",
                  borderRadius: "8px",
                  padding: "3px 7px",
                  fontSize: "12px",
                }}
              >
                <button
                  type="button"
                  onClick={() => onSelectSlideIndex(idx)}
                  style={{
                    border: "none",
                    background: "transparent",
                    cursor: "pointer",
                    fontWeight: idx === safeIdx ? 700 : 500,
                    color: idx === safeIdx ? "var(--color-primary-hover)" : "var(--color-foreground)",
                  }}
                >
                  Slide {idx + 1}
                </button>
                <button
                  type="button"
                  title="Di chuyển lên"
                  aria-label={`Di chuyển Slide ${idx + 1} lên`}
                  disabled={idx === 0}
                  onClick={() => onMoveImprovementSlide(idx, -1)}
                  style={iconBtnStyle}
                >
                  <ArrowUp size={12} />
                </button>
                <button
                  type="button"
                  title="Di chuyển xuống"
                  aria-label={`Di chuyển Slide ${idx + 1} xuống`}
                  disabled={idx === section.slides.length - 1}
                  onClick={() => onMoveImprovementSlide(idx, 1)}
                  style={iconBtnStyle}
                >
                  <ArrowDown size={12} />
                </button>
                {section.slides.length > 1 && (
                  <button
                    type="button"
                    title="Xóa slide"
                    aria-label={`Xóa Slide ${idx + 1}`}
                    onClick={() => onDeleteImprovementSlide(idx)}
                    style={{ ...iconBtnStyle, color: "var(--color-destructive)" }}
                  >
                    <Trash2 size={12} />
                  </button>
                )}
              </div>
            ))}
          </div>
          <label style={labelColStyle}>
            <span style={{ fontWeight: 600 }}>Tiêu đề phụ của Slide {safeIdx + 1}</span>
            <input
              type="text"
              value={slide?.subtitle || ""}
              onChange={(e) => onUpdateSlideSubtitle(e.target.value)}
              style={inputStyle}
            />
          </label>
        </div>
      )}

      {slide?.blocks.length === 0 ? (
        <div
          style={{
            padding: "20px",
            textAlign: "center",
            color: "var(--color-muted-foreground)",
            fontSize: "13px",
            border: "2px dashed var(--color-border)",
            borderRadius: "10px",
            background: "var(--color-surface-alt)",
          }}
        >
          Chưa có khối nội dung nào ở phần này. Dùng nút <strong>+ Văn bản</strong>, <strong>+ Ảnh QPN</strong> hoặc <strong>+ Bảng</strong> ở trên để bổ sung.
        </div>
      ) : (
        slide?.blocks.filter(b => b.cover_role !== "merged_defect").map((blk) => (
          <div
            key={blk.id}
            style={{
              background: "var(--color-surface-alt)",
              border: "1px solid var(--color-border)",
              borderRadius: "10px",
              padding: "10px 12px",
              display: "flex",
              flexDirection: "column",
              gap: "8px",
            }}
          >
            <div
              style={{
                display: "flex",
                justifyContent: "space-between",
                alignItems: "center",
                gap: "8px",
                fontSize: "12px",
              }}
            >
              <span
                style={{
                  fontWeight: 700,
                  color: "var(--color-primary-hover)",
                  background: "var(--color-primary-soft)",
                  padding: "2px 8px",
                  borderRadius: "999px",
                  fontSize: "11px",
                }}
              >
                {blk.kind === "text" ? "Văn bản" : blk.kind === "image" ? "Ảnh QPN" : "Bảng biểu"}
                {blk.source_slide ? ` · Slide #${blk.source_slide}` : ""}
              </span>
              {!blk.cover_role && <div style={{ display: "flex", alignItems: "center", gap: "6px" }}>
                <select
                  aria-label="Chuyển sang mục khác"
                  value={section.section_id}
                  onChange={(e) => onMoveBlockToSection(blk.id, e.target.value as SectionType)}
                  style={{
                    fontSize: "11px",
                    padding: "4px 6px",
                    borderRadius: "6px",
                    border: "1px solid var(--color-border)",
                    background: "#ffffff",
                  }}
                >
                  {sectionTitles.map((st) => (
                    <option key={st.section_id} value={st.section_id}>
                      {st.title}
                    </option>
                  ))}
                </select>
                <button
                  type="button"
                  title="Xóa khối"
                  aria-label="Xóa khối nội dung"
                  onClick={() => onDeleteBlock(blk.id)}
                  style={{ ...iconBtnStyle, color: "var(--color-destructive)" }}
                >
                  <Trash2 size={14} />
                </button>
              </div>}
            </div>

            {blk.kind === "text" && (
              <>
                <textarea
                  rows={4}
                  value={blk.text || ""}
                  onChange={(e) => onUpdateBlock(blk.id, { text: e.target.value })}
                  style={{
                    width: "100%",
                    padding: "8px 10px",
                    borderRadius: "8px",
                    border: "1px solid var(--color-border)",
                    fontSize: "13px",
                    lineHeight: 1.5,
                    resize: "vertical",
                    background: "#ffffff",
                  }}
                />
                {blk.text && (
                  <div style={{ display: "flex", justifyContent: "flex-end" }}>
                    <button
                      type="button"
                      onClick={() => void onTranslateBlock(blk.id, blk.text || "")}
                      className="qpn-btn qpn-btn-secondary"
                      style={btnCompact}
                    >
                      <Languages size={13} /> Dịch sang tiếng Việt
                    </button>
                  </div>
                )}
              </>
            )}

            {blk.kind === "image" && (
              <div style={{ display: "flex", flexDirection: "column", gap: "6px" }}>
                {blk.image_url && (
                  <img
                    src={blk.image_url}
                    alt={blk.caption || "Ảnh QPN"}
                    style={{
                      maxHeight: "150px",
                      objectFit: "contain",
                      background: "#ffffff",
                      borderRadius: "8px",
                      border: "1px solid var(--color-border)",
                      padding: "4px",
                    }}
                  />
                )}
                <input
                  type="text"
                  placeholder="Chú thích ảnh QPN (tùy chọn)..."
                  value={blk.caption || ""}
                  onChange={(e) => onUpdateBlock(blk.id, { caption: e.target.value })}
                  style={inputStyle}
                />
              </div>
            )}

            {blk.kind === "table" && blk.rows && (
              <div style={{ overflowX: "auto", display: "flex", flexDirection: "column", gap: "6px" }}>
                <table style={{ width: "100%", borderCollapse: "collapse", fontSize: "12px" }}>
                  <tbody>
                    {blk.rows.map((row, rIdx) => (
                      <tr key={rIdx}>
                        {row.map((cell, cIdx) => (
                          <td key={cIdx} style={{ border: "1px solid var(--color-border)", padding: "2px" }}>
                            <input
                              type="text"
                              value={cell}
                              onChange={(e) => {
                                const nextRows = blk.rows!.map((r, ri) =>
                                  ri === rIdx
                                    ? r.map((c, ci) => (ci === cIdx ? e.target.value : c))
                                    : r
                                );
                                onUpdateBlock(blk.id, { rows: nextRows });
                              }}
                              style={{
                                width: "100%",
                                border: "none",
                                padding: "5px 6px",
                                fontSize: "12px",
                                background: rIdx === 0 ? "#f1f5f9" : "#ffffff",
                                fontWeight: rIdx === 0 ? 700 : 400,
                              }}
                            />
                          </td>
                        ))}
                      </tr>
                    ))}
                  </tbody>
                </table>
                {!blk.cover_role && <div style={{ display: "flex", gap: "6px" }}>
                  <button
                    type="button"
                    onClick={() => {
                      const cols = blk.rows![0]?.length || 2;
                      onUpdateBlock(blk.id, {
                        rows: [...blk.rows!, Array.from({ length: cols }, () => "")],
                      });
                    }}
                    className="qpn-btn qpn-btn-secondary"
                    style={btnCompact}
                  >
                    + Thêm hàng
                  </button>
                  {blk.rows.length > 1 && (
                    <button
                      type="button"
                      onClick={() => onUpdateBlock(blk.id, { rows: blk.rows!.slice(0, -1) })}
                      className="qpn-btn qpn-btn-secondary"
                      style={btnCompact}
                    >
                      - Bớt hàng
                    </button>
                  )}
                </div>}
              </div>
            )}
          </div>
        ))
      )}
    </div>
  );
};

const inputStyle: React.CSSProperties = {
  padding: "7px 9px",
  borderRadius: "6px",
  border: "1px solid var(--color-border)",
  fontSize: "13px",
  width: "100%",
  background: "#ffffff",
};

const labelColStyle: React.CSSProperties = {
  display: "flex",
  flexDirection: "column",
  gap: "4px",
  fontSize: "12px",
};

const btnCompact: React.CSSProperties = {
  padding: "5px 10px",
  fontSize: "12px",
};

const iconBtnStyle: React.CSSProperties = {
  border: "none",
  background: "transparent",
  cursor: "pointer",
  padding: "3px",
  display: "inline-flex",
  alignItems: "center",
};
