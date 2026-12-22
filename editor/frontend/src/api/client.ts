import type {
  ContentBlock,
  SourceSummary,
  StandardizeConfig,
  StandardizedReport,
} from "../types/report";

const API_BASE = "";

async function handleResponse<T>(res: Response): Promise<T> {
  if (!res.ok) {
    let detail = `HTTP ${res.status}`;
    try {
      const data = (await res.json()) as { detail?: string };
      if (data?.detail) detail = data.detail;
    } catch {
      // ignore non-json error body
    }
    throw new Error(detail);
  }
  return (await res.json()) as T;
}

export async function extractSupplement(session: string, file: File) {
  const body = new FormData();
  body.append("file", file);
  return handleResponse<ContentBlock[]>(await fetch(`/api/sessions/${session}/supplement`, { method: "POST", body }));
}

export async function uploadReportFile(file: File): Promise<SourceSummary> {
  const form = new FormData();
  form.append("file", file);
  const res = await fetch(`${API_BASE}/api/sessions/upload`, {
    method: "POST",
    body: form,
  });
  return handleResponse<SourceSummary>(res);
}

export async function standardizeReport(
  sessionId: string,
  config: StandardizeConfig
): Promise<StandardizedReport> {
  const res = await fetch(`${API_BASE}/api/sessions/${sessionId}/standardize`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(config),
  });
  return handleResponse<StandardizedReport>(res);
}

export async function getReport(sessionId: string): Promise<StandardizedReport> {
  const res = await fetch(`${API_BASE}/api/sessions/${sessionId}`);
  return handleResponse<StandardizedReport>(res);
}

export async function updateReport(
  sessionId: string,
  report: StandardizedReport
): Promise<StandardizedReport> {
  const res = await fetch(`${API_BASE}/api/sessions/${sessionId}/report`, {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(report),
  });
  return handleResponse<StandardizedReport>(res);
}

export async function uploadSectionImage(
  sessionId: string,
  file: File
): Promise<{ image_id: string; image_url: string }> {
  const form = new FormData();
  form.append("file", file);
  const res = await fetch(`${API_BASE}/api/sessions/${sessionId}/images`, {
    method: "POST",
    body: form,
  });
  return handleResponse<{ image_id: string; image_url: string }>(res);
}

export async function translateTextBlock(
  sessionId: string,
  payload: {
    text: string;
    target_lang?: string;
    api_key?: string;
    api_base_url?: string;
    model?: string;
  }
): Promise<{ translated_text: string; used_online: boolean }> {
  const res = await fetch(`${API_BASE}/api/sessions/${sessionId}/translate`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(payload),
  });
  return handleResponse<{ translated_text: string; used_online: boolean }>(res);
}

export async function exportReportPptx(sessionId: string): Promise<Blob> {
  const res = await fetch(`${API_BASE}/api/sessions/${sessionId}/export`, {
    method: "POST",
  });
  if (!res.ok) {
    let detail = `Export failed (${res.status})`;
    try {
      const data = (await res.json()) as { detail?: string };
      if (data?.detail) detail = data.detail;
    } catch {
      // ignore
    }
    throw new Error(detail);
  }
  return await res.blob();
}

export async function renderReportPreview(sessionId: string): Promise<StandardizedReport> {
  const res = await fetch(`${API_BASE}/api/sessions/${sessionId}/render-preview`, {
    method: "POST",
  });
  return handleResponse<StandardizedReport>(res);
}

export async function fetchRules(): Promise<import("../types/report").RuleItem[]> {
  const res = await fetch(`${API_BASE}/api/rules`);
  return handleResponse(res);
}

export async function saveRules(
  rules: import("../types/report").RuleItem[]
): Promise<import("../types/report").RuleItem[]> {
  const res = await fetch(`${API_BASE}/api/rules`, {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(rules),
  });
  return handleResponse(res);
}

export async function resetRules(): Promise<import("../types/report").RuleItem[]> {
  const res = await fetch(`${API_BASE}/api/rules/reset`, {
    method: "POST",
  });
  return handleResponse(res);
}

export async function openInPowerPoint(sessionId: string): Promise<{ status: string; path: string }> {
  const res = await fetch(`${API_BASE}/api/sessions/${sessionId}/open-in-powerpoint`, {
    method: "POST",
  });
  return handleResponse(res);
}
