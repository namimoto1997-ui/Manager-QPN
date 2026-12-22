using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using QpnManager.Infrastructure.Search;
using QpnManager.Infrastructure.Sqlite;

namespace QpnManager.Infrastructure.Workspace;

public sealed record FinalSource(long Id, string Code, long FileId, string Path, string? Cause,
    string? Improvement, bool Shared, bool Available);

public sealed record FinalResult(FinalSource Source, FinalReportText? Text, string? Digest, string? Error)
{
    public string FileName => Path.GetFileName(Source.Path);
    public string? Cause(bool replace) => Merge(Source.Cause, Text?.Cause, replace);
    public string? Improvement(bool replace) => Merge(Source.Improvement, Text?.Improvement, replace);
    public bool Changed(bool replace) => Error == null &&
        (Cause(replace) != Source.Cause || Improvement(replace) != Source.Improvement);

    private static string? Merge(string? old, string? value, bool replace) =>
        !string.IsNullOrWhiteSpace(value) && (replace || string.IsNullOrWhiteSpace(old)) ? value : old;
}

public sealed class FinalBatch(SqliteConnectionFactory factory)
{
    private static List<IGrouping<long, FinalSource>> Sources(SqliteConnection db, SqliteTransaction? tx, CancellationToken token)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT DISTINCT q.id, q.code, f.id, f.path, q.cause, q.improvement,
                EXISTS(SELECT 1 FROM qpn_file_links other WHERE other.file_index_id=f.id AND other.qpn_id<>q.id),
                f.is_available, f.file_name, COALESCE(v.version_label,'')
            FROM qpn_records q JOIN qpn_file_links l ON l.qpn_id=q.id JOIN file_index f ON f.id=l.file_index_id
            LEFT JOIN document_versions v ON v.file_index_id=f.id AND v.sha256=f.sha256
            WHERE q.is_archived=0 AND lower(f.extension)='.pptx' ORDER BY q.code, f.id
            """;
        using var reader = cmd.ExecuteReader();
        var sources = new List<FinalSource>();
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            if (!FinalReportExtractor.IsFinal(reader.GetString(8)) && !FinalReportExtractor.IsFinal(reader.GetString(9))) continue;
            sources.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2), reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.GetBoolean(6), reader.GetBoolean(7)));
        }
        return sources.GroupBy(x => x.Id).ToList();
    }

    public async Task<List<FinalResult>> PreviewAsync(IProgress<(int Done, int Total, string Code)>? progress = null,
        CancellationToken token = default)
    {
        using var db = await factory.OpenAsync(token);
        var groups = Sources(db, null, token);
        var results = new List<FinalResult>();
        foreach (var group in groups)
        {
            token.ThrowIfCancellationRequested();
            var source = group.First();
            progress?.Report((results.Count, groups.Count, source.Code));
            try
            {
                if (group.Count() > 1) throw new InvalidDataException($"Có {group.Count()} bản Final · chọn thủ công");
                if (source.Shared) throw new InvalidDataException("Tệp liên kết nhiều hồ sơ");
                if (!source.Available || !File.Exists(source.Path)) throw new InvalidDataException("Không tìm thấy tệp");
                using var stream = File.OpenRead(source.Path);
                var digest = Convert.ToHexString(SHA256.HashData(stream));
                var text = FinalReportExtractor.Read(source.Path, token);
                results.Add(new(source, text, digest, text.Cause.Length + text.Improvement.Length == 0
                    ? text.OcrError ?? "Không tìm thấy nội dung" : null));
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                results.Add(new(source, null, null, ex.Message));
            }
        }
        token.ThrowIfCancellationRequested();
        return results;
    }

    public async Task<int> SaveAsync(IEnumerable<FinalResult> rows, bool replace)
    {
        var pending = rows.Where(r => r.Changed(replace)).DistinctBy(r => r.Source.Id).ToList();
        using var db = await factory.OpenAsync();
        using var tx = db.BeginTransaction();
        var current = Sources(db, tx, default).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single());
        int count = 0;
        foreach (var row in pending)
        {
            var source = row.Source;
            if (!current.TryGetValue(source.Id, out var now) || now != source || source.Shared || !source.Available) continue;
            try
            {
                using var file = File.OpenRead(source.Path);
                if (Convert.ToHexString(SHA256.HashData(file)) != row.Digest) continue;
                using var cmd = db.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE qpn_records SET cause=$c, improvement=$i, updated_at=$t WHERE id=$id AND code=$code";
                cmd.Parameters.AddWithValue("$id", source.Id);
                cmd.Parameters.AddWithValue("$code", source.Code);
                cmd.Parameters.AddWithValue("$c", (object?)row.Cause(replace) ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$i", (object?)row.Improvement(replace) ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$t", DateTimeOffset.UtcNow.ToString("O"));
                count += cmd.ExecuteNonQuery();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* unavailable since preview */ }
        }
        tx.Commit();
        return count;
    }
}
