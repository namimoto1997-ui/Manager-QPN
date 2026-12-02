# SECURITY & DATA SAFETY

## 1. Data handling

1. QPN and countermeasure documents are the user's property. The app opens them **read-only**.
2. Never write to, rename, move or delete a source document.
3. Never modify file timestamps deliberately; reads use `FileShare.ReadWrite | Delete` so Office is not blocked.
4. Never execute macros and never refresh external links during preview.
5. Never close the user's Office applications; only a private instance created by the worker is closed.

## 2. Confidentiality

- No document content leaves the machine. AI must run locally.
- No telemetry carrying document content, filenames or QPN codes.
- Repositories must never contain real `.pptx/.xlsx/.xls`; `.gitignore` enforces this and `samples_real/` is excluded.
- Backups stay in local folders chosen by the user; backup files are not uploaded anywhere.

## 3. Integrity

- Every import is a transaction; a failing import leaves the database unchanged.
- Existing QPN records are never overwritten by import (append-only + re-check at commit).
- SQLite WAL mode; `PRAGMA integrity_check` before and after backup/restore.
- SHA-256 fingerprints documented in the index let the user prove a file was not modified.

## 4. Office COM hardening

- Dedicated STA thread, invisible instance, `DisplayAlerts` off, read-only open, `WithWindow=0`.
- Timeouts and cancellation; on failure return `PreviewResult.Unavailable` and offer "open in Office".
- `FinalReleaseComObject` in `finally`; no global COM cleanup.
- External links and macros are explicitly not loaded/executed (documented in code).

## 5. Threats and mitigations

| Threat | Mitigation |
|---|---|
| Accidental overwrite of a source document | read-only contracts + fingerprint tests |
| Path traversal through crafted filenames | leaf-name-only scanning, no path execution |
| SQL injection | parameterized commands only |
| Malicious Office macro | macros never executed |
| Data exfiltration | offline-first, no remote AI |
| Corrupted database | migrations in transactions, WAL, backup/restore tests |
