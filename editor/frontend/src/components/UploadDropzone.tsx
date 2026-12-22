import React, { useRef, useState } from "react";
import { Upload, Sparkles, Settings2, FileCheck2, ShieldCheck, Globe } from "lucide-react";
import type { ClassifierMode, SourceSummary, StandardizeConfig } from "../types/report";

interface Props {
  summary: SourceSummary | null;
  busy: boolean;
  onUpload: (file: File) => Promise<void>;
  onStandardize: (config: StandardizeConfig) => Promise<void>;
}

export const UploadDropzone: React.FC<Props> = ({
  summary,
  busy,
  onUpload,
  onStandardize,
}) => {
  const inputRef = useRef<HTMLInputElement>(null);
  const [dragOver, setDragOver] = useState(false);
  const [showAiConfig, setShowAiConfig] = useState(false);
  const [mode, setMode] = useState<ClassifierMode>("offline");
  const workspace = document.documentElement.dataset.workspace;
  const [apiKey, setApiKey] = useState(workspace === "ready" ? "workspace" : "");
  const [apiBaseUrl, setApiBaseUrl] = useState("https://api.openai.com/v1");
  const [model, setModel] = useState("gpt-4o-mini");

  const handleFiles = async (files: FileList | null) => {
    if (!files || files.length === 0) return;
    await onUpload(files[0]);
  };

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: "10px" }}>
      <div
        role="button"
        tabIndex={0}
        aria-label="Chọn hoặc kéo-thả file báo cáo QPN định dạng .pptx"
        onKeyDown={(e) => {
          if (e.key === "Enter" || e.key === " ") {
            e.preventDefault();
            inputRef.current?.click();
          }
        }}
        onDragOver={(e) => {
          e.preventDefault();
          setDragOver(true);
        }}
        onDragLeave={() => setDragOver(false)}
        onDrop={(e) => {
          e.preventDefault();
          setDragOver(false);
          void handleFiles(e.dataTransfer.files);
        }}
        onClick={() => inputRef.current?.click()}
        className="qpn-card"
        style={{
          border: `2px dashed ${dragOver ? "var(--color-primary)" : "var(--color-border-teal)"}`,
          background: dragOver ? "var(--color-primary-soft)" : "var(--color-surface)",
          padding: summary ? "14px 18px" : "24px 20px",
          display: "flex",
          alignItems: "center",
          justifyContent: "center",
          gap: "14px",
          cursor: "pointer",
          transition: "all 180ms ease",
        }}
      >
        <input
          ref={inputRef}
          type="file"
          accept=".pptx"
          style={{ display: "none" }}
          onChange={(e) => void handleFiles(e.target.files)}
        />
        <div
          style={{
            width: "42px",
            height: "42px",
            borderRadius: "10px",
            background: "var(--color-primary-soft)",
            color: "var(--color-primary)",
            display: "flex",
            alignItems: "center",
            justifyContent: "center",
            flexShrink: 0,
          }}
        >
          <Upload size={20} />
        </div>
        <div style={{ textAlign: "left" }}>
          <div style={{ fontWeight: 700, fontSize: "14px", color: "var(--color-foreground)" }}>
            {summary
              ? "Đổi file báo cáo QPN khác (.pptx)"
              : "Chọn hoặc kéo-thả file báo cáo QPN (.pptx)"}
          </div>
          <div style={{ fontSize: "12px", color: "var(--color-muted-foreground)", marginTop: "2px" }}>
            Tối đa 50 MB · Tự động trích xuất chữ Việt/Hàn/Anh, ảnh QPN và bảng biểu
          </div>
        </div>
      </div>

      {summary && (
        <div
          className="qpn-card"
          style={{
            display: "flex",
            alignItems: "center",
            justifyContent: "space-between",
            gap: "12px",
            padding: "12px 16px",
            flexWrap: "wrap",
          }}
        >
          <div style={{ display: "flex", alignItems: "center", gap: "12px" }}>
            <div
              style={{
                width: "36px",
                height: "36px",
                borderRadius: "8px",
                background: "var(--color-success-soft)",
                color: "var(--color-success)",
                display: "flex",
                alignItems: "center",
                justifyContent: "center",
              }}
            >
              <FileCheck2 size={18} />
            </div>
            <div>
              <div style={{ fontWeight: 700, fontSize: "14px" }}>{summary.filename}</div>
              <div
                style={{
                  fontSize: "12px",
                  color: "var(--color-muted-foreground)",
                  display: "flex",
                  gap: "8px",
                  flexWrap: "wrap",
                  marginTop: "2px",
                }}
              >
                <span>{summary.slide_count} slide</span>
                <span>·</span>
                <span>{summary.image_count} ảnh</span>
                <span>·</span>
                <span>{summary.table_count} bảng</span>
                {summary.has_korean && (
                  <>
                    <span>·</span>
                    <span
                      style={{
                        background: "var(--color-muted)",
                        padding: "0 6px",
                        borderRadius: "4px",
                        fontWeight: 600,
                      }}
                    >
                      Song ngữ Hàn
                    </span>
                  </>
                )}
              </div>
            </div>
          </div>

          <div style={{ display: "flex", alignItems: "center", gap: "8px" }}>
            <button
              type="button"
              onClick={() => setShowAiConfig((v) => !v)}
              className="qpn-btn qpn-btn-secondary"
            >
              {mode === "offline" ? (
                <ShieldCheck size={15} color="var(--color-primary)" />
              ) : (
                <Globe size={15} color="var(--color-accent)" />
              )}
              <span>AI: {mode === "offline" ? "Ngoại tuyến" : "Trực tuyến"}</span>
              <Settings2 size={14} color="var(--color-muted-foreground)" />
            </button>

            <button
              type="button"
              disabled={busy || (mode === "online" && !apiKey)}
              onClick={() => {
                if (mode === "online" && !confirm("Phân loại trực tuyến sẽ gửi văn bản trong báo cáo đến API đã chọn. Chỉ tiếp tục với dữ liệu được phép chia sẻ.")) return;
                void onStandardize({
                  mode,
                  api_key: mode === "online" ? apiKey : undefined,
                  api_base_url: mode === "online" ? apiBaseUrl : undefined,
                  model: mode === "online" ? model : undefined,
                });
              }}
              className="qpn-btn qpn-btn-accent"
            >
              <Sparkles size={15} />
              {busy ? "Đang chuẩn hóa..." : "Chuẩn hóa"}
            </button>
          </div>
        </div>
      )}

      {showAiConfig && (
        <div
          className="qpn-card"
          style={{
            padding: "14px 16px",
            display: "grid",
            gridTemplateColumns: "repeat(auto-fit, minmax(210px, 1fr))",
            gap: "10px",
            fontSize: "13px",
          }}
        >
          <label style={{ display: "flex", flexDirection: "column", gap: "4px" }}>
            <span style={{ fontWeight: 600 }}>Chế độ phân loại AI</span>
            <select
              value={mode}
              onChange={(e) => setMode(e.target.value as ClassifierMode)}
              style={{ padding: "7px 9px", borderRadius: "6px", border: "1px solid var(--color-border)" }}
            >
              <option value="offline">Ngoại tuyến (Mặc định — bảo mật nội bộ)</option>
              <option value="online">Trực tuyến (OpenAI-compatible API)</option>
            </select>
          </label>

          {mode === "online" && workspace && <span>{workspace === "ready" ? "Dùng API key chung trong Cài đặt." : "Hãy lưu API key trong Cài đặt trước."}</span>}
          {mode === "online" && !workspace && (
            <>
              <label style={{ display: "flex", flexDirection: "column", gap: "4px" }}>
                <span style={{ fontWeight: 600 }}>API Key</span>
                <input
                  type="password"
                  value={apiKey}
                  placeholder="sk-..."
                  onChange={(e) => setApiKey(e.target.value)}
                  style={{ padding: "7px 9px", borderRadius: "6px", border: "1px solid var(--color-border)" }}
                />
              </label>
              <label style={{ display: "flex", flexDirection: "column", gap: "4px" }}>
                <span style={{ fontWeight: 600 }}>Base URL</span>
                <input
                  type="text"
                  value={apiBaseUrl}
                  onChange={(e) => setApiBaseUrl(e.target.value)}
                  style={{ padding: "7px 9px", borderRadius: "6px", border: "1px solid var(--color-border)" }}
                />
              </label>
              <label style={{ display: "flex", flexDirection: "column", gap: "4px" }}>
                <span style={{ fontWeight: 600 }}>Model</span>
                <input
                  type="text"
                  value={model}
                  onChange={(e) => setModel(e.target.value)}
                  style={{ padding: "7px 9px", borderRadius: "6px", border: "1px solid var(--color-border)" }}
                />
              </label>
            </>
          )}
        </div>
      )}
    </div>
  );
};
