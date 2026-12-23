import React, { useEffect, useRef, useState } from "react";
import { Download, AlertCircle, CheckCircle2, Layers, RefreshCw, BookOpen, ExternalLink } from "lucide-react";
import {
  extractSupplement,
  exportReportPptx,
  openInPowerPoint,
  renderReportPreview,
  standardizeReport,
  translateTextBlock,
  updateReport,
  uploadReportFile,
  uploadSectionImage,
} from "./api/client";
import { RulesModal } from "./components/RulesModal";
import { SectionEditor } from "./components/SectionEditor";
import { SectionTabs } from "./components/SectionTabs";
import { SlidePreview } from "./components/SlidePreview";
import { UnassignedTray } from "./components/UnassignedTray";
import { UploadDropzone } from "./components/UploadDropzone";
import type {
  ContentBlock,
  ReportMetadata,
  SectionType,
  SourceSummary,
  StandardizeConfig,
  StandardizedReport,
} from "./types/report";

const linkedSession = new URLSearchParams(location.search).get("edit");
const bridge = (window as Window & { chrome?: { webview?: {
  postMessage: (message: unknown) => void;
  addEventListener: (name: string, callback: (event: MessageEvent) => void) => void;
  removeEventListener: (name: string, callback: (event: MessageEvent) => void) => void;
} } }).chrome?.webview;

