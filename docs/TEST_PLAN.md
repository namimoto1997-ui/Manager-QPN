# TEST PLAN

## 1. Layers

| Category | Project | Status |
|---|---|---|
| Unit — domain | `QpnDesk.Tests/Domain` | 27 tests PASS |
| Unit — application | `QpnDesk.Tests/Application` | 6 tests PASS |
| Integration — SQLite | `QpnDesk.Tests/Infrastructure` | 9 tests PASS |
| Integration — Excel | `QpnDesk.Tests/Infrastructure` | 2 tests PASS |
| Smoke harness | `QpnDesk.Cli` | PASS |
| UI automation (FlaUI) | planned | NOT_STARTED |
| Office compatibility | requires Windows + Office | NOT_VERIFIED |
| Performance benchmark | planned | NOT_STARTED |

Total verified: **62 tests, 0 failed**.

## 2. Mandatory matching cases

Covered in `ExactFilenameMatcherTests` (10 cases) and the CLI harness. See [MATCHING_RULES.md](MATCHING_RULES.md).

## 3. Mandatory safety cases

| Case | Test | Status |
|---|---|---|
| Source content unchanged by read-only operation | `FileSafetyTests` | PASS |
| Fingerprint stable across reads | `FileSafetyTests` | PASS |
| No unintended deletion/rename | contract, not tested (no destructive code path) | — |
| No macro execution | code inspection; requires Windows test | NOT_VERIFIED |
| No accidental Office shutdown | requires Windows test | NOT_VERIFIED |
| Import never overwrites existing records | `QpnImportServiceTests` + `SqliteRepositoryTests` | PASS |
| Database backup/restore | Phase 8 | NOT_STARTED |

## 4. Edge cases

| Case | Coverage |
|---|---|
| Duplicate documents per code | scanner/matcher return all; indexer pending |
| File rename | pending (Phase 2) |
| File modification | fingerprint detects |
| File deletion | pending (Phase 2) |
| Temporary Office file | PASS |
| Locked file | probe implemented, POSIX test limited |
| Partially copied file | filtered by suffix, no stability check yet |
| Unavailable source folder | pending |

## 5. Fixtures

Synthetic only. Real documents must stay outside the repository in `samples_real/` (ignored).
