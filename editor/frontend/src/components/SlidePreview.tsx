import React from "react";
import type {
  ContentBlock,
  ReportMetadata,
  ReportSection,
  SectionSlide,
} from "../types/report";

interface Props {
  section: ReportSection;
  slideIndex: number;
  metadata: ReportMetadata;
  slideW?: number;
  slideH?: number;
}

function FormContent({blocks}: {blocks: ContentBlock[]}) {
  const columns = blocks.some(b=>b.column===1) ? [0,1] : [0];
  return (
      <div className="insert-area">
      {columns.map(i=><section key={i}>
        {blocks.filter(block=>(block.column??0)===i).map(block=>
          <div key={block.id}>{block.image_url?<><img alt={block.caption||"Ảnh"} src={block.image_url}/>{block.caption}</>:
            block.rows?<table><tbody>{block.rows.map((row,j)=><tr key={j}>{row.map((v,k)=><td key={k}>{v}</td>)}</tr>)}</tbody></table>:block.text}</div>)}
      </section>)}
      </div>
  );
}

export const SlidePreview: React.FC<Props> = ({
  section,
  slideIndex,
  metadata,
  slideW = 25.4,
  slideH = 14.3,
}) => {
  const [failedImage, setFailedImage] = React.useState<string>();
  const safeIndex = Math.min(Math.max(slideIndex, 0), section.slides.length - 1);
  const slide: SectionSlide = section.slides[safeIndex] ?? {
    id: "empty",
    subtitle: "",
    blocks: [],
  };

  if (slide.template) {
    const improvement = slide.template==="improvement";
    return <div className="form-sheet" data-testid="slide-preview" style={{aspectRatio:slideW/slideH}}>
      <strong>{slide.subtitle || (improvement?"4. ĐỐI SÁCH CẢI TIẾN":"5. ĐỐI SÁCH KIỂM SOÁT")}</strong>
      <b>Đối sách<br/>{improvement?"cải tiến":"kiểm soát"}</b>
      <div className="intops-mark" role="img" aria-label="INTOPS"/>
      <FormContent blocks={slide.blocks}/>
    </div>;
  }

  const cover = section.section_id === "title" && safeIndex === 0;
  const heading = slide.blocks.find(b => b.cover_role === "heading");
  const approval = slide.blocks.find(b => b.cover_role === "approval")?.rows;
  // Layout/master shapes are absent from the extracted slide blocks.
  const status = section.section_id === "current_status" && slide.blocks.length > 0;
  const blocks = slide.blocks.filter(b => {
    if (cover) return !b.cover_role;
    if (!status || b.kind !== "text") return true;
    const label = b.text?.trim().replace(/\s+/g, " ") ?? "";
    return !(/^1[.)]\s*HIỆN TRẠNG$/i.test(label) && (b.y ?? 0) < .13 * slideH)
      && !(/^HIỆN TRẠNG$/i.test(label) && (b.x ?? 0) < .15 * slideW);
  });
  const positionedBlocks = blocks.filter(
    (b) => (b.w ?? 0) > 0 && (b.h ?? 0) > 0
  );
  const flowBlocks = blocks.filter(
    (b) => !((b.w ?? 0) > 0 && (b.h ?? 0) > 0)
  );

  // Pixel-identical PowerPoint PNG preview when available and not locally modified
  if (slide.preview_image_url && !slide.preview_dirty && slide.preview_image_url !== failedImage) {
    return (
      <div
        data-testid="slide-preview"
        data-section-id={section.section_id}
        style={{
          aspectRatio: `${slideW} / ${slideH}`,
          width: "100%",
          background: "#ffffff",
          border: "1px solid var(--color-border)",
          borderRadius: "10px",
          boxShadow: "var(--shadow-lg)",
          overflow: "hidden",
        }}
      >
        <img
          src={slide.preview_image_url}
          onError={() => setFailedImage(slide.preview_image_url ?? undefined)}
          alt={`Preview ${section.title}`}
          style={{ width: "100%", height: "100%", objectFit: "contain", display: "block" }}
        />
      </div>
    );
  }

  // Original-form positioned canvas when blocks carry real coordinates from source .pptx
  if (cover || status || positionedBlocks.length > 0) {
    return (
      <div
        className={status ? "form-sheet status-sheet" : undefined}
        data-testid="slide-preview"
        data-section-id={section.section_id}
        style={{
          aspectRatio: `${slideW} / ${slideH}`,
          width: "100%",
          background: "#ffffff",
          border: "1px solid var(--color-border)",
          borderRadius: "10px",
          boxShadow: "var(--shadow-lg)",
          position: "relative",
          overflow: "hidden",
        }}
      >
        {status && <>
          <strong>1. HIỆN TRẠNG</strong>
          <b>Hiện<br/>trạng</b>
        </>}
        {cover && <div className="cover-sheet">
          <div>{heading?.text ?? metadata.report_title}</div>
          {approval && <table><tbody>{approval.map((row,i) =>
            <tr key={i}>{row.map((value,j) =>
              i===1 && j===0 && !value ? null :
              <td key={j} rowSpan={i===0 && j===0 && approval.length>1 && !approval[1][0] ? 2 : 1}>{value}</td>
            )}</tr>
          )}</tbody></table>}
        </div>}
        {positionedBlocks.map((blk: ContentBlock) => {
          const leftPct = ((blk.x ?? 0) / slideW) * 100;
          const topPct = ((blk.y ?? 0) / slideH) * 100;
          const widthPct = ((blk.w ?? 1) / slideW) * 100;
          const heightPct = ((blk.h ?? 1) / slideH) * 100;

          const fit = status && positionedBlocks.length === 1 && (leftPct < 15 || topPct < 12);
          return (
            <div
              key={blk.id}
              style={{
                position: "absolute",
                left: fit ? "15.9%" : `${leftPct}%`,
                top: fit ? "13.5%" : `${topPct}%`,
                width: fit ? "80.4%" : `${widthPct}%`,
                height: fit ? "83.5%" : `${heightPct}%`,
                overflow: "hidden",
                boxSizing: "border-box",
                background: blk.fill_hex || "transparent",
                color: blk.text_hex || "#0f172a",
                fontWeight: blk.bold ? 700 : 400,
                fontSize: blk.font_size ? `${Math.max(9, Math.min(20, blk.font_size * 0.72))}px` : "11px",
                lineHeight: 1.25,
                padding: blk.kind === "text" ? "2px 4px" : 0,
                whiteSpace: "pre-wrap",
                borderRadius: blk.fill_hex ? "4px" : 0,
              }}
            >
              {blk.kind === "text" && blk.text}
              {blk.kind === "image" && blk.image_url && (
                <img
                  src={blk.image_url}
                  alt={blk.caption || "Ảnh QPN"}
                  style={{ width: "100%", height: "100%", objectFit: "contain" }}
                />
              )}
              {blk.kind === "table" && blk.rows && (
                <table style={{ width: "100%", height: "100%", borderCollapse: "collapse", fontSize: "9px" }}>
                  <tbody>
                    {blk.rows.map((r, ri) => (
                      <tr key={ri}>
                        {r.map((c, ci) => (
                          <td
                            key={ci}
                            style={{
                              border: "1px solid #94a3b8",
                              padding: "1px 3px",
                              background: ri === 0 ? "#f1f5f9" : "#ffffff",
                            }}
                          >
                            {c}
                          </td>
                        ))}
                      </tr>
                    ))}
                  </tbody>
                </table>
              )}
            </div>
          );
        })}

        {status && flowBlocks.length > 0 && <FormContent blocks={flowBlocks}/>}
        {!status && flowBlocks.length > 0 && (
          <div
            style={{
              position: "absolute",
              right: cover ? "51%" : "2%",
              bottom: "2%",
              maxWidth: "46%",
              background: "rgba(255,255,255,0.94)",
              border: "1px solid var(--color-primary)",
              borderRadius: "6px",
              padding: "6px 8px",
              fontSize: "11px",
              display: "flex",
              flexDirection: "column",
              gap: "4px",
            }}
          >
            {flowBlocks.map((fb) => (
              <div key={fb.id}>
                {fb.kind === "text" && fb.text}
                {fb.kind === "image" && fb.image_url && (
                  <img src={fb.image_url} alt={fb.caption || "Ảnh bổ sung"} style={{ maxHeight: "80px", objectFit: "contain" }} />
                )}
              </div>
            ))}
          </div>
        )}
      </div>
    );
  }

  // Fallback flow preview when slide has no original coordinates (e.g. newly added/missing)
  const textBlocks = flowBlocks.filter((b) => b.kind === "text" && b.text?.trim());
  const imageBlocks = flowBlocks.filter((b) => b.kind === "image" && b.image_url);
  const tableBlocks = flowBlocks.filter((b) => b.kind === "table" && b.rows?.length);

  return (
    <div
      data-testid="slide-preview"
      data-section-id={section.section_id}
      style={{
        aspectRatio: `${slideW} / ${slideH}`,
        width: "100%",
        background: "#ffffff",
        border: "1px solid var(--color-border)",
        borderRadius: "10px",
        boxShadow: "var(--shadow-lg)",
        display: "flex",
        flexDirection: "column",
        overflow: "hidden",
      }}
    >
      <div
        style={{
          background: "#1e3a8a",
          color: "#ffffff",
          padding: "10px 18px",
          display: "flex",
          justifyContent: "space-between",
          alignItems: "center",
          gap: "12px",
        }}
      >
        <div style={{ fontWeight: 700, fontSize: "14px" }}>
          {section.title}
          {slide.subtitle && slide.subtitle !== section.title ? ` — ${slide.subtitle}` : ""}
        </div>
        <div style={{ fontSize: "11px", color: "#dbeafe" }}>
          {[metadata.model_name, metadata.supplier, metadata.report_date].filter(Boolean).join(" | ")}
        </div>
      </div>

      <div style={{ flex: 1, padding: "16px 20px", overflow: "auto", display: "flex", flexDirection: "column", gap: "10px" }}>
        {textBlocks.length === 0 && imageBlocks.length === 0 && tableBlocks.length === 0 ? (
          <div
            style={{
              textAlign: "center",
              padding: "56px 20px",
              color: "var(--color-muted-foreground)",
              fontSize: "14px",
              border: "2px dashed var(--color-border)",
              borderRadius: "10px",
            }}
          >
            Chưa có dữ liệu cho <strong>{section.title}</strong> — dùng bảng sửa bên trái để bổ sung.
          </div>
        ) : (
          <>
            {textBlocks.map((b) => (
              <div key={b.id} style={{ fontSize: "13px", whiteSpace: "pre-wrap" }}>
                {b.text}
              </div>
            ))}
            {imageBlocks.map((img) => (
              <img
                key={img.id}
                src={img.image_url || ""}
                alt={img.caption || "Ảnh QPN"}
                style={{ maxHeight: "200px", objectFit: "contain" }}
              />
            ))}
          </>
        )}
      </div>
    </div>
  );
};
