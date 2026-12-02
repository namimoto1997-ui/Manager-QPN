# AGENTS.md — working agreement

Read this before changing anything. See also [HANDOFF.md](HANDOFF.md) and
[docs/DECISIONS.md](docs/DECISIONS.md).

## Non-negotiable rules

1. **Never modify, rename, move or delete a user's QPN or countermeasure documents.** Preview and scanning are read-only.
2. **Never commit or upload confidential material.** `.gitignore` excludes Office files and `samples_real/`; keep it that way.
3. **Offline first.** Core features must work without network. Do not send document content to remote AI APIs.
4. **Specification first.** A feature without acceptance criteria in `docs/REQUIREMENTS.md` is not implemented.
5. **Evidence-based completion.** A task is PASS only with build output, tests, diff and acceptance notes. Never claim "done" for code that was not built.
6. **Scope preservation.** All 20 modules stay in scope (see `docs/MASTER_PLAN.md`); phases only order the work.
7. **Do not force push, `git clean`, or `git reset --hard`.** Do not overwrite another agent's changes.

## Architecture rules

- Dependencies point inward: `Domain` ← `Application` ← `Infrastructure`/`Office` ← `Presentation`/`Cli`.
- No UI types in Domain or Application. No SQL outside Infrastructure.
- Matching identity is **numeric part + optional suffix**; never substring matching, never suffix-less == suffixed.
- Office COM must run on a dedicated STA thread and close only the instance it created. No macro execution, no external link refresh.

## Verification commands

```bash
export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"
dotnet build QpnManager.Core.slnx -c Release
dotnet test  QpnManager.Core.slnx -c Release
dotnet run --project src/QpnManager.Cli -c Release
```

The Windows-only projects (`QpnManager.Presentation.Wpf`, `QpnManager.Office.Interop`) are part of `QpnManager.slnx` and
must be built on Windows with the Windows Desktop SDK and Office installed.

## Session ownership

Six parallel sessions with disjoint file ownership are defined in `docs/SESSION_01.md` … `docs/SESSION_06.md`.
Do not edit files owned by another session; request a contract change through the Orchestrator instead.
