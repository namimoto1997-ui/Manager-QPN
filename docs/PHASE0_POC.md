# PHASE 0 — Research & Proof of Concept

## 1. Environment verification (executed)

| Check | Result |
|---|---|
| .NET SDK | 10.0.404 installed via `scripts/setup-dev.sh` |
| Runtime | 10.0.15 |
| OS of build host | Ubuntu 24.04 x86_64 (not the target OS) |
| Core build | PASS, 0 warnings, 0 errors |
| Tests | PASS, 62/62 |

## 2. Office Proof of Concept (BLOCKED on this host — must run on Windows)

Run on the target Windows machine and record results here.

### PoC-1 — PowerPoint COM export to PDF
1. Create `C:\qpn-poc`, copy one `.pptx` there.
2. Run the provider on a dedicated STA thread (`PowerPointComPreviewProvider`).
3. Expect a PDF path returned; open it.
4. Confirm: the source file's SHA-256 is unchanged before/after; no PowerPoint window stole focus; the
   user's own PowerPoint session stayed open.

### PoC-2 — Excel COM / OpenXML read
Read `A1:B20` from one `.xlsx` and one `.xls` (password-free). Then test a password-protected file:
the app must show a clear error and offer "open original", never crash.

### PoC-3 — ExcelDataReader vs COM coverage
Confirm `.xlsx`/`.xls` reading without Office, and decide whether COM is needed for `.xls` fidelity.

### PoC-4 — WebView2 runtime
Check `OfficeEnvironmentProbe` reports WebView2 available; render the PDF produced by PoC-1.

### PoC-5 — Locked and temp files
Open a file in Office and confirm `FileAvailabilityProbe` reports `Locked` (or `Available` with read share);
confirm `~$file.pptx` is excluded.

### PoC-6 — File share and long paths
Long path (> 260 chars) with `longPathAware` manifest; UNC/network folder behaviour.

## 3. Matching research (executed on synthetic corpus)

Implemented and verified:
- exact match, suffixed match, suffix mismatch → candidate, similar number → candidate, multiple identifiers,
  case-insensitive suffix, Unicode NFD, semantic annotations (`-Review`, `-Final`, `(1)`), version tokens,
  nested paths.

Not yet verified against **real** files: prefix words, other suffixes, digit separators, Arabic/Chinese filenames.

## 4. AI feasibility (not started)

Requirement: local embeddings + local LLM must run offline within the memory target; OCR language packs must be
packed as an optional extension. No model was benchmarked yet.
