using QpnManager.Infrastructure.Sqlite;

namespace QpnManager.Cli;

/// <summary>
/// <c>doctor [database]</c> / <c>audit [database]</c>: reports the health of a local QPN database
/// (schema version, integrity, counts, orphan links) without modifying it.
/// </summary>
internal static class DoctorCommand
{
    public static int Run(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            Console.WriteLine("doctor: a database path is required.");
            return 2;
        }

        var fullPath = Path.GetFullPath(databasePath);
        if (!File.Exists(fullPath))
        {
            Console.WriteLine($"doctor: database not found: {fullPath}");
            return 2;
        }

        var factory = new SqliteConnectionFactory(fullPath);
        var checker = new DatabaseHealthChecker(factory);
        var report = checker.CheckAsync().GetAwaiter().GetResult();

        Console.WriteLine("QPN database doctor / audit");
        Console.WriteLine($"   database            : {report.DatabasePath}");
        Console.WriteLine($"   schema version      : {report.SchemaVersion}");
        Console.WriteLine($"   integrity_check     : {report.IntegrityCheck}");
        Console.WriteLine($"   foreign keys        : {(report.ForeignKeyViolations.Count == 0 ? "ok" : report.ForeignKeyViolations.Count + " violation(s)")}");
        Console.WriteLine($"   QPN records         : {report.QpnCount}");
        Console.WriteLine($"   indexed files       : {report.FileIndexCount} ({report.AvailableFileCount} available)");
        Console.WriteLine($"   watch folders       : {report.WatchFolderCount} ({report.EnabledWatchFolderCount} enabled, {report.MissingWatchFolderCount} missing on disk)");
        Console.WriteLine($"   orphan QPN links    : {report.OrphanLinkCount}");
        Console.WriteLine($"   orphan candidates   : {report.OrphanCandidateCount}");
        Console.WriteLine($"   last backup         : {(report.LastBackupPath ?? "<none>")}");
        Console.WriteLine($"   checked at          : {report.CheckedAt:O}");

        if (report.ForeignKeyViolations.Count > 0)
        {
            foreach (var violation in report.ForeignKeyViolations)
            {
                Console.WriteLine($"   FK violation        : {violation}");
            }
        }

        var healthy =
            report.IntegrityCheck.Equals("ok", StringComparison.OrdinalIgnoreCase) &&
            report.ForeignKeyViolations.Count == 0 &&
            report.OrphanLinkCount == 0 &&
            report.OrphanCandidateCount == 0;

        Console.WriteLine();
        Console.WriteLine(healthy ? "RESULT: healthy" : "RESULT: problems found");
        return healthy ? 0 : 1;
    }
}