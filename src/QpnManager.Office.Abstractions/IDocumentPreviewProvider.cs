namespace QpnManager.Office.Abstractions;

public enum PreviewKind
{
    Unavailable = 0,
    Pdf = 1,
    Image = 2,
    Text = 3,
}

/// <summary>One preview request. Read-only by contract: providers must never write to the source file.</summary>
public sealed record PreviewRequest(int? SlideNumber = null, string? SheetName = null, int MaxWidth = 1600, bool ForceRefresh = false);

public sealed record PreviewResult(
    PreviewKind Kind,
    string? Path,
    string? Error,
    bool RequiresOfficeFallback,
    string? SourceHash = null)
{
    public bool IsSuccess => Kind != PreviewKind.Unavailable && Path is not null;

    public static PreviewResult Unavailable(string reason) => new(PreviewKind.Unavailable, null, reason, RequiresOfficeFallback: true);
}

/// <summary>
/// Office/OpenXML preview port (Module M07). Implementations may use OpenXML (no Office required)
/// or Office COM on a dedicated STA worker; either way the source document is never modified.
/// </summary>
public interface IDocumentPreviewProvider
{
    string Name { get; }

    bool CanHandle(string filePath);

    Task<PreviewResult> RenderAsync(string filePath, PreviewRequest request, CancellationToken ct = default);
}

/// <summary>Snapshot of the Office environment, produced by the Phase 0 PoC and shown in Settings.</summary>
public sealed record OfficeEnvironmentInfo(
    string? OfficeVersion,
    bool Is64BitOffice,
    bool PowerPointAvailable,
    bool ExcelAvailable,
    bool WebView2Available,
    IReadOnlyList<string> Problems)
{
    public bool IsUsable => PowerPointAvailable || ExcelAvailable;
}

public interface IOfficeEnvironmentProbe
{
    Task<OfficeEnvironmentInfo> ProbeAsync(CancellationToken ct = default);
}
