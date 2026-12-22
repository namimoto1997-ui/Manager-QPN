import React, { useEffect, useState } from "react";
import { Plus, RotateCcw, Save, Trash2, X } from "lucide-react";
import { fetchRules, resetRules, saveRules } from "../api/client";
import type { RuleItem, RuleMatchType, SectionType } from "../types/report";

interface Props {
  open: boolean;
  onClose: () => void;
  onSaved: () => void;
}

const SECTION_OPTIONS: { value: SectionType; label: string }[] = [
  { value: "title", label: "1. Trang tiêu đề" },
  { value: "current_status", label: "2. Hiện trạng: Ảnh QPN" },
  { value: "root_cause", label: "3. Nguyên nhân" },
  { value: "temporary_action", label: "4. Phương pháp xử lí tạm thời" },
  { value: "improvement", label: "5. Nội dung cải tiến" },
  { value: "control_measure", label: "6. Đối sách kiểm soát" },
  { value: "effectiveness", label: "7. Hiệu quả cải tiến" },
];

export const RulesModal: React.FC<Props> = ({ open, onClose, onSaved }) => {
  const [rules, setRules] = useState<RuleItem[]>([]);
  const [loading, setLoading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [matchType, setMatchType] = useState<RuleMatchType>("keyword");
  const [pattern, setPattern] = useState("");
  const [targetSection, setTargetSection] = useState<SectionType>("improvement");
  const [weight, setWeight] = useState(6);

  useEffect(() => {
    if (!open) return;
    setLoading(true);
    void fetchRules()
      .then(setRules)
      .finally(() => setLoading(false));
  }, [open]);

  if (!open) return null;

  const handleAdd = () => {
    const clean = pattern.trim();
    if (!clean) return;
    setRules((prev) => [
      {
        id: crypto.randomUUID(),
        match_type: matchType,
        pattern: clean,
        target_section: targetSection,
        weight,
        enabled: true,
      },
      ...prev,
    ]);
    setPattern("");
  };

  const handleSave = async () => {
    setSaving(true);
    try {
      const updated = await saveRules(rules);
      setRules(updated);
      onSaved();
      onClose();
    } finally {
      setSaving(false);
    }
  };

  const handleReset = async () => {
    setSaving(true);
    try {
      const defaults = await resetRules();
      setRules(defaults);
    } finally {
      setSaving(false);
    }
  };

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-label="Bổ sung và cấu hình quy tắc phân loại QPN"
      style={{
        position: "fixed",
        inset: 0,
        background: "rgba(15, 23, 42, 0.45)",
        display: "flex",
        alignItems: "center",
        justifyContent: "center",
        zIndex: 1000,
        padding: "16px",
      }}
    >
      <div
        className="qpn-card"
        style={{
          width: "100%",
          maxWidth: "820px",
          maxHeight: "88vh",
          display: "flex",
          flexDirection: "column",
          overflow: "hidden",
          boxShadow: "var(--shadow-lg)",
        }}
      >
        <div
          style={{
            padding: "14px 18px",
            borderBottom: "1px solid var(--color-border)",
            display: "flex",
            justifyContent: "space-between",
            alignItems: "center",
          }}
        >
          <div>
            <h2 style={{ margin: 0, fontSize: "16px" }}>
              Bổ sung & Cấu hình Quy tắc Phân loại ({rules.length})
            </h2>
            <div style={{ fontSize: "12px", color: "var(--color-muted-foreground)" }}>
              Quy tắc được lưu tự động và áp dụng ngay khi bấm Chuẩn hóa
            </div>
          </div>
          <button
            type="button"
            aria-label="Đóng bảng quy tắc"
            onClick={onClose}
            style={{ border: "none", background: "transparent", cursor: "pointer", padding: "4px" }}
          >
            <X size={18} />
          </button>
        </div>

        <div
          style={{
            padding: "12px 18px",
            background: "var(--color-surface-alt)",
            borderBottom: "1px solid var(--color-border)",
            display: "grid",
            gridTemplateColumns: "130px 1fr 200px 80px auto",
            gap: "8px",
            alignItems: "end",
            fontSize: "12px",
          }}
        >
          <label style={{ display: "flex", flexDirection: "column", gap: "3px" }}>
            <span style={{ fontWeight: 600 }}>Loại nhận diện</span>
            <select
              value={matchType}
              onChange={(e) => setMatchType(e.target.value as RuleMatchType)}
              style={fieldStyle}
            >
              <option value="keyword">Từ khóa nội dung</option>
              <option value="banner">Banner đầu slide</option>
              <option value="pill">Nhãn cột trái</option>
            </select>
          </label>
          <label style={{ display: "flex", flexDirection: "column", gap: "3px" }}>
            <span style={{ fontWeight: 600 }}>Mẫu chữ / Từ khóa</span>
            <input
              type="text"
              value={pattern}
              placeholder="VD: kiểm tra trước khi xuất hàng"
              onChange={(e) => setPattern(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === "Enter") handleAdd();
              }}
              style={fieldStyle}
            />
          </label>
          <label style={{ display: "flex", flexDirection: "column", gap: "3px" }}>
            <span style={{ fontWeight: 600 }}>Gán vào mục</span>
            <select
              value={targetSection}
              onChange={(e) => setTargetSection(e.target.value as SectionType)}
              style={fieldStyle}
            >
              {SECTION_OPTIONS.map((o) => (
                <option key={o.value} value={o.value}>
                  {o.label}
                </option>
              ))}
            </select>
          </label>
          <label style={{ display: "flex", flexDirection: "column", gap: "3px" }}>
            <span style={{ fontWeight: 600 }}>Trọng số</span>
            <input
              type="number"
              min={1}
              max={20}
              step={0.5}
              value={weight}
              onChange={(e) => setWeight(Number(e.target.value) || 4)}
              style={fieldStyle}
            />
          </label>
          <button
            type="button"
            onClick={handleAdd}
            className="qpn-btn qpn-btn-primary"
            style={{ padding: "7px 12px" }}
          >
            <Plus size={14} /> Thêm
          </button>
        </div>

        <div style={{ flex: 1, overflowY: "auto", padding: "12px 18px" }}>
          {loading ? (
            <div style={{ padding: "24px", textAlign: "center", fontSize: "13px" }}>
              Đang tải quy tắc...
            </div>
          ) : (
            <table style={{ width: "100%", borderCollapse: "collapse", fontSize: "12px" }}>
              <thead>
                <tr style={{ textAlign: "left", borderBottom: "1px solid var(--color-border)" }}>
                  <th style={{ padding: "6px" }}>Bật</th>
                  <th style={{ padding: "6px" }}>Loại</th>
                  <th style={{ padding: "6px" }}>Mẫu / Từ khóa</th>
                  <th style={{ padding: "6px" }}>Mục đích (1–7)</th>
                  <th style={{ padding: "6px" }}>Điểm</th>
                  <th style={{ padding: "6px" }}></th>
                </tr>
              </thead>
              <tbody>
                {rules.map((r) => (
                  <tr key={r.id} style={{ borderBottom: "1px solid #f1f5f9" }}>
                    <td style={{ padding: "6px" }}>
                      <input
                        type="checkbox"
                        checked={r.enabled}
                        onChange={(e) =>
                          setRules((prev) =>
                            prev.map((x) =>
                              x.id === r.id ? { ...x, enabled: e.target.checked } : x
                            )
                          )
                        }
                      />
                    </td>
                    <td style={{ padding: "6px", fontWeight: 600 }}>
                      {r.match_type === "banner"
                        ? "Banner"
                        : r.match_type === "pill"
                        ? "Nhãn cột"
                        : "Từ khóa"}
                    </td>
                    <td style={{ padding: "6px" }}>{r.pattern}</td>
                    <td style={{ padding: "6px" }}>
                      {SECTION_OPTIONS.find((o) => o.value === r.target_section)?.label ||
                        r.target_section}
                    </td>
                    <td style={{ padding: "6px" }}>{r.weight}</td>
                    <td style={{ padding: "6px", textAlign: "right" }}>
                      <button
                        type="button"
                        aria-label="Xóa quy tắc"
                        onClick={() =>
                          setRules((prev) => prev.filter((x) => x.id !== r.id))
                        }
                        style={{
                          border: "none",
                          background: "transparent",
                          color: "var(--color-destructive)",
                          cursor: "pointer",
                        }}
                      >
                        <Trash2 size={14} />
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>

        <div
          style={{
            padding: "12px 18px",
            borderTop: "1px solid var(--color-border)",
            display: "flex",
            justifyContent: "space-between",
            alignItems: "center",
          }}
        >
          <button
            type="button"
            disabled={saving}
            onClick={() => void handleReset()}
            className="qpn-btn qpn-btn-secondary"
          >
            <RotateCcw size={14} /> Khôi phục mặc định (Tháng 11)
          </button>
          <div style={{ display: "flex", gap: "8px" }}>
            <button type="button" onClick={onClose} className="qpn-btn qpn-btn-secondary">
              Hủy
            </button>
            <button
              type="button"
              disabled={saving}
              onClick={() => void handleSave()}
              className="qpn-btn qpn-btn-primary"
            >
              <Save size={14} /> {saving ? "Đang lưu..." : "Lưu quy tắc"}
            </button>
          </div>
        </div>
      </div>
    </div>
  );
};

const fieldStyle: React.CSSProperties = {
  padding: "6px 8px",
  borderRadius: "6px",
  border: "1px solid var(--color-border)",
  fontSize: "12px",
  background: "#ffffff",
  width: "100%",
};
