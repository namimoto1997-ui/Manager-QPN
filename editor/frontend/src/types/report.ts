export type SectionType =
  | "title"
  | "current_status"
  | "root_cause"
  | "temporary_action"
  | "improvement"
  | "control_measure"
  | "effectiveness";

export type BlockKind = "text" | "image" | "table";

export type SectionStatus = "populated" | "missing" | "needs_review" | "edited";

export type ClassifierMode = "offline" | "online";

export interface ContentBlock {
  cover_role?: "heading" | "approval" | "merged_defect" | null;
  column?: 0 | 1;
  id: string;
  kind: BlockKind;
  text: string | null;
  image_id: string | null;
  image_url: string | null;
  caption: string | null;
  rows: string[][] | null;
  source_slide: number | null;
  shape_id?: number | null;
  x?: number;
  y?: number;
  w?: number;
  h?: number;
  fill_hex?: string | null;
  text_hex?: string | null;
  font_size?: number | null;
  bold?: boolean;
  confidence: number;
  language_hint: string | null;
}

export interface SectionSlide {
  template?: "improvement" | "control_measure" | null;
  id: string;
  subtitle: string;
  source_slide?: number | null;
  preview_image_url?: string | null;
  preview_dirty?: boolean;
  blocks: ContentBlock[];
}

export interface ReportSection {
  section_id: SectionType;
  order: number;
  title: string;
  status: SectionStatus;
  slides: SectionSlide[];
}

export interface ReportMetadata {
  report_title: string;
  model_name: string;
  defect_name: string;
  supplier: string;
  report_date: string;
  issue_code: string;
}

export interface StandardizedReport {
  session_id: string;
  source_filename: string;
  classifier_mode: ClassifierMode;
  slide_w_cm?: number;
  slide_h_cm?: number;
  metadata: ReportMetadata;
  sections: ReportSection[];
  unassigned_blocks: ContentBlock[];
}

export interface SourceSummary {
  session_id: string;
  filename: string;
  size_bytes: number;
  slide_count: number;
  image_count: number;
  table_count: number;
  has_korean: boolean;
}

export interface StandardizeConfig {
  mode: ClassifierMode;
  api_key?: string;
  api_base_url?: string;
  model?: string;
}

export type RuleMatchType = "banner" | "pill" | "keyword";

export interface RuleItem {
  id: string;
  match_type: RuleMatchType;
  pattern: string;
  target_section: SectionType;
  weight: number;
  enabled: boolean;
}
