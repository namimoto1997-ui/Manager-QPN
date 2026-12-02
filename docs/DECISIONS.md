# DECISIONS (ADR log)

Format: ID — decision — status — rationale — consequences.

## D-001 Architecture style
Modular monolith + isolated workers. **Accepted.** A desktop app for one user does not justify microservices;
workers give isolation where Office/AI can crash.

## D-002 Stack
C#/.NET 10 LTS, WPF, MVVM, SQLite, OpenXML, ExcelDataReader, ClosedXML, COM interop for legacy rendering.
**Accepted (core verified; Windows parts pending).** Portable self-contained deployment fits the requirement.

## D-003 Verification host
The build host is Linux; WPF cannot compile there and Office COM cannot run. **Accepted with limitation.**
Consequence: `QpnDesk.Core.slnx` is the verified gate; `QpnDesk.slnx` is the Windows gate. Never report the
Windows-only projects as verified from Linux.

## D-004 QPN digit length
Observed samples have 9 digits; the parser accepts 6–14 digits. **Provisional.** Needs confirmation from real files.
Consequence: an over-short number is rejected as invalid; a longer number is kept whole (never truncated).

## D-005 Suffix vocabulary
`VOC` is the only known suffix; the matcher treats trailing words as suffixes only when in the configuration
vocabulary (so `-Review` does not break a plain code match). **Provisional.** Must be confirmed with real filenames.

## D-006 Suffix is part of identity
`261130004-VOC` ≠ `261130004`. **Accepted** (explicit requirement). Consequence: suffixed file never auto-links
to the plain code; it is a candidate.

## D-007 Whitespace around `-`
`261130004 - VOC` is parsed as suffixed. **Provisional.** Filenames in practice often contain spaces.

## D-008 No auto-confirmed manual links
Manual links are stored with `is_confirmed`; no matcher or AI may overwrite them. **Accepted.**

## D-009 AI scope
Local embeddings/LLM only, RAG with citations, no remote API for document content. **Accepted.**

## D-010 Skills availability fallback
The Spec Kit skills (`speckit-constitution/specify/clarify/plan/checklist/tasks/analyze/implement/baseline`)
and the Agency Orchestrator role agents are **not installed** in this environment. **Accepted.**
Consequence: the same workflow was executed manually and the artifacts written to `.specify/` and `docs/`;
the available skills (`brainstorming`, `writing-plans`, `context-handoff`, `agency-mobile-app-builder`) were
inspected and only `writing-plans`/`context-handoff` are applicable (planning and handoff), reflected in
`docs/SESSION_0X.md` and `HANDOFF.md`. No dependency was installed from an untrusted source.

## D-011 Six parallel sessions without agent spawning
This environment cannot start six Codex/Antigravity agent sessions. **Accepted.** Consequence: six independent
session prompts with file ownership, branch and handoff are provided instead, and the work that is safely doable
in this environment was executed directly.

## D-012 Matching heuristics for "similar number"
Substring containment produces only `NearMissNumber` candidates, never exact matches. **Accepted.**

## D-013 Excel reader must leave the stream open
`ExcelDataReader` closes the supplied stream by default. **Accepted:** configured `LeaveOpen = true` because the
caller owns the stream (test caught this).
