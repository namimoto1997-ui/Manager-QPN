import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import App from "../src/App";
import * as client from "../src/api/client";
import type { StandardizedReport } from "../src/types/report";

const mockReport: StandardizedReport = {
  session_id: "sess-1",
  source_filename: "sample.pptx",
  classifier_mode: "offline",
  metadata: {
    report_title: "ĐỐI SÁCH MODEL A165",
    model_name: "A165",
    defect_name: "Xước",
    supplier: "DRT",
    report_date: "26.06.2026",
    issue_code: "990101001-VOC",
  },
  sections: [
    { section_id: "title", order: 1, title: "1. Trang tiêu đề", status: "populated", slides: [{ id: "s1", subtitle: "", blocks: [] }] },
    { section_id: "current_status", order: 2, title: "2. Hiện trạng: Ảnh QPN", status: "populated", slides: [{ id: "s2", subtitle: "", blocks: [{ id: "b2", kind: "text", text: "Lỗi xước cam deco", image_id: null, image_url: null, caption: null, rows: null, source_slide: 2, confidence: 0.9, language_hint: "vi" }] }] },
    { section_id: "root_cause", order: 3, title: "3. Nguyên nhân", status: "populated", slides: [{ id: "s3", subtitle: "", blocks: [{ id: "b3", kind: "text", text: "Do khay nhựa cọ xát", image_id: null, image_url: null, caption: null, rows: null, source_slide: 2, confidence: 0.9, language_hint: "vi" }] }] },
    { section_id: "temporary_action", order: 4, title: "4. Phương pháp xử lí tạm thời", status: "missing", slides: [{ id: "s4", subtitle: "", blocks: [] }] },
    { section_id: "improvement", order: 5, title: "5. Nội dung cải tiến", status: "populated", slides: [{ id: "s5-1", subtitle: "Bước 1", blocks: [] }, { id: "s5-2", subtitle: "Bước 2", blocks: [] }] },
    { section_id: "control_measure", order: 6, title: "6. Đối sách kiểm soát", status: "missing", slides: [{ id: "s6", subtitle: "", blocks: [] }] },
    { section_id: "effectiveness", order: 7, title: "7. Hiệu quả cải tiến", status: "missing", slides: [{ id: "s7", subtitle: "", blocks: [] }] },
  ],
  unassigned_blocks: [],
};

