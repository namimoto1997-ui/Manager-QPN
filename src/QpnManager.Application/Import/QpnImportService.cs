using QpnManager.Application.Abstractions;
using QpnManager.Domain.Qpn;

namespace QpnManager.Application.Import;

/// <summary>
/// Daily QPN list import: preview first, then append-only commit.
/// Existing records are never modified by an import (master prompt 5.5), so duplicate codes are
/// reported and skipped rather than overwritten.
/// </summary>
public sealed class QpnImportService
{
    private readonly IQpnRepository _repository;
    private readonly IClock _clock;

    public QpnImportService(IQpnRepository repository, IClock? clock = null)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _clock = clock ?? SystemClock.Instance;
    }

    public Task<QpnImportPreview> PreviewPasteAsync(string? text, CancellationToken ct = default)
        => PreviewAsync(QpnImportNormalization.SplitPastedText(text), "paste", ct);

    public async Task<QpnImportPreview> PreviewAsync(
        IEnumerable<string> rawValues,
        string sourceLabel,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(rawValues);

        var rows = new List<QpnImportRow>();
        var firstLineByCode = new Dictionary<string, int>(StringComparer.Ordinal);
        var lineNumber = 0;

        foreach (var raw in rawValues)
        {
            lineNumber++;
            var text = TextNormalizer.Normalize(raw);
            if (text.Length == 0)
            {
                rows.Add(new QpnImportRow(lineNumber, raw ?? string.Empty, null, QpnImportRowStatus.Ignored, "Empty value"));
                continue;
            }

            if (QpnImportNormalization.IsHeader(text))
            {
                rows.Add(new QpnImportRow(lineNumber, text, null, QpnImportRowStatus.Ignored, "Header row"));
                continue;
            }

            if (!QpnIdentifier.TryParse(text, out var identifier) || identifier is null)
            {
                rows.Add(new QpnImportRow(lineNumber, text, null, QpnImportRowStatus.Invalid, "Not a valid QPN code"));
                continue;
            }

            if (firstLineByCode.TryGetValue(identifier.Code, out var firstLine))
            {
                rows.Add(new QpnImportRow(
                    lineNumber,
                    text,
                    identifier.Code,
                    QpnImportRowStatus.DuplicateInBatch,
                    $"Duplicate of line {firstLine}"));
                continue;
            }

            firstLineByCode[identifier.Code] = lineNumber;
            rows.Add(new QpnImportRow(lineNumber, text, identifier.Code, QpnImportRowStatus.New, null));
        }

        var candidates = firstLineByCode.Keys.ToList();
        var existing = candidates.Count == 0
            ? new HashSet<string>(StringComparer.Ordinal)
            : await _repository.GetExistingCodesAsync(candidates, ct);

        var finalized = rows
            .Select(row => row is { Status: QpnImportRowStatus.New, Code: not null } && existing.Contains(row.Code)
                ? row with
                {
                    Status = QpnImportRowStatus.AlreadyExists,
                    Message = "Already in the QPN list; existing record left unchanged",
                }
                : row)
            .ToList();

        return new QpnImportPreview(finalized, sourceLabel);
    }

    /// <summary>
    /// Commits only the rows still marked <see cref="QpnImportRowStatus.New"/>. A fresh existence check
    /// runs inside commit so a concurrent import cannot create a duplicate.
    /// </summary>
    public async Task<QpnImportResult> CommitAsync(
        QpnImportPreview preview,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(preview);

        var now = _clock.UtcNow;
        var newRows = preview.Rows
            .Where(r => r.Status == QpnImportRowStatus.New && r.Code is not null)
            .ToList();

        var fresh = newRows.Count == 0
            ? new HashSet<string>(StringComparer.Ordinal)
            : await _repository.GetExistingCodesAsync(newRows.Select(r => r.Code!).ToList(), ct);

        var toInsert = newRows.Where(r => !fresh.Contains(r.Code!)).ToList();
        var racedCount = newRows.Count - toInsert.Count;

        var batchId = await _repository.StartImportBatchAsync(preview.SourceLabel, now, ct);
        var insertedCodes = new List<string>(toInsert.Count);

        foreach (var row in toInsert)
        {
            var identifier = QpnIdentifier.Parse(row.Code!);
            await _repository.AddQpnAsync(identifier, batchId, now, ct);
            insertedCodes.Add(identifier.Code);
        }

        var skipped = preview.DuplicateInBatchCount + preview.ExistingCount + racedCount;
        await _repository.CompleteImportBatchAsync(batchId, insertedCodes.Count, skipped, preview.InvalidCount, now, ct);

        return new QpnImportResult(batchId, insertedCodes.Count, skipped, preview.InvalidCount, insertedCodes);
    }
}
