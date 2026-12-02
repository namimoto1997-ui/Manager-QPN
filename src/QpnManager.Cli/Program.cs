using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using QpnManager.Application.Import;
using QpnManager.Cli;
using QpnManager.Application.Scanning;
using QpnManager.Domain.Matching;
using QpnManager.Domain.Qpn;
using QpnManager.Infrastructure.Files;
using QpnManager.Infrastructure.Scanning;
using QpnManager.Infrastructure.Sqlite;

Console.OutputEncoding = Encoding.UTF8;

Console.WriteLine("QPN Manager — headless verification");
Console.WriteLine($"runtime      : {Environment.Version}");
Console.WriteLine($"os           : {Environment.OSVersion.VersionString}");
Console.WriteLine($"culture      : {System.Globalization.CultureInfo.CurrentCulture.Name}");
Console.WriteLine();

// `doctor`/`audit [database]` reports the health of a local QPN database without modifying it.
if (args.Length > 0 && (string.Equals(args[0], "doctor", StringComparison.OrdinalIgnoreCase) ||
                          string.Equals(args[0], "audit", StringComparison.OrdinalIgnoreCase)))
{
    return DoctorCommand.Run(args.Length > 1 ? args[1] : Path.Combine("data", "qpn.db"));
}

// `corpus [folder]` reviews real file names only; the rest of this harness is the smoke + benchmark run.
if (args.Length > 0 && string.Equals(args[0], "corpus", StringComparison.OrdinalIgnoreCase))
{
    return CorpusReportCommand.Run(args.Length > 1 ? args[1] : "samples_real");
}

Console.WriteLine("1) Identifier parsing");
foreach (var raw in new[] { "261130004-VOC", "261121001", "261130004", "261130004-voc", " 261130004 ", "2611300", "261130004-VOC-2" })
{
    var ok = QpnIdentifier.TryParse(raw, out var identifier);
    Console.WriteLine($"   {raw,-22} -> {(ok ? identifier!.Code : "INVALID")}");
}

Console.WriteLine();
Console.WriteLine("2) Exact filename matching (suffix-aware, no substring matching)");
var matcher = new ExactFilenameMatcher();
var expectations = new (QpnIdentifier Code, string File, MatchKind Expected)[]
{
    (QpnIdentifier.Parse("261130004"), "D:/qpn/261130004.pptx", MatchKind.Exact),
    (QpnIdentifier.Parse("261130004-VOC"), "D:/qpn/261130004-VOC.pptx", MatchKind.Exact),
    (QpnIdentifier.Parse("261130004"), "D:/qpn/261130004-VOC.pptx", MatchKind.NearMissSuffix),
    (QpnIdentifier.Parse("261130004"), "D:/qpn/261130004-Review.pptx", MatchKind.Exact),
    (QpnIdentifier.Parse("261130004"), "D:/qpn/2611300041.pptx", MatchKind.NearMissNumber),
    (QpnIdentifier.Parse("261130004"), "D:/qpn/261130004-VOC-v2.pptx", MatchKind.NearMissSuffix),
    (QpnIdentifier.Parse("261130004-VOC"), "D:/qpn/261130004-VOC-v2.pptx", MatchKind.Exact),
    (QpnIdentifier.Parse("261130004"), "D:/qpn/261130004-v2.pptx", MatchKind.Exact),
    (QpnIdentifier.Parse("261121001"), "D:/qpn/261130004_261121001.pptx", MatchKind.Exact),
    (QpnIdentifier.Parse("261130004"), "D:/qpn/abc.pptx", MatchKind.None),
};

var failures = 0;
foreach (var (code, file, expected) in expectations)
{
    var match = matcher.Match(code, file);
    var verdict = match.Kind == expected ? "PASS" : "FAIL";
    if (match.Kind != expected)
    {
        failures++;
    }

    Console.WriteLine($"   [{verdict}] {code.Code,-16} {FilenameIdentifierScanner.LeafName(file),-34} {match.Kind}");
}

Console.WriteLine();
Console.WriteLine("3) Daily QPN list import (preview + append-only commit)");
var dbPath = Path.Combine(Path.GetTempPath(), "qpn-desk-smoke", "qpn-smoke.db");
if (File.Exists(dbPath))
{
    File.Delete(dbPath);
}

var factory = new SqliteConnectionFactory(dbPath);
var repository = new SqliteQpnRepository(factory);
var schemaVersion = await repository.EnsureSchemaAsync();
var import = new QpnImportService(repository);

var paste = """
    Mã QPN
    261130004-VOC
    261121001
    261121001
    261130004
    not-a-code
    261130004-VOC
    """;

var preview = await import.PreviewPasteAsync(paste);
Console.WriteLine($"   schema version : {schemaVersion}");
Console.WriteLine($"   preview rows   : total={preview.TotalCount} new={preview.NewCount} duplicate-in-batch={preview.DuplicateInBatchCount} existing={preview.ExistingCount} invalid={preview.InvalidCount} ignored={preview.IgnoredCount}");

var first = await import.CommitAsync(preview);
Console.WriteLine($"   commit #1      : batch={first.BatchId} inserted={first.Inserted} skipped={first.Skipped} invalid={first.Invalid}");

var second = await import.PreviewPasteAsync(paste);
var secondResult = await import.CommitAsync(second);
Console.WriteLine($"   commit #2      : inserted={secondResult.Inserted} existing={second.ExistingCount} (append-only, no overwrite)");
Console.WriteLine($"   records in db  : {await repository.CountAsync()}");
Console.WriteLine($"   database       : {dbPath}");

