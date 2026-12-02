# Contract — Matching

```csharp
IReadOnlyList<ScannedIdentifier> FilenameIdentifierScanner.Scan(string pathOrFileName);

FilenameMatch ExactFilenameMatcher.Match(QpnIdentifier code, string pathOrFileName);
IReadOnlyList<FilenameMatch> ExactFilenameMatcher.MatchMany(QpnIdentifier code, IEnumerable<string> paths);
```

`FilenameMatch.Kind ∈ { Exact, NearMissSuffix, NearMissNumber, None }`.

## Guarantees

1. `Exact` requires full identity equality (numeric part and suffix).
2. `NearMissSuffix` is never auto-linked; it requires manual confirmation.
3. No substring matching can produce `Exact`.
4. Path handling uses the leaf name only, on Windows and POSIX separators.
5. The scanner is deterministic and returns offsets for UI traceability.

Tests: `ExactFilenameMatcherTests` (10 scenarios), `QpnManager.Cli` smoke.
