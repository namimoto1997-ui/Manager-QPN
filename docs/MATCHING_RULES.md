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

## 5. Open questions (see DECISIONS D-004…D-007)

- Confirm digit length range against 50 real filenames.
- Confirm suffix vocabulary (only `VOC` known).
- Confirm whether `261130004 - VOC` (with spaces) should be suffixed.
