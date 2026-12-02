using System.Text;
using QpnDesk.Application.Import;
using QpnDesk.Domain.Matching;
using QpnDesk.Domain.Qpn;
using QpnDesk.Infrastructure.Sqlite;

Console.OutputEncoding = Encoding.UTF8;

Console.WriteLine("QPN Manager — headless verification");
Console.WriteLine($"runtime      : {Environment.Version}");
Console.WriteLine($"os           : {Environment.OSVersion.VersionString}");
Console.WriteLine($"culture      : {System.Globalization.CultureInfo.CurrentCulture.Name}");
Console.WriteLine();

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
Console.WriteLine(failures == 0 ? "RESULT: all matching expectations passed" : $"RESULT: {failures} matching expectation(s) FAILED");
return failures == 0 ? 0 : 1;