Console.WriteLine();
Console.WriteLine("4) Completeness states, deadline stage and record details");
Console.WriteLine($"   documents complete    : {DocumentCompletenessRules.Evaluate(true, true)}");
Console.WriteLine($"   missing countermeasure: {DocumentCompletenessRules.Evaluate(true, false)}");
var now = DateTimeOffset.UtcNow;
Console.WriteLine($"   deadline stage         : {DeadlineStage.CorrectiveAction}");
Console.WriteLine($"   deadline in 1 day      : {DeadlineRules.Evaluate(now.AddDays(1), now, DeadlineStage.CorrectiveAction)}");
Console.WriteLine($"   deadline 2 days ago    : {DeadlineRules.Evaluate(now.AddDays(-2), now, DeadlineStage.CorrectiveAction)}");
Console.WriteLine($"   deadline closed        : {DeadlineRules.Evaluate(now.AddDays(-2), now, DeadlineStage.Closed)}");

var storedDetails = await repository.GetDetailsAsync("261121001");
Console.WriteLine($"   details before         : {(storedDetails is null ? "<none>" : storedDetails.Model ?? "<empty>")}");
await repository.SaveDetailsAsync(
    "261121001",
    new QpnRecordDetails("A-100", "PN-77", "Khách hàng A", "Lắp ráp", new DateOnly(2026, 11, 21), "Nứt", 3, "Dụng cụ mòn"),
    DateTimeOffset.UtcNow);
var loadedDetails = await repository.GetDetailsAsync("261121001");
Console.WriteLine($"   details after          : {loadedDetails?.Model} / {loadedDetails?.PartNumber} / {loadedDetails?.Quantity}");
var stillThere = await repository.FindAsync("261121001");
Console.WriteLine($"   record intact          : code={stillThere?.Code} status={stillThere?.Status}");

Console.WriteLine();
Console.WriteLine("5) Folder index scan — cold and warm benchmark (T-206)");
var benchCount = args.Length > 0 && int.TryParse(args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var requestedCount)
    ? requestedCount
    : 20_000;

var benchRoot = Path.Combine(Path.GetTempPath(), "qpn-desk-bench", Guid.NewGuid().ToString("N"));
var benchDocs = Path.Combine(benchRoot, "docs");
Directory.CreateDirectory(benchDocs);

var createTimer = Stopwatch.StartNew();
for (var i = 0; i < benchCount; i++)
{
    var folder = Path.Combine(benchDocs, $"group-{i % 100:000}");
    if (i < 100)
    {
        Directory.CreateDirectory(folder);
    }

    await File.WriteAllTextAsync(Path.Combine(folder, $"{261_000_000 + i:000000000}.pptx"), $"synthetic document {i}");
}

createTimer.Stop();
Console.WriteLine($"   files created   : {benchCount} in {createTimer.ElapsedMilliseconds} ms");

var benchFactory = new SqliteConnectionFactory(Path.Combine(benchRoot, "data", "bench.db"));
await new SqliteQpnRepository(benchFactory).EnsureSchemaAsync();
var benchStore = new SqliteFileIndexStore(benchFactory);
var benchIndexer = new FolderIndexer(benchStore, new LocalFileSource(), options: ScanOptions.Immediate);

var cold = await benchIndexer.ScanAsync(benchDocs, ScanOptions.Immediate);
var warm = await benchIndexer.ScanAsync(benchDocs, ScanOptions.Immediate);

File.WriteAllText(Path.Combine(benchDocs, "group-000", $"{261_000_000:000000000}.pptx"), "a longer replacement body to force re-fingerprinting");
var changed = await benchIndexer.ScanAsync(benchDocs, ScanOptions.Immediate);

static string PerFile(ScanSummary summary) => summary.Discovered == 0
    ? "n/a"
    : (summary.Duration.TotalMilliseconds * 1000 / summary.Discovered).ToString("0.0", CultureInfo.InvariantCulture) + " us/file";

static string Counters(ScanSummary s)
    => $"added={s.Added} updated={s.Updated} renamed={s.Renamed} unchanged={s.Unchanged} "
        + $"unavailable={s.MarkedUnavailable} unstable={s.Unstable} locked={s.Locked} temp={s.TemporarySkipped}";

Console.WriteLine($"   cold scan       : {cold.Duration.TotalMilliseconds,8:0} ms  {PerFile(cold)}  indexed={cold.Discovered} {Counters(cold)}");
Console.WriteLine($"   warm scan       : {warm.Duration.TotalMilliseconds,8:0} ms  {PerFile(warm)}  indexed={warm.Discovered} {Counters(warm)}");
Console.WriteLine($"   after 1 change  : {changed.Duration.TotalMilliseconds,8:0} ms  indexed={changed.Discovered} {Counters(changed)}");
Console.WriteLine($"   index database  : {new FileInfo(Path.Combine(benchRoot, "data", "bench.db")).Length / 1024} KB for {cold.Discovered} rows");

SqliteConnection.ClearAllPools();
Directory.Delete(benchRoot, recursive: true);

Console.WriteLine();
Console.WriteLine(failures == 0 ? "RESULT: all matching expectations passed" : $"RESULT: {failures} matching expectation(s) FAILED");
return failures == 0 ? 0 : 1;
