using System.Globalization;
using Microsoft.Data.Sqlite;
using QpnManager.Application.Workspace;
using QpnManager.Domain.Qpn;
using QpnManager.Infrastructure.Sqlite;

namespace QpnManager.Infrastructure.Workspace;

/// <summary>SQLite implementation of <see cref="IWorkspaceStore"/>. All SQL is parameterized.</summary>
public sealed class SqliteWorkspaceStore : IWorkspaceStore
{
    private readonly SqliteConnectionFactory _factory;

    public SqliteWorkspaceStore(SqliteConnectionFactory factory)
        => _factory = factory ?? throw new ArgumentNullException(nameof(factory));

    public async Task<IReadOnlyList<QpnOverviewItem>> ListOverviewAsync(
        bool includeArchived = false,
        int limit = 2000,
        CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT q.id, q.code, q.status, q.completeness, q.note, q.is_pinned, q.is_archived,
                   q.created_at, q.updated_at,
                   q.model, q.part_number, q.customer, q.process, q.occurred_on, q.defect, q.quantity, q.cause,
                   (SELECT COUNT(*) FROM qpn_file_links l WHERE l.qpn_id = q.id AND l.link_type = 'Qpn') AS qpn_docs,
                   (SELECT COUNT(*) FROM qpn_file_links l WHERE l.qpn_id = q.id AND l.link_type = 'Countermeasure') AS cm_docs,
                   (SELECT d.due_at FROM deadlines d WHERE d.qpn_id = q.id AND d.state != 'Closed' ORDER BY d.due_at ASC LIMIT 1) AS next_due,
                   (SELECT d.state FROM deadlines d WHERE d.qpn_id = q.id AND d.state != 'Closed' ORDER BY d.due_at ASC LIMIT 1) AS next_stage,
                   q.improvement
              FROM qpn_records q
             WHERE ($includeArchived = 1 OR q.is_archived = 0)
             ORDER BY q.is_pinned DESC, q.created_at DESC, q.id DESC
             LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$includeArchived", includeArchived ? 1 : 0);
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 10_000));

        var items = new List<QpnOverviewItem>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var status = Enum.TryParse<QpnWorkflowStatus>(reader.GetString(2), true, out var s) ? s : QpnWorkflowStatus.New;
            var qpnDocs = reader.GetInt32(17);
            var cmDocs = reader.GetInt32(18);
            var completeness = qpnDocs > 0 || cmDocs > 0
                ? DocumentCompletenessRules.Evaluate(qpnDocs > 0, cmDocs > 0)
                : Enum.TryParse<DocumentCompleteness>(reader.GetString(3), true, out var c)
                    ? c
                    : DocumentCompleteness.MissingAll;

            DateOnly? occurredOn = null;
            if (!reader.IsDBNull(13) && DateOnly.TryParse(reader.GetString(13), CultureInfo.InvariantCulture, out var parsedDate))
            {
                occurredOn = parsedDate;
            }

            DateTimeOffset? nextDue = null;
            if (!reader.IsDBNull(19) && DateTimeOffset.TryParse(reader.GetString(19), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedDue))
            {
                nextDue = parsedDue;
            }

            DeadlineStage? nextStage = null;
            if (!reader.IsDBNull(20))
            {
                nextStage = ParseStage(reader.GetString(20));
            }

            items.Add(new QpnOverviewItem(
                reader.GetInt64(0),
                reader.GetString(1),
                status,
                completeness,
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.GetInt64(5) != 0,
                reader.GetInt64(6) != 0,
                ParseTimestamp(reader.GetString(7)),
                ParseTimestamp(reader.GetString(8)),
                reader.IsDBNull(9) ? null : reader.GetString(9),
                reader.IsDBNull(10) ? null : reader.GetString(10),
                reader.IsDBNull(11) ? null : reader.GetString(11),
                reader.IsDBNull(12) ? null : reader.GetString(12),
                occurredOn,
                reader.IsDBNull(14) ? null : reader.GetString(14),
                reader.IsDBNull(15) ? null : reader.GetInt32(15),
                reader.IsDBNull(16) ? null : reader.GetString(16),
                qpnDocs,
                cmDocs,
                nextDue,
                nextStage,
                reader.IsDBNull(21) ? null : reader.GetString(21)));
        }

        return items;
    }

    public async Task UpdateQpnWorkflowAsync(
        long qpnId,
        QpnWorkflowStatus newStatus,
        string? note,
        bool isPinned,
        bool isArchived,
        DateTimeOffset at,
        CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(ct);
        var stamp = at.ToString("O");

        string? oldStatus = null;
        string? code = null;
        await using (var read = connection.CreateCommand())
        {
            read.Transaction = tx;
            read.CommandText = "SELECT code, status FROM qpn_records WHERE id = $id;";
            read.Parameters.AddWithValue("$id", qpnId);
            await using var reader = await read.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
            {
                return;
            }

            code = reader.GetString(0);
            oldStatus = reader.GetString(1);
        }

        await using (var update = connection.CreateCommand())
        {
            update.Transaction = tx;
            update.CommandText = """
                UPDATE qpn_records
                   SET status = $status, note = $note, is_pinned = $pinned, is_archived = $archived, updated_at = $at
                 WHERE id = $id;
                """;
            update.Parameters.AddWithValue("$id", qpnId);
            update.Parameters.AddWithValue("$status", newStatus.ToString());
            update.Parameters.AddWithValue("$note", string.IsNullOrWhiteSpace(note) ? DBNull.Value : note.Trim());
            update.Parameters.AddWithValue("$pinned", isPinned ? 1 : 0);
            update.Parameters.AddWithValue("$archived", isArchived ? 1 : 0);
            update.Parameters.AddWithValue("$at", stamp);
            await update.ExecuteNonQueryAsync(ct);
        }

        if (!string.Equals(oldStatus, newStatus.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            await using var hist = connection.CreateCommand();
            hist.Transaction = tx;
            hist.CommandText = """
                INSERT INTO workflow_history(qpn_id, from_status, to_status, note, created_at)
                VALUES ($id, $from, $to, $note, $at);
                """;
            hist.Parameters.AddWithValue("$id", qpnId);
            hist.Parameters.AddWithValue("$from", (object?)oldStatus ?? DBNull.Value);
            hist.Parameters.AddWithValue("$to", newStatus.ToString());
            hist.Parameters.AddWithValue("$note", string.IsNullOrWhiteSpace(note) ? DBNull.Value : note.Trim());
            hist.Parameters.AddWithValue("$at", stamp);
            await hist.ExecuteNonQueryAsync(ct);
        }

        await InsertActivityAsync(connection, tx, "Workflow", $"Cập nhật QPN {code}: {oldStatus} → {newStatus}", note, stamp, ct);
        await tx.CommitAsync(ct);
    }

    public async Task RecalculateAllCompletenessAsync(DateTimeOffset at, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE qpn_records
               SET completeness = CASE
                   WHEN EXISTS (SELECT 1 FROM qpn_file_links l WHERE l.qpn_id = qpn_records.id AND l.link_type = 'Qpn')
                    AND EXISTS (SELECT 1 FROM qpn_file_links l WHERE l.qpn_id = qpn_records.id AND l.link_type = 'Countermeasure')
                       THEN 'Complete'
                   WHEN EXISTS (SELECT 1 FROM qpn_file_links l WHERE l.qpn_id = qpn_records.id AND l.link_type = 'Qpn')
                       THEN 'MissingCountermeasure'
                   WHEN EXISTS (SELECT 1 FROM qpn_file_links l WHERE l.qpn_id = qpn_records.id AND l.link_type = 'Countermeasure')
                       THEN 'MissingQpnDocument'
                   ELSE 'MissingAll'
               END,
               updated_at = $at;
            """;
        cmd.Parameters.AddWithValue("$at", at.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<LinkedDocumentItem>> ListLinksForQpnAsync(long qpnId, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT l.id, l.qpn_id, q.code, l.file_index_id, f.file_name, f.path, f.extension,
                   f.size_bytes, f.is_available, l.link_type, l.is_confirmed, l.created_at
              FROM qpn_file_links l
              JOIN qpn_records q ON q.id = l.qpn_id
              JOIN file_index f ON f.id = l.file_index_id
             WHERE l.qpn_id = $qpnId
             ORDER BY l.link_type, f.file_name;
            """;
        cmd.Parameters.AddWithValue("$qpnId", qpnId);
        return await ReadLinksAsync(cmd, ct);
    }

    public async Task<IReadOnlyList<LinkedDocumentItem>> ListAllLinksAsync(string? linkType = null, int limit = 2000, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT l.id, l.qpn_id, q.code, l.file_index_id, f.file_name, f.path, f.extension,
                   f.size_bytes, f.is_available, l.link_type, l.is_confirmed, l.created_at
              FROM qpn_file_links l
              JOIN qpn_records q ON q.id = l.qpn_id
              JOIN file_index f ON f.id = l.file_index_id
             WHERE ($type IS NULL OR l.link_type = $type)
             ORDER BY l.created_at DESC, l.id DESC
             LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$type", string.IsNullOrWhiteSpace(linkType) ? DBNull.Value : linkType);
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 10_000));
        return await ReadLinksAsync(cmd, ct);
    }

    public async Task AddOrConfirmLinkAsync(
        long qpnId,
        long fileIndexId,
        string linkType,
        string actor,
        string? reason,
        DateTimeOffset at,
        CancellationToken ct = default)
    {
        var normalizedType = string.Equals(linkType, "Countermeasure", StringComparison.OrdinalIgnoreCase)
            ? "Countermeasure"
            : "Qpn";

        await using var connection = await _factory.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(ct);
        var stamp = at.ToString("O");

        await using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO qpn_file_links(qpn_id, file_index_id, link_type, is_confirmed, created_at, confirmed_at)
                VALUES ($qpn, $file, $type, 1, $at, $at)
                ON CONFLICT(qpn_id, file_index_id, link_type) DO UPDATE SET
                    is_confirmed = 1,
                    confirmed_at = excluded.confirmed_at;
                """;
            cmd.Parameters.AddWithValue("$qpn", qpnId);
            cmd.Parameters.AddWithValue("$file", fileIndexId);
            cmd.Parameters.AddWithValue("$type", normalizedType);
            cmd.Parameters.AddWithValue("$at", stamp);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await using (var clear = connection.CreateCommand())
        {
            clear.Transaction = tx;
            clear.CommandText = "DELETE FROM matching_candidates WHERE qpn_id = $qpn AND file_index_id = $file;";
            clear.Parameters.AddWithValue("$qpn", qpnId);
            clear.Parameters.AddWithValue("$file", fileIndexId);
            await clear.ExecuteNonQueryAsync(ct);
        }

        await using (var history = connection.CreateCommand())
        {
            history.Transaction = tx;
            history.CommandText = """
                INSERT INTO matching_history(qpn_id, file_index_id, action, actor, reason, created_at)
                VALUES ($qpn, $file, $action, $actor, $reason, $at);
                """;
            history.Parameters.AddWithValue("$qpn", qpnId);
            history.Parameters.AddWithValue("$file", fileIndexId);
            history.Parameters.AddWithValue("$action", $"Linked:{normalizedType}");
            history.Parameters.AddWithValue("$actor", string.IsNullOrWhiteSpace(actor) ? "user" : actor);
            history.Parameters.AddWithValue("$reason", (object?)reason ?? DBNull.Value);
            history.Parameters.AddWithValue("$at", stamp);
            await history.ExecuteNonQueryAsync(ct);
        }

        await RecalculateSingleCompletenessAsync(connection, tx, qpnId, stamp, ct);
        await InsertActivityAsync(connection, tx, "Link", $"Gắn tài liệu ({normalizedType}) cho QPN #{qpnId} ↔ File #{fileIndexId}", reason, stamp, ct);
        await tx.CommitAsync(ct);
    }

    public async Task<string> SaveEditedPresentationAsync(LinkedDocumentItem source, byte[] bytes)
    {
        using (var zip = new System.IO.Compression.ZipArchive(new MemoryStream(bytes)))
        {
            if (zip.GetEntry("ppt/presentation.xml") is null)
                throw new InvalidDataException("Bản xuất không phải PowerPoint.");
        }
        var now = DateTimeOffset.UtcNow;
        var stamp = now.ToString("O");
        var folder = Path.Combine(Path.GetDirectoryName(_factory.DatabasePath)!, "edits", source.QpnId.ToString());
        var name = $"{source.QpnCode}_BanSua_{now:yyyyMMdd_HHmmssfff}_{Guid.NewGuid():N}.pptx";
        var path = Path.Combine(folder, name);
        await using var db = await _factory.OpenAsync();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT 1 FROM qpn_file_links l JOIN qpn_records q ON q.id=l.qpn_id
            JOIN file_index f ON f.id=l.file_index_id
            WHERE l.id=$link AND q.id=$id AND q.code=$code AND l.file_index_id=$source
              AND l.link_type=$type AND f.path=$original;
            """;
        cmd.Parameters.AddWithValue("$link", source.LinkId);
        cmd.Parameters.AddWithValue("$id", source.QpnId);
        cmd.Parameters.AddWithValue("$code", source.QpnCode);
        cmd.Parameters.AddWithValue("$source", source.FileIndexId);
        cmd.Parameters.AddWithValue("$original", source.FilePath);
        cmd.Parameters.AddWithValue("$type", source.LinkType);
        if (await cmd.ExecuteScalarAsync() is null)
            throw new InvalidOperationException("Liên kết gốc đã thay đổi. Vui lòng mở lại hồ sơ.");

        Directory.CreateDirectory(folder);
        var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            await using (output) { await output.WriteAsync(bytes); }
            cmd.CommandText = """
                INSERT INTO file_index(path,file_name,extension,size_bytes,modified_at,sha256,last_seen_at)
                VALUES($path,$name,'.pptx',$size,$at,$hash,$at) RETURNING id;
                """;
            cmd.Parameters.AddWithValue("$path", path);
            cmd.Parameters.AddWithValue("$name", name);
            cmd.Parameters.AddWithValue("$size", bytes.Length);
            cmd.Parameters.AddWithValue("$at", stamp);
            cmd.Parameters.AddWithValue("$hash", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
            cmd.Parameters.AddWithValue("$file", (long)(await cmd.ExecuteScalarAsync())!);
            cmd.CommandText = """
                INSERT INTO qpn_file_links(qpn_id,file_index_id,link_type,is_confirmed,created_at,confirmed_at)
                VALUES($id,$file,$type,1,$at,$at);
                INSERT INTO document_versions(file_index_id,version_label,sha256,created_at)
                VALUES($file,'Bản sửa từ #' || $source,$hash,$at);
                """;
            await cmd.ExecuteNonQueryAsync();
            await RecalculateSingleCompletenessAsync(db, tx, source.QpnId, stamp, default);
            await InsertActivityAsync(db, tx, "Edit", $"Đã lưu {name}", source.FileName, stamp, default);
            tx.Commit();
            return name;
        }
        catch
        {
            File.Delete(path);
            throw;
        }
    }

    public async Task RemoveLinkAsync(
        long qpnId,
        long fileIndexId,
        string linkType,
        string actor,
        string? reason,
        DateTimeOffset at,
        CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(ct);
        var stamp = at.ToString("O");

        await using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "DELETE FROM qpn_file_links WHERE qpn_id = $qpn AND file_index_id = $file AND ($type IS NULL OR link_type = $type);";
            cmd.Parameters.AddWithValue("$qpn", qpnId);
            cmd.Parameters.AddWithValue("$file", fileIndexId);
            cmd.Parameters.AddWithValue("$type", string.IsNullOrWhiteSpace(linkType) ? DBNull.Value : linkType);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await using (var history = connection.CreateCommand())
        {
            history.Transaction = tx;
            history.CommandText = """
                INSERT INTO matching_history(qpn_id, file_index_id, action, actor, reason, created_at)
                VALUES ($qpn, $file, 'Unlinked', $actor, $reason, $at);
                """;
            history.Parameters.AddWithValue("$qpn", qpnId);
            history.Parameters.AddWithValue("$file", fileIndexId);
            history.Parameters.AddWithValue("$actor", string.IsNullOrWhiteSpace(actor) ? "user" : actor);
            history.Parameters.AddWithValue("$reason", (object?)reason ?? DBNull.Value);
            history.Parameters.AddWithValue("$at", stamp);
            await history.ExecuteNonQueryAsync(ct);
        }

        await RecalculateSingleCompletenessAsync(connection, tx, qpnId, stamp, ct);
        await InsertActivityAsync(connection, tx, "Unlink", $"Gỡ liên kết QPN #{qpnId} ↔ File #{fileIndexId}", reason, stamp, ct);
        await tx.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<ImportBatchRecord>> ListImportBatchesAsync(int limit = 100, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT id, source_label, started_at, completed_at, added, skipped, invalid, status
              FROM import_batches
             ORDER BY id DESC
             LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 1000));

        var list = new List<ImportBatchRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new ImportBatchRecord(
                reader.GetInt64(0),
                reader.GetString(1),
                ParseTimestamp(reader.GetString(2)),
                reader.IsDBNull(3) ? null : ParseTimestamp(reader.GetString(3)),
                reader.GetInt32(4),
                reader.GetInt32(5),
                reader.GetInt32(6),
                reader.GetString(7)));
        }

        return list;
    }

    public async Task<IReadOnlyList<DeadlineItem>> ListDeadlinesAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT d.id, d.qpn_id, q.code, d.kind, d.due_at, d.state, d.created_at, d.updated_at
              FROM deadlines d
              JOIN qpn_records q ON q.id = d.qpn_id
             ORDER BY CASE WHEN d.state = 'Closed' THEN 1 ELSE 0 END, d.due_at ASC;
            """;

        var items = new List<DeadlineItem>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var dueAt = ParseTimestamp(reader.GetString(4));
            var stage = ParseStage(reader.GetString(5));
            var state = DeadlineRules.Evaluate(dueAt, now, stage);
            items.Add(new DeadlineItem(
                reader.GetInt64(0),
                reader.GetInt64(1),
                reader.GetString(2),
                reader.GetString(3),
                dueAt,
                stage,
                state,
                ParseTimestamp(reader.GetString(6)),
                ParseTimestamp(reader.GetString(7))));
        }

        return items;
    }

    public async Task<long> AddDeadlineAsync(long qpnId, string kind, DateTimeOffset dueAt, DeadlineStage stage, DateTimeOffset now, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(ct);
        var stamp = now.ToString("O");

        long id;
        await using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO deadlines(qpn_id, kind, due_at, state, created_at, updated_at)
                VALUES ($qpn, $kind, $due, $stage, $at, $at);
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$qpn", qpnId);
            cmd.Parameters.AddWithValue("$kind", string.IsNullOrWhiteSpace(kind) ? "Countermeasure" : kind.Trim());
            cmd.Parameters.AddWithValue("$due", dueAt.ToString("O"));
            cmd.Parameters.AddWithValue("$stage", stage.ToString());
            cmd.Parameters.AddWithValue("$at", stamp);
            id = Convert.ToInt64(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
        }

        await InsertActivityAsync(connection, tx, "Deadline", $"Tạo deadline ({kind}) hạn {dueAt:yyyy-MM-dd} cho QPN #{qpnId}", stage.ToString(), stamp, ct);
        await tx.CommitAsync(ct);
        return id;
    }

    public async Task UpdateDeadlineStageAsync(long deadlineId, DeadlineStage stage, DateTimeOffset? dueAt, DateTimeOffset now, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(ct);
        var stamp = now.ToString("O");

        await using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE deadlines
                   SET state = $stage,
                       due_at = COALESCE($due, due_at),
                       updated_at = $at
                 WHERE id = $id;
                """;
            cmd.Parameters.AddWithValue("$id", deadlineId);
            cmd.Parameters.AddWithValue("$stage", stage.ToString());
            cmd.Parameters.AddWithValue("$due", dueAt is null ? DBNull.Value : dueAt.Value.ToString("O"));
            cmd.Parameters.AddWithValue("$at", stamp);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await InsertActivityAsync(connection, tx, "Deadline", $"Cập nhật deadline #{deadlineId} → {stage}", null, stamp, ct);
        await tx.CommitAsync(ct);
    }

    public async Task DeleteDeadlineAsync(long deadlineId, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM deadlines WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", deadlineId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<int> SyncDocumentVersionsAsync(DateTimeOffset at, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO document_versions(file_index_id, version_label, sha256, created_at)
            SELECT f.id,
                   'v' || (COALESCE((SELECT COUNT(*) FROM document_versions v WHERE v.file_index_id = f.id), 0) + 1),
                   f.sha256,
                   $at
              FROM file_index f
             WHERE f.sha256 IS NOT NULL
               AND NOT EXISTS (
                   SELECT 1 FROM document_versions v
                    WHERE v.file_index_id = f.id AND v.sha256 = f.sha256
               );
            """;
        cmd.Parameters.AddWithValue("$at", at.ToString("O"));
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<DocumentVersionItem>> ListDocumentVersionsAsync(int limit = 500, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT v.id, v.file_index_id, f.file_name, f.path, v.version_label, v.sha256, v.created_at
              FROM document_versions v
              JOIN file_index f ON f.id = v.file_index_id
             ORDER BY v.created_at DESC, v.id DESC
             LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 5000));

        var items = new List<DocumentVersionItem>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(new DocumentVersionItem(
                reader.GetInt64(0),
                reader.GetInt64(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.GetString(5),
                ParseTimestamp(reader.GetString(6))));
        }

        return items;
    }

    public async Task UpdateVersionLabelAsync(long versionId, string label, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE document_versions SET version_label = $label WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", versionId);
        cmd.Parameters.AddWithValue("$label", string.IsNullOrWhiteSpace(label) ? DBNull.Value : label.Trim());
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task LogActivityAsync(string kind, string message, string? payload, DateTimeOffset at, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await InsertActivityAsync(connection, null, kind, message, payload, at.ToString("O"), ct);
    }

    public async Task<IReadOnlyList<ActivityLogItem>> ListActivityAsync(int limit = 300, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT source, kind, message, details, created_at FROM (
                SELECT 'System' AS source, kind, message, payload AS details, created_at FROM activity_logs
                UNION ALL
                SELECT 'Matching' AS source, m.action AS kind,
                       q.code || ' ↔ ' || f.file_name AS message,
                       COALESCE(m.reason, m.actor) AS details,
                       m.created_at
                  FROM matching_history m
                  JOIN qpn_records q ON q.id = m.qpn_id
                  JOIN file_index f ON f.id = m.file_index_id
                UNION ALL
                SELECT 'Import' AS source, status AS kind,
                       'Batch #' || id || ' (' || source_label || '): +' || added || ', bỏ qua ' || skipped || ', lỗi ' || invalid AS message,
                       NULL AS details,
                       COALESCE(completed_at, started_at) AS created_at
                  FROM import_batches
            )
            ORDER BY created_at DESC
            LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 2000));

        var items = new List<ActivityLogItem>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(new ActivityLogItem(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                ParseTimestamp(reader.GetString(4))));
        }

        return items;
    }

    public async Task RecordBackupAsync(string path, long sizeBytes, string status, DateTimeOffset at, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO backup_history(path, size_bytes, status, created_at)
            VALUES ($path, $size, $status, $at);
            """;
        cmd.Parameters.AddWithValue("$path", path);
        cmd.Parameters.AddWithValue("$size", sizeBytes);
        cmd.Parameters.AddWithValue("$status", status);
        cmd.Parameters.AddWithValue("$at", at.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<BackupHistoryItem>> ListBackupsAsync(int limit = 50, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT id, path, size_bytes, status, created_at
              FROM backup_history
             ORDER BY id DESC
             LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 500));

        var items = new List<BackupHistoryItem>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(new BackupHistoryItem(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetInt64(2),
                reader.GetString(3),
                ParseTimestamp(reader.GetString(4))));
        }

        return items;
    }

    public async Task<string?> GetSettingAsync(string key, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT value FROM app_settings WHERE key = $key;";
        cmd.Parameters.AddWithValue("$key", key);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is null || result is DBNull ? null : Convert.ToString(result, CultureInfo.InvariantCulture);
    }

    public async Task SetSettingAsync(string key, string value, DateTimeOffset at, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO app_settings(key, value, updated_at)
            VALUES ($key, $value, $at)
            ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at;
            """;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$value", value);
        cmd.Parameters.AddWithValue("$at", at.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyDictionary<string, string>> GetAllSettingsAsync(CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT key, value FROM app_settings ORDER BY key;";

        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            dict[reader.GetString(0)] = reader.GetString(1);
        }

        return dict;
    }

    private static async Task RecalculateSingleCompletenessAsync(
        SqliteConnection connection,
        SqliteTransaction tx,
        long qpnId,
        string stamp,
        CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            UPDATE qpn_records
               SET completeness = CASE
                   WHEN EXISTS (SELECT 1 FROM qpn_file_links l WHERE l.qpn_id = $id AND l.link_type = 'Qpn')
                    AND EXISTS (SELECT 1 FROM qpn_file_links l WHERE l.qpn_id = $id AND l.link_type = 'Countermeasure')
                       THEN 'Complete'
                   WHEN EXISTS (SELECT 1 FROM qpn_file_links l WHERE l.qpn_id = $id AND l.link_type = 'Qpn')
                       THEN 'MissingCountermeasure'
                   WHEN EXISTS (SELECT 1 FROM qpn_file_links l WHERE l.qpn_id = $id AND l.link_type = 'Countermeasure')
                       THEN 'MissingQpnDocument'
                   ELSE 'MissingAll'
               END,
               updated_at = $at
             WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", qpnId);
        cmd.Parameters.AddWithValue("$at", stamp);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task InsertActivityAsync(
        SqliteConnection connection,
        SqliteTransaction? tx,
        string kind,
        string message,
        string? payload,
        string stamp,
        CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO activity_logs(kind, message, payload, created_at)
            VALUES ($kind, $msg, $payload, $at);
            """;
        cmd.Parameters.AddWithValue("$kind", kind);
        cmd.Parameters.AddWithValue("$msg", message);
        cmd.Parameters.AddWithValue("$payload", string.IsNullOrWhiteSpace(payload) ? DBNull.Value : payload);
        cmd.Parameters.AddWithValue("$at", stamp);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<IReadOnlyList<LinkedDocumentItem>> ReadLinksAsync(SqliteCommand cmd, CancellationToken ct)
    {
        var items = new List<LinkedDocumentItem>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(new LinkedDocumentItem(
                reader.GetInt64(0),
                reader.GetInt64(1),
                reader.GetString(2),
                reader.GetInt64(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6),
                reader.GetInt64(7),
                reader.GetInt64(8) != 0,
                reader.GetString(9),
                reader.GetInt64(10) != 0,
                ParseTimestamp(reader.GetString(11))));
        }

        return items;
    }

    private static DeadlineStage ParseStage(string raw)
        => Enum.TryParse<DeadlineStage>(raw, true, out var parsed) ? parsed : DeadlineStage.CorrectiveAction;

    private static DateTimeOffset ParseTimestamp(string raw)
        => DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dto)
            ? dto
            : DateTimeOffset.MinValue;
}
