# MATCHING RULES — QPN ↔ documents

Level 1 (exact filename matching) is the primary mechanism. Levels 2–4 may only add candidates, never
confirm a link by themselves. A confirmed manual link is never overwritten.

## 1. Identifier identity

`identity = numericPart + (suffix is null ? "" : "-" + suffix)`

- `261130004` and `261130004-VOC` are **different** QPNs.
- The suffix is case-insensitive and canonicalized to upper case (`VOC` = `voc`).
- Numbers are never truncated and never compared modulo length.
- Unicode is normalized to NFC, full-width digits are mapped to ASCII, soft hyphen and control characters are removed.

### 1.1 Master Plan research regex and current implementation

Master Plan section 6 gives a regex to verify with real files:

```
(?<![A-Za-z0-9])\d{9}(?:-[A-Za-z][A-Za-z0-9]*)*(?![A-Za-z0-9])
```

The implementation adopts its **boundary semantics** (no substring match, no identifier glued to letters) but
keeps a configurable 6–14 digit range and a suffix vocabulary instead of hard-coding 9 digits and arbitrary
`-Letter…` groups. Rationale and consequences: D-015. Verified example from the Master Plan:
`261130004-VOC_对策书_V2.pptx` → identifier `261130004-VOC` (Exact for the suffixed code, candidate for the plain code).

## 2. Extracting identifiers from a filename

1. Take the leaf name (after the last `/` or `\`).
2. Normalize (NFC, digits, dashes).
3. Find maximal ASCII digit runs of `MinDigits`..`MaxDigits` (6..14).
4. Reject a run glued to letters on the right (`261130004A` is a different token).
5. Optional suffix: whitespace-tolerant `-` followed by letters only (≤ 12), and the letters must be in the
   configured suffix vocabulary, then not followed by a letter or digit.
6. The remaining words (`-Review`, `-Final`, `(1)`) are ignored, so a plain QPN still matches an annotated filename.

## 3. Match levels

| Level | Mechanism | Result |
|---|---|---|
| 1 exact | full identity equality | `Exact` — may auto-link (default on) |
| 1 near | same numeric part, different suffix | `NearMissSuffix` — candidate only |
| 1 near | numerically similar (containment) | `NearMissNumber` — candidate only |
| 2 metadata | explicit metadata in filename/content | candidate |
| 3 content | extracted text similarity | candidate |
| 4 AI semantic | embeddings | candidate |

## 4. Mandatory scenarios (all covered by tests)

| # | File | Code | Expected |
|---|---|---|---|
| 1 | `261130004.pptx` | `261130004` | Exact |
| 2 | `261130004-VOC.pptx` | `261130004-VOC` | Exact |
| 3 | `261130004-VOC.pptx` | `261130004` | NearMissSuffix (never Exact) |
| 4 | `2611300041.pptx` | `261130004` | NearMissNumber |
| 5 | `261130004_261121001.pptx` | `261121001` | Exact (both codes scanned) |
| 6 | `261130004-voc.pptx` | `261130004-VOC` | Exact |
| 7 | NFD `261130004-VÓC.pptx` | `261130004-VÓC` | Exact |
| 7b | `261130004-VOC_对策书_V2.pptx` (Master Plan example) | `261130004-VOC` | Exact |
| 7c | `261130004-VOC_对策书_V2.pptx` | `261130004` | NearMissSuffix |
| 8 | `261130004-Review-Final-v3.pptx` | `261130004` | Exact |
| 9 | `261130004-VOC-v2.pptx` | `261130004-VOC` | Exact |
| 10 | `261130004.pptx`, `261130004-VOC.pptx` | `261130004` | 1 exact + 1 candidate, many files per code allowed |

Safety: no substring match inside longer identifiers (`113000` never matches `261130004` exactly).

A file whose digits are glued to a word (`261130004対策書.pptx`) is currently **not** matched, because the scanner
rejects a digit run that is immediately followed by a letter. The corpus review counts and lists these files so the
rule is relaxed only if the real names require it (see §5.1).

## 5. Open questions and how they are settled

Three conventions are provisional because no real corpus existed when the matcher was written
(D-004 digit length, D-005 suffix vocabulary, D-007 spacing around `-`). They are now settled from evidence,
not assumption:

1. Put 20–50 **real file names** into `samples_real/` at the repository root — documents with and without a
   suffix, countermeasure documents, Japanese names. That folder is git-ignored; files are never committed or
   uploaded, and the tool reads directory entries only (no document is opened, copied, renamed or moved).
2. Run the review:

   ```bash
   export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"
   dotnet run --project src/QpnManager.Cli -c Release -- corpus samples_real
   ```

3. The report gives, for that corpus: digit-length histogram, accepted suffixes, annotation labels that follow
   the code, the exact suffix separators (with/without spaces), identifiers glued to letters, files carrying
   several codes, numbers shared by several files, and files without any identifier.
4. Record the outcome in `docs/DECISIONS.md` (D-004/D-005/D-007), update this document and extend the test
   corpus. The only code to change is `QpnIdentifier.MinDigits/MaxDigits` and `QpnCodeConventions`.

The analyzer reports; it never changes a rule by itself.

### 5.1 What the numbers decide

| Observation | Decision it settles |
|---|---|
| Digit-length histogram, runs outside the range | D-004: exact `MinDigits`/`MaxDigits`, or confirm 6–14 |
| Suffixes accepted today vs labels rejected | D-005: which tokens are identity suffixes (`VOC`) and which are annotations (`対策書`, `Review`, `Final`) |
| Separator styles, spaced vs unspaced count | D-007: keep whitespace-tolerant `-` or require it tight |
| Identifiers glued to letters (`261130004A`, `261130004対策書`) | Whether the right-hand letter boundary must be relaxed — **not changed without corpus evidence** |
| Numbers shared by several files, several codes per file | Confirms FR-605/FR-604 assumptions against reality |

A label is an annotation, not identity: `261130004-Review.pptx` still matches `261130004`. Only tokens added to
`QpnCodeConventions` become part of identity, and a suffixed file never auto-links to the plain code.
