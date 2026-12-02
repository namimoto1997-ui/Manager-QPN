# RISK REGISTER

| ID | Risk | Impact | Likelihood | Mitigation | Status |
|---|---|---|---|---|---|
| R-01 | QPN filename conventions differ from samples (prefix, suffixes, separators) | wrong matching | high | clarify with real files (D-004/D-005); configurable conventions; near-miss candidates | open |
| R-02 | Office COM unavailable/blocked on user machine | no preview | medium | OpenXML fallback + "open original"; Phase 0 PoC | open |
| R-03 | Office COM accidentally closes the user's Office session | data loss | low | private instance only; close only created objects | mitigated in design, unverified |
| R-04 | WPF cannot be verified on Linux host | unverified UI | certain | separate `QpnManager.slnx` Windows gate; documented | accepted |
| R-05 | Large folders (100k files) slow startup | poor UX | medium | incremental scan, fingerprint, index in SQLite | open |
| R-06 | Real documents accidentally committed | confidentiality breach | medium | `.gitignore` Office files, `samples_real/` excluded | mitigated |
| R-07 | Import overwrites existing QPN notes | data loss | low | append-only + re-check; tests | mitigated |
| R-08 | Corrupted database | data loss | low | WAL, transactions, backup/restore | partially |
| R-09 | AI hallucinations in quality analysis | wrong conclusions | high | RAG citations, never auto-confirm, human review | open |
| R-10 | Scope creep beyond 6 parallel sessions | inconsistency | medium | ownership per session, contracts first | mitigated |
| R-11 | No OCR/AI language packs on user machine | feature gap | medium | optional extension packs | open |
| R-12 | Performance targets not measured | false expectations | medium | benchmark before claiming | open |
