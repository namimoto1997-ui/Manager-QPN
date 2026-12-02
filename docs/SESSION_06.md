# SESSION 06 — QA, Security & Release

Branch: `agent/06-testing-release` (base `develop`)
Ownership: `tests/QpnManager.Tests/{Ui,Security,Performance,Backup}/**`, `build/**`, `docs/{TEST_PLAN,SECURITY,RELEASE_PLAN}.md`.

## Roles
Test Automation Engineer, Security Engineer, DevOps Engineer, Technical Writer.

## Objective
Prove the release: regression, security, performance, backup/restore, packaging and documentation.

## Tasks
| ID | Task | Requirement | Depends on | Acceptance |
|---|---|---|---|---|
| T-601 | Regression suite completion | all FR | Sessions 01–05 | every requirement has a test or an explicit gap |
| T-602 | Data-safety suite (source hash unchanged, no macro, no Office shutdown) | NFR-04 | Session 03 | Windows evidence recorded |
| T-603 | Performance benchmark (20k QPN, 100k files) | NFR-01..03 | Session 02 | measured with hardware/cache notes |
| T-604 | Backup/restore + integrity check | FR-1301…FR-1308 | Session 01 | restore verified on a copy of a data folder |
| T-605 | Security review (SQL, COM, path traversal, secrets) | SECURITY.md | all | findings fixed or documented |
| T-606 | Portable packaging + upgrade test | FR-2001…FR-2010 | Session 04 | upgrade preserves `data/` |
| T-607 | Release notes + traceability matrix | all | T-601 | limitations listed, no overclaiming |

## Release gate
No open critical bug, no open critical security issue, no data-loss path, Core verified offline,
documented known limitations.
