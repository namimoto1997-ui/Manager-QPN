# QPN Manager — Constitution

Version 1.0.0. Ratified 2026-12-02. Supersedes nothing (no prior constitution existed).
Amendments require an ADR in `docs/DECISIONS.md` and explicit confirmation.

## Principle I — Data Safety (NON-NEGOTIABLE)

1. No source document is deleted, renamed, moved or overwritten by the application.
2. Deleting, clearing, resetting or force-pushing is never part of a normal task.
3. A confirmed manual link is never overwritten automatically.
4. Preview and scanning are read-only by contract, not by convention.

Gate: any change to a code path that writes near a source file requires a test proving the source hash
is unchanged.

## Principle II — Offline First

1. Core features work with no network.
2. Document content is never sent to a remote AI API.
3. AI is local by default; telemetry must not carry document content, filenames or QPN codes.

Gate: a feature that requires network must be optional and must not disable Core.

## Principle III — Specification First

1. No feature without an ID in `docs/REQUIREMENTS.md`.
2. Every task references a requirement ID.
3. Architecture-significant changes require an ADR.

Gate: a task without a requirement ID is rejected in review.

## Principle IV — Modular Architecture

1. Domain and Application never reference Infrastructure, Office, WPF or CLI.
2. Office, OCR and AI are behind interfaces.
3. Replacing the storage or preview backend must not require rewriting the domain.

Gate: dependency direction is checked in review; violations are blocking.

## Principle V — Test First

1. Important logic is tested before or alongside implementation.
2. A bug fix adds a regression test where feasible.
3. A failing test is never deleted or weakened to make a build pass.

Gate: `dotnet test QpnManager.Core.slnx -c Release` must be green, and a repaired failure must be rerun.

## Principle VI — Scope Preservation

1. All 20 modules remain in scope; phases only order work.
2. A blocked module never cancels the project; independent work continues.
3. New requests extend the scope; they never shrink it.

Gate: removing or deferring a module requires explicit user confirmation.

## Principle VII — Evidence-Based Completion

1. "PASS" requires build output, test results, code, commit and acceptance notes.
2. Code that has not been compiled on a capable host is reported as unverified.
3. Performance targets are not claimed without a measurement.

Gate: an unverified claim in a report is itself a defect.
