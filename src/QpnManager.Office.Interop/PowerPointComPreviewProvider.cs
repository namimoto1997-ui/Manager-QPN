using System.Runtime.InteropServices;
using QpnManager.Office.Abstractions;

namespace QpnManager.Office.Interop;

/// <summary>
/// PowerPoint preview through a privately owned, invisible COM instance.
/// Safety rules enforced here: no macros, no external link updates, read-only open,
/// only the instance created by this process is closed (never the user's PowerPoint windows).
/// Runs only on Windows with Office installed; callers must supply a dedicated STA thread.
/// </summary>
public sealed class PowerPointComPreviewProvider : IDocumentPreviewProvider
{
    private static readonly string[] Extensions = [".pptx", ".ppt", ".pptm"];

    public string Name => "PowerPoint COM (export to PDF)";

    public bool CanHandle(string filePath)
        => !string.IsNullOrWhiteSpace(filePath) &&
           Extensions.Contains(Path.GetExtension(filePath), StringComparer.OrdinalIgnoreCase);

    public Task<PreviewResult> RenderAsync(string filePath, PreviewRequest request, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            return Task.FromResult(PreviewResult.Unavailable("Office COM is only available on Windows."));
        }

        return Task.Run(() => Render(filePath, request, ct), ct);
    }

    private static PreviewResult Render(string filePath, PreviewRequest request, CancellationToken ct)
    {
        if (!File.Exists(filePath))
        {
            return PreviewResult.Unavailable("Source file not found.");
        }

        var output = Path.Combine(Path.GetTempPath(), "qpn-desk-preview", $"{Guid.NewGuid():N}.pdf");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);

        object? application = null;
        object? presentation = null;
        try
        {
            var type = Type.GetTypeFromProgID("PowerPoint.Application");
            if (type is null)
            {
                return PreviewResult.Unavailable("PowerPoint is not installed (ProgID missing).");
            }

            application = Activator.CreateInstance(type);
            dynamic app = application!;
            app.DisplayAlerts = 1; // ppAlertsNone
            presentation = app.Presentations.Open(
                filePath,
                ReadOnly: -1,
                Untitled: 0,
                WithWindow: 0);

            ct.ThrowIfCancellationRequested();

            dynamic deck = presentation!;
            deck.SaveAs(output, 32); // ppSaveAsPDF
            return new PreviewResult(PreviewKind.Pdf, output, null, RequiresOfficeFallback: false);
        }
        catch (COMException ex)
        {
            return PreviewResult.Unavailable($"Office COM failure: {ex.Message}");
        }
        finally
        {
            if (presentation is not null)
            {
                try
                {
                    ((dynamic)presentation).Close();
                }
                catch (COMException)
                {
                }

                Marshal.FinalReleaseComObject(presentation);
            }

            if (application is not null)
            {
                try
                {
                    ((dynamic)application).Quit();
                }
                catch (COMException)
                {
                }

                Marshal.FinalReleaseComObject(application);
            }
        }
    }
}
