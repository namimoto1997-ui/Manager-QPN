import { fireEvent, render, screen } from "@testing-library/react";
import { expect, it } from "vitest";
import { SlidePreview } from "../src/components/SlidePreview";
import type { ContentBlock, ReportSection } from "../src/types/report";

const metadata = { report_title:"", model_name:"", defect_name:"", supplier:"", report_date:"", issue_code:"" };
const image: ContentBlock = {
  id:"qpn", kind:"image", text:null, image_id:"test", image_url:"/test.png",
  caption:"QPN", rows:null, source_slide:2, confidence:1, language_hint:null,
  x:4, y:2, w:17, h:12,
};

function preview(blocks:ContentBlock[], url?:string, dirty=false) {
  const section:ReportSection = {
    section_id:"current_status", order:2, title:"Hiện trạng", status:"populated",
    slides:[{ id:"s2", subtitle:"", blocks, preview_image_url:url, preview_dirty:dirty }],
  };
  return <SlidePreview section={section} slideIndex={0} metadata={metadata}/>;
}

it("restores the status frame once when the master is missing or the preview is edited", () => {
  const {rerender} = render(preview([image]));
  const canvas = screen.getByTestId("slide-preview");
  expect(canvas).toHaveClass("status-sheet");
  expect(canvas.querySelector("strong")).toHaveTextContent("1. HIỆN TRẠNG");
  expect(canvas.querySelector("b")).toHaveTextContent(/Hiện\s*trạng/);
  expect(screen.getByAltText("QPN")).toBeInTheDocument();
  const text = {...image, kind:"text" as const, image_url:null};
  rerender(preview([image, {...text,id:"title",text:"1. HIỆN TRẠNG",y:.4},
    {...text,id:"badge",text:"Hiện\ntrạng",x:1}],"/original.png",true));
  expect(screen.getAllByText("1. HIỆN TRẠNG")).toHaveLength(1);
  expect(canvas.querySelectorAll(":scope > div")).toHaveLength(1);
});

it("uses the PowerPoint image when available and restores the frame if it fails", () => {
  render(preview([image],"/render.png"));
  expect(screen.queryByText("1. HIỆN TRẠNG")).toBeNull();
  fireEvent.error(screen.getByAltText("Preview Hiện trạng"));
  expect(screen.getByText("1. HIỆN TRẠNG")).toBeInTheDocument();
  expect(screen.getByAltText("QPN")).toBeInTheDocument();
});

it("keeps the status frame and content when the image has no source coordinates", () => {
  render(preview([{...image,w:0,h:0}]));
  expect(screen.getByAltText("QPN").closest(".status-sheet")).toBeTruthy();
});
