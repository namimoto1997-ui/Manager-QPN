namespace QpnManager.Application.Import;

/// <summary>
/// Cuts a batch into statement-sized chunks. One INSERT must stay below SQLite's bound-parameter limit,
/// so the chunk size — not the row count — is what the parameter truncates.
/// </summary>
public static class BatchChunker
{
    public static IEnumerable<IReadOnlyList<T>> Split<T>(IReadOnlyCollection<T> items, int size)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);

        var source = items as IList<T> ?? items.ToList();
        for (var start = 0; start < source.Count; start += size)
        {
            var count = Math.Min(size, source.Count - start);
            var chunk = new T[count];
            for (var i = 0; i < count; i++)
            {
                chunk[i] = source[start + i];
            }

            yield return chunk;
        }
    }
}