describe("QPN Report Standardizer App", () => {
  it("synchronizes 7-tab navigation and Section 5 multi-slide with SlidePreview", async () => {
    vi.spyOn(client, "uploadReportFile").mockResolvedValue({
      session_id: "sess-1",
      filename: "sample.pptx",
      size_bytes: 1024,
      slide_count: 6,
      image_count: 2,
      table_count: 0,
      has_korean: false,
    });
    const coverReport = structuredClone(mockReport);
    const title = coverReport.sections[0].slides[0];
    const base = coverReport.sections[1].slides[0].blocks[0];
    title.blocks = [
      {...base, id:"heading", cover_role:"heading", text:"ĐỐI SÁCH CẢI TIẾN MODEL A165\nLỖI Xước"},
      {...base, id:"approval", cover_role:"approval", kind:"table", text:null,
       rows:[["Approval","Creator","Check","Confirm"],["","","",""],["Position","PIC","Manager","Manager"],["Date","","",""]]},
    ];
    coverReport.metadata.report_title = title.blocks[0].text!;
    vi.spyOn(client, "standardizeReport").mockResolvedValue(coverReport);
    vi.spyOn(client, "updateReport").mockResolvedValue(mockReport);

    const { container } = render(<App />);
    const fileInput = container.querySelector('input[type="file"]') as HTMLInputElement;
    const file = new File(["dummy"], "sample.pptx", {
      type: "application/vnd.openxmlformats-officedocument.presentationml.presentation",
    });
    fireEvent.change(fileInput, { target: { files: [file] } });

    await waitFor(() => expect(screen.getByText("sample.pptx")).toBeInTheDocument());
    fireEvent.click(screen.getByRole("button", { name: /Chuẩn hóa/i }));

    fireEvent.click(await screen.findByText("Sửa 7 mục →"));
    await waitFor(() => expect(screen.getByTestId("slide-preview")).toHaveAttribute("data-section-id", "title"));

    const preview = screen.getByTestId("slide-preview");
    expect(preview.querySelector("td")?.rowSpan).toBe(2);
    expect(preview).toHaveTextContent("Approval");
    fireEvent.change(screen.getByLabelText("Model"), {target:{value:"B725 REAR"}});
    fireEvent.change(screen.getByLabelText("Lỗi QPN"), {target:{value:"XƯỚC VỎ"}});
    expect(preview.querySelector(".cover-sheet > div")?.textContent)
      .toBe("ĐỐI SÁCH CẢI TIẾN MODEL B725 REAR\nLỖI XƯỚC VỎ");

    fireEvent.click(screen.getByRole("tab", { name: /3\. Nguyên nhân/i }));
    expect(screen.getByTestId("slide-preview")).toHaveAttribute("data-section-id", "root_cause");
    expect(screen.getByTestId("slide-preview")).toHaveTextContent("Do khay nhựa cọ xát");

    fireEvent.click(screen.getByRole("tab", { name: /5\. Nội dung cải tiến/i }));
    expect(screen.getByTestId("slide-preview")).toHaveAttribute("data-section-id", "improvement");
    fireEvent.click(screen.getByRole("button", { name: "Slide 2" }));
    expect(screen.getByTestId("slide-preview")).toHaveTextContent("Bước 2");
    fireEvent.click(screen.getByText("Kiểm tra bản xuất →"));
    expect(screen.getByText("Thông tin bản xuất")).toBeInTheDocument();
    expect(screen.getByTestId("slide-preview")).toHaveTextContent("Bước 2");
  });

  it("reassigns blocks across sections and assigns from UnassignedTray", async () => {
    const reportWithUnassigned: StandardizedReport = {
      ...mockReport,
      unassigned_blocks: [
        {
          id: "u1",
          kind: "text",
          text: "Ghi chú kiểm soát OQC bổ sung",
          image_id: null,
          image_url: null,
          caption: null,
          rows: null,
          source_slide: 4,
          confidence: 0.3,
          language_hint: "vi",
        },
      ],
    };

    vi.spyOn(client, "uploadReportFile").mockResolvedValue({
      session_id: "sess-1",
      filename: "sample.pptx",
      size_bytes: 1024,
      slide_count: 6,
      image_count: 0,
      table_count: 0,
      has_korean: false,
    });
    vi.spyOn(client, "standardizeReport").mockResolvedValue(reportWithUnassigned);
    vi.spyOn(client, "updateReport").mockResolvedValue(reportWithUnassigned);

    const { container } = render(<App />);
    const fileInput = container.querySelector('input[type="file"]') as HTMLInputElement;
    const file = new File(["dummy"], "sample.pptx", {
      type: "application/vnd.openxmlformats-officedocument.presentationml.presentation",
    });
    fireEvent.change(fileInput, { target: { files: [file] } });
    await waitFor(() => expect(screen.getByText("sample.pptx")).toBeInTheDocument());
    fireEvent.click(screen.getByRole("button", { name: /Chuẩn hóa/i }));
    await waitFor(() => expect(screen.getByText(/Chưa phân loại/i)).toBeInTheDocument());

    // Assign unassigned block u1 to 6. Đối sách kiểm soát
    const assignSelect = screen.getByDisplayValue("Gán vào mục...");
    fireEvent.change(assignSelect, { target: { value: "control_measure" } });
    expect(screen.queryByText(/Chưa phân loại/i)).not.toBeInTheDocument();

    fireEvent.click(screen.getByText("Sửa 7 mục →"));
    fireEvent.click(screen.getByRole("tab", { name: /6\. Đối sách kiểm soát/i }));
    expect(screen.getByTestId("slide-preview")).toHaveTextContent("Ghi chú kiểm soát OQC bổ sung");

    // Move block from 6. Đối sách kiểm soát to 7. Hiệu quả cải tiến
    const moveSelect = screen.getByLabelText("Chuyển sang mục khác");
    fireEvent.change(moveSelect, { target: { value: "effectiveness" } });
    fireEvent.click(screen.getByRole("tab", { name: /7\. Hiệu quả cải tiến/i }));
    expect(screen.getByTestId("slide-preview")).toHaveTextContent("Ghi chú kiểm soát OQC bổ sung");
  });
});

it("imports only checked content into the chosen template and keeps the other one blank", async () => {
  vi.spyOn(client,"uploadReportFile").mockResolvedValue({
    filename:"primary.pptx",session_id:"sess-1",size_bytes:500,slide_count:3,image_count:0,table_count:0,has_korean:false
  });
  vi.spyOn(client,"standardizeReport").mockResolvedValue(mockReport);
  vi.spyOn(client,"updateReport").mockResolvedValue(mockReport);
  const item=mockReport.sections[1].slides[0].blocks[0];
  vi.spyOn(client,"extractSupplement").mockResolvedValue([
    {...item,id:"one",text:"Selected text"}, {...item,id:"two",text:"Skipped text"}
  ]);
  const {container}=render(<App/>);
  fireEvent.change(container.querySelector('input[type=file]')!,{target:{files:[new File(["x"],"primary.pptx")]}});
  await screen.findByText("primary.pptx");
  fireEvent.change(container.querySelector('.supplement input')!,{target:{files:[new File(["x"],"extra.pptx")]}});
  await screen.findByText(/extra.pptx/);
  fireEvent.click(screen.getByRole("button",{name:/Chuẩn hóa/i}));
  fireEvent.click(await screen.findByText("Sửa 7 mục →"));
  fireEvent.click(screen.getByText("+ Công đoạn"));
  expect(screen.getByTestId("slide-preview")).toHaveTextContent("4. ĐỐI SÁCH CẢI TIẾN");
  fireEvent.click(screen.getByText("Selected text"));
  fireEvent.click(screen.getByRole("button",{name:"Chèn bên phải"}));
  expect(screen.getByTestId("slide-preview")).toHaveTextContent("Selected text");
  expect(screen.getByTestId("slide-preview")).not.toHaveTextContent("Skipped text");
  fireEvent.click(screen.getByText("+ Kiểm soát"));
  fireEvent.click(screen.getByText("Kiểm tra bản xuất →"));
  expect(screen.getByTestId("slide-preview")).toHaveTextContent("5. ĐỐI SÁCH KIỂM SOÁT");
  expect(screen.getByTestId("slide-preview")).not.toHaveTextContent("Selected text");
});