export const App: React.FC = () => {
  const [summary, setSummary] = useState<SourceSummary | null>(null);
  const [report, setReport] = useState<StandardizedReport | null>(null);
  const [activeSectionId, setActiveSectionId] = useState<SectionType>("title");
  const [improvementSlideIdx, setImprovementSlideIdx] = useState(0);
  const [extra, setExtra] = useState<{name:string; items:ContentBlock[]}>({name:"",items:[]});
  const [filter, setFilter] = useState("all");
  const [picked, setPicked] = useState<string[]>([]);
  const [reading, setReading] = useState(false);
  const [busy, setBusy] = useState(false);
  const [rulesOpen, setRulesOpen] = useState(false);
  const [renderingPreview, setRenderingPreview] = useState(false);
  const [exporting, setExporting] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [lastAiConfig, setLastAiConfig] = useState<StandardizeConfig>({ mode: "offline" });
  const saveTimerRef = useRef<number | null>(null);
  const started = useRef(false);
  useEffect(() => {
    if (!linkedSession || !bridge) return;
    const onResult = (event: MessageEvent) => {
      setExporting(false);
      setError(event.data.error ?? null);
    };
    bridge.addEventListener("message", onResult);
    if (!started.current) {
      started.current = true;
      setBusy(true);
      void standardizeReport(linkedSession, { mode: "offline" })
        .then(setReport)
        .catch(err => setError(String(err)))
        .finally(() => setBusy(false));
    }
    return () => bridge.removeEventListener("message", onResult);
  }, []);

  useEffect(() => {
    return () => {
      if (saveTimerRef.current) window.clearTimeout(saveTimerRef.current);
    };
  }, []);

  const persistReport = (next: StandardizedReport) => {
    setReport(next);
    if (saveTimerRef.current) window.clearTimeout(saveTimerRef.current);
    saveTimerRef.current = window.setTimeout(() => {
      void updateReport(next.session_id, next)
        .then(async () => {
          const hasDirty = next.sections.some((s) => s.slides.some((sl) => sl.preview_dirty));
          if (hasDirty && !bridge) {
            try {
              const refreshed = await renderReportPreview(next.session_id);
              setReport((curr) => (curr === next ? refreshed : curr));
            } catch {
              // Ignore if PowerPoint COM is unavailable
            }
          }
        })
        .catch((err) => {
          setError(err instanceof Error ? err.message : "Lỗi lưu thay đổi");
        });
    }, 500);
  };

  const handleUpload = async (file: File) => {
    if (reading) return;
    setError(null);
    setNotice(null);
    setBusy(true);
    try {
      const res = await uploadReportFile(file);
      setExtra({name:"",items:[]});
      setPicked([]);
      setSummary(res);
      setReport(null);
      setActiveSectionId("title");
      setImprovementSlideIdx(0);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Không thể tải file lên");
    } finally {
      setBusy(false);
    }
  };

  const handleStandardize = async (config: StandardizeConfig) => {
    if (!summary) return;
    setError(null);
    setNotice(null);
    setBusy(true);
    setLastAiConfig(config);
    try {
      const std = await standardizeReport(summary.session_id, config);
      setReport(std);
      setStep(2);
      setActiveSectionId("title");
      setImprovementSlideIdx(0);
      if (config.mode === "online" && std.classifier_mode === "offline") {
        setNotice("AI trực tuyến không khả dụng — đã tự động chuyển về chế độ ngoại tuyến.");
      } else {
        setNotice("Đã chuẩn hóa báo cáo sang cấu trúc 7 mục.");
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : "Lỗi chuẩn hóa báo cáo");
    } finally {
      setBusy(false);
    }
  };

  const handleExport = async () => {
    if (!report) return;
    setError(null);
    setExporting(true);
    try {
      await updateReport(report.session_id, report);
      const blob = await exportReportPptx(report.session_id);
      const url = URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = url;
      a.download = `${report.metadata.model_name || "QPN_Report"}_ChuanHoa_7Muc.pptx`;
      a.click();
      URL.revokeObjectURL(url);
      setNotice("Đã xuất file .pptx chuẩn 7 mục.");
    } catch (err) {
      setError(err instanceof Error ? err.message : "Không thể xuất file .pptx");
    } finally {
      setExporting(false);
    }
  };

  const activeSection = report?.sections.find((s) => s.section_id === activeSectionId);
  const currentSlideIdx = improvementSlideIdx;
  const sectionTitles =
    report?.sections.map((s) => ({ section_id: s.section_id, title: s.title })) ?? [];

  const updateActiveSection = (
    updater: (sec: NonNullable<typeof activeSection>) => NonNullable<typeof activeSection>
  ) => {
    if (!report || !activeSection) return;
    const updatedSec = updater(activeSection);
    const markedSec = {
      ...updatedSec,
      slides: updatedSec.slides.map((sl, idx) =>
        idx === currentSlideIdx ? { ...sl, preview_dirty: true } : sl
      ),
    };
    const hasAnyContent = markedSec.slides.some((sl) => sl.template || sl.blocks.length > 0);
    const finalSec = {
      ...markedSec,
      status: hasAnyContent ? ("edited" as const) : ("missing" as const),
    };
    const heading = finalSec.slides[0]?.blocks.find(b=>b.cover_role==="heading");
    persistReport({
      ...report,
      metadata: heading ? {...report.metadata,report_title:heading.text ?? ""} : report.metadata,
      sections: report.sections.map((s) =>
        s.section_id === activeSection.section_id ? finalSec : s
      ),
    });
  };

  const handleRefreshPptPreview = async () => {
    if (!report) return;
    setRenderingPreview(true);
    try {
      await updateReport(report.session_id, report);
      const refreshed = await renderReportPreview(report.session_id);
      setReport(current => current === report ? refreshed : current);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Không thể làm mới ảnh PowerPoint");
    } finally {
      setRenderingPreview(false);
    }
  };

  const handleUpdateMetadata = (nextMeta: ReportMetadata) => {
    if (!report) return;
    const model = nextMeta.model_name.trim();
    const defect = nextMeta.defect_name.trim();
    if (nextMeta.model_name !== report.metadata.model_name || nextMeta.defect_name !== report.metadata.defect_name) {
      const lines = nextMeta.report_title.split(/\n(?=LỖI\s)/i);
      if (nextMeta.model_name !== report.metadata.model_name) {
        lines[0] = "ĐỐI SÁCH CẢI TIẾN" + (model ? " MODEL " + model : "");
      }
      if (nextMeta.defect_name !== report.metadata.defect_name) {
        lines.splice(1, lines.length, ...(defect ? ["LỖI " + defect] : []));
      }
      nextMeta = {...nextMeta, report_title:lines.join("\n")};
    }
    persistReport({
      ...report,
      metadata: nextMeta,
      sections: report.sections.map((s) =>
        s.section_id === "title" ? { ...s, status: "edited", slides: s.slides.map((sl,i) =>
          i ? sl : {...sl, preview_dirty:true, blocks:sl.blocks.map(b =>
            b.cover_role === "heading" ? {...b,text:nextMeta.report_title} : b)}
        ) } : s
      ),
    });
  };

  const handleAddTextBlock = () => {
    const newBlock: ContentBlock = {
      id: crypto.randomUUID(),
      kind: "text",
      text: "",
      image_id: null,
      image_url: null,
      caption: null,
      rows: null,
      source_slide: null,
      confidence: 1,
      language_hint: "vi",
    };
    updateActiveSection((sec) => ({
      ...sec,
      slides: sec.slides.map((sl, idx) =>
        idx === currentSlideIdx ? { ...sl, blocks: [...sl.blocks, newBlock] } : sl
      ),
    }));
  };

  const handleAddTableBlock = () => {
    const newBlock: ContentBlock = {
      id: crypto.randomUUID(),
      kind: "table",
      text: null,
      image_id: null,
      image_url: null,
      caption: null,
      rows: [
        ["Hạng mục", "Nội dung"],
        ["", ""],
      ],
      source_slide: null,
      confidence: 1,
      language_hint: "vi",
    };
    updateActiveSection((sec) => ({
      ...sec,
      slides: sec.slides.map((sl, idx) =>
        idx === currentSlideIdx ? { ...sl, blocks: [...sl.blocks, newBlock] } : sl
      ),
    }));
  };

  const handleUploadImage = async (file: File) => {
    if (!report) return;
    setError(null);
    try {
      const uploaded = await uploadSectionImage(report.session_id, file);
      const newBlock: ContentBlock = {
        id: crypto.randomUUID(),
        kind: "image",
        text: null,
        image_id: uploaded.image_id,
        image_url: uploaded.image_url,
        caption: "",
        rows: null,
        source_slide: null,
        confidence: 1,
        language_hint: null,
      };
      updateActiveSection((sec) => ({
        ...sec,
        slides: sec.slides.map((sl, idx) =>
          idx === currentSlideIdx ? { ...sl, blocks: [...sl.blocks, newBlock] } : sl
        ),
      }));
    } catch (err) {
      setError(err instanceof Error ? err.message : "Không thể tải ảnh QPN");
    }
  };

  const handleMoveBlockToSection = (blockId: string, targetSection: SectionType) => {
    if (!report || !activeSection || targetSection === activeSection.section_id) return;
    let moved: ContentBlock | null = null;
    const nextSections = report.sections.map((sec) => {
      if (sec.section_id === activeSection.section_id) {
        const slides = sec.slides.map((sl) => {
          const found = sl.blocks.find((b) => b.id === blockId);
          if (found) moved = found;
          return { ...sl, blocks: sl.blocks.filter((b) => b.id !== blockId) };
        });
        const hasContent = slides.some((sl) => sl.template || sl.blocks.length > 0);
        return { ...sec, slides, status: hasContent ? ("edited" as const) : ("missing" as const) };
      }
      return sec;
    });
    if (!moved) return;
    const finalSections = nextSections.map((sec) => {
      if (sec.section_id === targetSection) {
        const slides = sec.slides.map((sl, idx) =>
          idx === 0 ? { ...sl, blocks: [...sl.blocks, moved!] } : sl
        );
        return { ...sec, slides, status: "edited" as const };
      }
      return sec;
    });
    persistReport({ ...report, sections: finalSections });
  };

  const handleAssignUnassigned = (blockId: string, targetSection: SectionType) => {
    if (!report) return;
    const blk = report.unassigned_blocks.find((b) => b.id === blockId);
    if (!blk) return;
    const nextUnassigned = report.unassigned_blocks.filter((b) => b.id !== blockId);
    const nextSections = report.sections.map((sec) => {
      if (sec.section_id === targetSection) {
        const slides = sec.slides.map((sl, idx) =>
          idx === 0 ? { ...sl, blocks: [...sl.blocks, { ...blk, confidence: 1 }] } : sl
        );
        return { ...sec, slides, status: "edited" as const };
      }
      return sec;
    });
    persistReport({ ...report, sections: nextSections, unassigned_blocks: nextUnassigned });
  };

  const handleTranslateBlock = async (blockId: string, text: string) => {
    if (!report) return;
    const workspaceKey = document.documentElement.dataset.workspace === "ready";
    if (!lastAiConfig.api_key && !workspaceKey) {
      setNotice("Cần bật chế độ AI Trực tuyến và nhập API Key để dịch.");
      return;
    }
    try {
      if (workspaceKey && !confirm("Gửi đoạn văn bản này đến API đã cấu hình để dịch?")) return;
      const res = await translateTextBlock(report.session_id, {
        text,
        target_lang: "vi",
        api_key: workspaceKey ? "workspace" : lastAiConfig.api_key,
        api_base_url: lastAiConfig.api_base_url,
        model: lastAiConfig.model,
      });
      if (!res.used_online) {
        setNotice("Không thể gọi dịch vụ dịch trực tuyến — giữ nguyên nội dung gốc.");
        return;
      }
      updateActiveSection((sec) => ({
        ...sec,
        slides: sec.slides.map((sl, idx) =>
          idx === currentSlideIdx
            ? {
                ...sl,
                blocks: sl.blocks.map((b) =>
                  b.id === blockId ? { ...b, text: res.translated_text } : b
                ),
              }
            : sl
        ),
      }));
    } catch {
      setNotice("Lỗi khi dịch văn bản.");
    }
  };

  const [step, setStep] = useState(linkedSession ? 3 : 1);
  const code = new URLSearchParams(location.search).get("code");
  const names = ["Trang tiêu đề", "Hiện trạng · Ảnh QPN", "Nguyên nhân", "Xử lý tạm thời",
    "Nội dung cải tiến", "Đối sách kiểm soát", "Hiệu quả cải tiến"];
  const slides = report?.sections.flatMap(s => s.slides.flatMap((sl, index) =>
    s.status === "missing" && !sl.template && !sl.blocks.length && !sl.source_slide && s.section_id !== "title"
      ? [] : [{ section: s, index, slide: sl }])) ?? [];
  const select = (id: SectionType, index = 0) => {
    setActiveSectionId(id);
    setImprovementSlideIdx(index);
  };
  const session = report?.session_id ?? summary?.session_id;
  const supplement = <div className="supplement">
    <label className="qpn-btn qpn-btn-secondary">
      {reading ? "Đang tách nội dung…" : extra.name ? "Đổi tệp phụ" : "Thêm tệp phụ (.pptx)"}
      <input hidden type="file" accept=".pptx" disabled={!session || busy || reading}
        onChange={async e=>{
          const file=e.target.files?.[0];
          e.target.value="";
          if (!file || !session) return;
          setReading(true); setError(null);
          try {
            const items=await extractSupplement(session,file);
            setExtra({name:file.name,items}); setPicked([]); setFilter("all");
          } catch(err) {setError(err instanceof Error ? err.message : "Không đọc được tệp phụ");}
          finally {setReading(false);}
        }}/>
    </label>
    <small>{extra.name ? extra.name+" · "+extra.items.length+" mục" : session ? "Chọn chữ, bảng và ảnh ở bước Sửa 7 mục." : "Nạp tệp chính trước."}</small>
  </div>;
  const target = activeSection?.slides[currentSlideIdx];
  const addTemplate = (kind:"improvement"|"control_measure") => {
    if (!report) return;
    const section=report.sections.find(s=>s.section_id===kind)!;
    const previous=section.slides.filter(sl=>sl.source_slide || sl.template || sl.blocks.length);
    const subtitle=kind==="improvement"?"4. ĐỐI SÁCH CẢI TIẾN":"5. ĐỐI SÁCH KIỂM SOÁT";
    const slide={id:crypto.randomUUID(),template:kind,subtitle,blocks:[]};
    persistReport({...report,sections:report.sections.map(s=>s===section ?
      {...s,status:"edited",slides:[...previous,slide]} : s)});
    select(kind,previous.length);
  };
  const insert = (column:0|1) => {
    if (!target?.template) return;
    const blocks=extra.items.filter(b=>picked.includes(b.id)).map(b=>({
      ...b,id:crypto.randomUUID(),shape_id:null,source_slide:null,column
    }));
    updateActiveSection(sec=>({...sec,slides:sec.slides.map(sl=>sl===target ?
      {...sl,blocks:[...sl.blocks,...blocks]} : sl)}));
    setPicked([]);
  };
  const navigate = (next: number) => {
    if (next === 4 && slides.length && !slides.some(x => x.section === activeSection && x.index === currentSlideIdx))
      select(slides[0].section.section_id, slides[0].index);
    setStep(next);
  };
  return (
    <div className="desk">
      <header className="toolbar">
        <div style={{flex:1,minWidth:0}}>
          <h1>Chuẩn hóa báo cáo QPN</h1>
          <small>{code ? "Hồ sơ " + code : step === 1 ? "PowerPoint · Xử lý cục bộ" : summary?.filename}</small>
        </div>
        <button className="qpn-btn qpn-btn-secondary" onClick={() => setRulesOpen(true)}><BookOpen size={16}/> Quy tắc phân loại</button>
        {report && (step===2 || step===3) &&
          <button className="qpn-btn qpn-btn-primary" onClick={()=>navigate(step+1)}>
            {step === 2 ? "Sửa 7 mục" : "Kiểm tra bản xuất"} →</button>}
        {report && step===4 && <button className="qpn-btn qpn-btn-secondary" disabled={exporting}
          onClick={()=>void handleExport()}><Download size={16}/>Xuất bản sao PPTX</button>}
        {report && linkedSession && bridge && step>=3 &&
          <button className="qpn-btn qpn-btn-primary" disabled={busy||exporting||renderingPreview}
            onClick={()=>{setExporting(true);bridge.postMessage(report)}}>
            {exporting?"Đang lưu…":"Lưu về hồ sơ"}</button>}
      </header>
      <nav className="qpn-card steps">
        {["Nạp PowerPoint","Phân loại","Sửa 7 mục","Xem trước & xuất"].map((name,i)=>
          <button key={name} disabled={reading || busy || exporting || (i===0 ? !!linkedSession : !report)}
            aria-current={step===i+1?"step":undefined} onClick={()=>navigate(i+1)}>
            <b>{step>i+1?"✓":i+1}</b>{name}
          </button>)}
      </nav>
      <main>
        {linkedSession && busy && <p>Đang chuẩn hóa tài liệu từ hồ sơ…</p>}
        {!linkedSession && step===1 && <div className="source">
          <div className="qpn-card file"><h2>Tệp chính · Chuẩn hóa theo quy tắc</h2>
            <UploadDropzone summary={summary} busy={busy || reading} onUpload={handleUpload} onStandardize={handleStandardize}/>
            <p>Giữ nguyên tệp gốc. Chọn tệp để xem số slide, ảnh và bảng trước khi phân loại.</p>
          </div>
          <div className="qpn-card box">
            <h2>Tệp phụ · Tùy chọn</h2>
            {supplement}
            <h2>Thiết lập chuẩn hóa</h2>
            <p className="mode"><Layers size={17}/> {document.documentElement.dataset.workspace==="ready"?"Đã cấu hình API dùng chung":"Hỗ trợ xử lý ngoại tuyến"}</p>
            <p>Chọn chế độ phân loại sau khi nạp tệp.</p>
            <h2>Cấu trúc báo cáo</h2>
            {names.map((name,i)=><div className="structure" key={name}><b>0{i+1}</b>{name}</div>)}
          </div>
        </div>}

        {error && (
          <div
            role="alert"
            style={{
              display: "flex",
              alignItems: "center",
              gap: "8px",
              padding: "10px 14px",
              borderRadius: "8px",
              background: "var(--color-destructive-soft)",
              color: "var(--color-destructive)",
              fontSize: "13px",
              fontWeight: 500,
            }}
          >
            <AlertCircle size={16} />
            <span>{error}</span>
          </div>
        )}

        {notice && !error && (
          <div
            style={{
              display: "flex",
              alignItems: "center",
              gap: "8px",
              padding: "9px 14px",
              borderRadius: "8px",
              background: "var(--color-primary-soft)",
              color: "var(--color-primary-hover)",
              fontSize: "13px",
              fontWeight: 600,
            }}
          >
            <CheckCircle2 size={16} />
            <span>{notice}</span>
          </div>
        )}

        {report && activeSection && step>1 && <>
          {step===2 && <div className="source">
            <div className="qpn-card box">
              <h2>Kết quả phân loại</h2>
              <table><thead><tr><th>Mục báo cáo</th><th>Slide nguồn</th><th>Trạng thái</th></tr></thead>
              <tbody>{report.sections.map(s=><tr key={s.section_id}>
                <td><button onClick={()=>{select(s.section_id);navigate(3)}}>{s.title}</button></td>
                <td>{s.slides.map(sl=>sl.source_slide).filter(Boolean).join(", ") || "—"}</td>
                <td><span className={"pill "+s.status}>{{missing:"Thiếu",edited:"Đã sửa",populated:"Đã phân loại",needs_review:"Cần kiểm tra"}[s.status]}</span></td>
              </tr>)}</tbody></table>
            </div>
            <div>{!report.unassigned_blocks.length && <div className="qpn-card box"><h2>Đã phân loại hết các khối</h2><p>Kiểm tra các mục còn thiếu trước khi xuất.</p></div>}
            <UnassignedTray
                blocks={report.unassigned_blocks}
                sectionTitles={sectionTitles}
                onAssignBlock={handleAssignUnassigned}
                onDeleteBlock={(blockId) =>
                  persistReport({
                    ...report,
                    unassigned_blocks: report.unassigned_blocks.filter((b) => b.id !== blockId),
                  })
                }
              />
            </div>
          </div>}
          {step===3 && <div className="tabs">
            <SectionTabs sections={report.sections} activeSectionId={activeSectionId} onSelect={id=>select(id)}/>
          </div>}
          {step>=3 && <div className={step===4?"final-view":"edit-view"}>
            {step===3 &&
            <section
              className="qpn-card"
              style={{
                padding: "16px",
                maxHeight: "calc(100vh - 200px)",
                overflowY: "auto",
              }}
            >
              <div className="assembly">
                <strong>Thêm slide trắng theo mẫu</strong>
                <div className="choices">{(["improvement","control_measure"] as const).map(kind=>
                  <button key={kind} className="qpn-btn qpn-btn-secondary" onClick={()=>addTemplate(kind)}>
                    + {kind==="improvement"?"Công đoạn":"Kiểm soát"}</button>)}</div>
                {supplement}
                {extra.items.length>0 && (target?.template ? <>
                  <select aria-label="Lọc nội dung phụ" value={filter} onChange={e=>setFilter(e.target.value)}>
                    <option value="all">Tất cả nội dung</option><option value="text">Văn bản</option>
                    <option value="image">Hình ảnh</option><option value="table">Bảng</option>
                  </select>
                  <div className="pool">{extra.items.filter(b=>filter==="all"||filter===b.kind).map(b=>
                    <label key={b.id}><input type="checkbox" checked={picked.includes(b.id)}
                      onChange={e=>setPicked(e.target.checked?[...picked,b.id]:picked.filter(id=>id!==b.id))}/>
                      <small>Slide {b.source_slide}</small>
                      {b.image_url?<img src={b.image_url} alt="Ảnh phụ"/>:<span>{b.text || b.rows?.map(r=>r.join(" · ")).join("\n")}</span>}
                    </label>)}</div>
                  <strong>Chèn {picked.length} mục vào slide {currentSlideIdx+1}</strong>
                  <div className="choices">{["Chèn bên trái","Chèn bên phải"].map((label,i)=>
                    <button className="qpn-btn qpn-btn-primary" key={label} disabled={!picked.length || reading}
                      onClick={()=>insert(i===0?0:1)}>{label}</button>)}</div>
                </> : <small>Thêm hoặc chọn slide theo mẫu để chèn nội dung.</small>)}
              </div>
              <SectionEditor
                linked={Boolean(linkedSession)}
                section={activeSection}
                slideIndex={currentSlideIdx}
                metadata={report.metadata}
                sectionTitles={sectionTitles}
                onSelectSlideIndex={setImprovementSlideIdx}
                onUpdateMetadata={handleUpdateMetadata}
                onUpdateSlideSubtitle={(subtitle) =>
                  updateActiveSection((sec) => ({
                    ...sec,
                    slides: sec.slides.map((sl, idx) =>
                      idx === currentSlideIdx ? { ...sl, subtitle } : sl
                    ),
                  }))
                }
                onAddImprovementSlide={()=>addTemplate(activeSectionId==="control_measure"?"control_measure":"improvement")}
                onDeleteImprovementSlide={(idx) => {
                  if (activeSection.slides.length <= 1) return;
                  updateActiveSection((sec) => ({
                    ...sec,
                    slides: sec.slides.filter((_, i) => i !== idx),
                  }));
                  setImprovementSlideIdx(Math.max(0, idx - 1));
                }}
                onMoveImprovementSlide={(idx, delta) => {
                  const target = idx + delta;
                  if (target < 0 || target >= activeSection.slides.length) return;
                  updateActiveSection((sec) => {
                    const copy = [...sec.slides];
                    const [item] = copy.splice(idx, 1);
                    copy.splice(target, 0, item);
                    return { ...sec, slides: copy };
                  });
                  setImprovementSlideIdx(target);
                }}
                onAddTextBlock={handleAddTextBlock}
                onAddTableBlock={handleAddTableBlock}
                onUploadImage={handleUploadImage}
                onUpdateBlock={(blockId, patch) =>
                  updateActiveSection((sec) => ({
                    ...sec,
                    slides: sec.slides.map((sl, idx) =>
                      idx === currentSlideIdx
                        ? {
                            ...sl,
                            blocks: sl.blocks.map((b) =>
                              b.id === blockId ? { ...b, ...patch } : b
                            ),
                          }
                        : sl
                    ),
                  }))
                }
                onDeleteBlock={(blockId) =>
                  updateActiveSection((sec) => ({
                    ...sec,
                    slides: sec.slides.map((sl, idx) =>
                      idx === currentSlideIdx
                        ? { ...sl, blocks: sl.blocks.filter((b) => b.id !== blockId) }
                        : sl
                    ),
                  }))
                }
                onMoveBlockToSection={handleMoveBlockToSection}
                onTranslateBlock={handleTranslateBlock}
              />
            </section>}

            <section className="qpn-preview-pane" style={{ position: "sticky", top: "16px" }}>
              <div
                style={{
                  display: "flex",
                  justifyContent: "space-between",
                  alignItems: "center",
                  marginBottom: "8px",
                }}
              >
                <span
                  style={{
                    fontSize: "12px",
                    fontWeight: 700,
                    color: "var(--color-muted-foreground)",
                    textTransform: "uppercase",
                    letterSpacing: "0.04em",
                  }}
                >
                  Xem trước · {activeSection.title}
                </span>
                <span
                  style={{
                    fontSize: "11px",
                    color: "var(--color-muted-foreground)",
                    fontWeight: 600,
                    display: "inline-flex",
                    alignItems: "center",
                    gap: "8px",
                  }}
                >
                  {!bridge && activeSection.slides[currentSlideIdx]?.preview_dirty && (
                    <button
                      type="button"
                      disabled={renderingPreview}
                      onClick={() => void handleRefreshPptPreview()}
                      className="qpn-btn qpn-btn-secondary"
                      style={{ padding: "3px 8px", fontSize: "11px" }}
                    >
                      <RefreshCw size={12} />
                      {renderingPreview ? "Đang render..." : "Cập nhật ảnh PowerPoint"}
                    </button>
                  )}
                  <button
                    type="button"
                    onClick={() => void updateReport(report.session_id, report).then(() => openInPowerPoint(report.session_id)).catch(e => setError(String(e)))}
                    className="qpn-btn qpn-btn-secondary"
                    style={{ padding: "3px 8px", fontSize: "11px" }}
                  >
                    <ExternalLink size={12} /> Mở bằng PowerPoint
                  </button>
                  <span>
                    {report.slide_w_cm ?? 25.4} × {report.slide_h_cm ?? 14.3} cm
                  </span>
                </span>
              </div>
              <SlidePreview
                section={activeSection}
                slideIndex={currentSlideIdx}
                metadata={report.metadata}
                slideW={report.slide_w_cm}
                slideH={report.slide_h_cm}
              />
            </section>
            {step===4 && <div className="qpn-card box">
              <h2>Thông tin bản xuất</h2>
              <p>{code ? "Hồ sơ " + code + " · Lưu thành bản mới" : summary?.filename}</p>
              <h3>{slides.length} slide · PowerPoint</h3>
              <div className="pages">{slides.map(({section,index,slide},i)=>
                <button key={slide.id} className={"qpn-btn "+(activeSection===section && index===currentSlideIdx?"qpn-btn-primary":"qpn-btn-secondary")}
                  onClick={()=>select(section.section_id,index)}>{i+1}</button>)}</div>
              <p>{report.sections.filter(s=>s.status==="missing").length} mục thiếu nội dung</p>
              <button className="qpn-btn qpn-btn-secondary" onClick={()=>navigate(2)}>Chưa phân loại ({report.unassigned_blocks.length})</button>
              <p><button className="qpn-btn qpn-btn-secondary" onClick={()=>navigate(3)}>← Quay lại chỉnh sửa</button></p>
            </div>}
          </div>}
        </>}
      </main>

      <RulesModal
        open={rulesOpen}
        onClose={() => setRulesOpen(false)}
        onSaved={() =>
          setNotice("Đã lưu bộ quy tắc mới — bấm Chuẩn hóa lại để áp dụng cho file hiện tại.")
        }
      />
    </div>
  );
};

export default App;
