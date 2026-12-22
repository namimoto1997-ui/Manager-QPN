using System.Diagnostics;
using System.Runtime.InteropServices;
using QpnManager.Office.Abstractions;

namespace QpnManager.Office.Interop;

/// <summary>
/// PowerPoint preview through a dedicated STA thread and invisible COM automation.
/// Safety rules enforced here:
/// - Macro-enabled decks (.pptm) are refused; <c>AutomationSecurity</c> is forced to
///   <c>msoAutomationSecurityForceDisable (3)</c> before opening any file.
/// - Files are opened read-only and untitled (no MRU pollution, source file never modified).
/// - Because PowerPoint is a single-instance COM server, <c>Quit()</c> is ONLY called when
///   this call actually spawned a new <c>POWERPNT</c> process with zero pre-existing decks;
///   an already-running user PowerPoint session is never terminated.
/// - Preview PDFs are written to user-private LocalAppData with automatic stale-file cleanup.
/// </summary>
public sealed class PowerPointComPreviewProvider : IDocumentPreviewProvider
{
    private const int MsoAutomationSecurityForceDisable = 3;
    private const int PpAlertsNone = 1;
    private const int PpSaveAsPdf = 32;
    private static readonly TimeSpan PreviewCacheTtl = TimeSpan.FromHours(24);
    private static readonly string[] Extensions = [".pptx", ".ppt"];

    public string Name => "PowerPoint COM (export to PDF)";

    public bool CanHandle(string filePath) => IsSupportedExtension(filePath);

    private static bool IsSupportedExtension(string filePath)
        => !string.IsNullOrWhiteSpace(filePath) &&
           Extensions.Contains(Path.GetExtension(filePath), StringComparer.OrdinalIgnoreCase);

    public Task<PreviewResult> RenderAsync(string filePath, PreviewRequest request, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            return Task.FromResult(PreviewResult.Unavailable("Office COM is only available on Windows."));
        }

        if (ct.IsCancellationRequested)
        {
            return Task.FromCanceled<PreviewResult>(ct);
        }

        return RunOnStaThreadAsync(() => Render(filePath, request, ct), ct);
    }

    private static Task<PreviewResult> RunOnStaThreadAsync(Func<PreviewResult> work, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<PreviewResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                tcs.TrySetResult(work());
            }
            catch (OperationCanceledException ex)
            {
                tcs.TrySetCanceled(ex.CancellationToken);
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        })
        {
            Name = "QpnManager.OfficeCom.STA",
            IsBackground = true,
        };

        if (OperatingSystem.IsWindows())
        {
            thread.SetApartmentState(ApartmentState.STA);
        }

        thread.Start();
        return tcs.Task;
    }

    private static PreviewResult Render(string filePath, PreviewRequest request, CancellationToken ct)
    {
        if (!IsSupportedExtension(filePath))
        {
            return PreviewResult.Unavailable("Unsupported or macro-enabled PowerPoint format.");
        }

        if (!File.Exists(filePath))
        {
            return PreviewResult.Unavailable("Source file not found.");
        }

        var cacheDir = GetPreviewCacheDirectory();
        Directory.CreateDirectory(cacheDir);
        CleanupStaleCacheBestEffort(cacheDir);
        var output = Path.Combine(cacheDir, $"{Guid.NewGuid():N}.pdf");

        var hadExistingPowerPoint = HasRunningPowerPointProcess();
        object? application = null;
        object? presentation = null;
        int? previousAutomationSecurity = null;
        int? previousDisplayAlerts = null;
        var shouldQuitApplication = false;

        try
        {
            var type = Type.GetTypeFromProgID("PowerPoint.Application");
            if (type is null)
            {
                return PreviewResult.Unavailable("PowerPoint is not installed (ProgID missing).");
            }

            application = Activator.CreateInstance(type);
            dynamic app = application!;

            int openBefore = app.Presentations.Count;
            shouldQuitApplication = !hadExistingPowerPoint && openBefore == 0;

            try
            {
                previousAutomationSecurity = (int)app.AutomationSecurity;
                app.AutomationSecurity = MsoAutomationSecurityForceDisable;
            }
            catch (COMException)
            {
                return PreviewResult.Unavailable("Unable to enforce PowerPoint macro security policy.");
            }

            try
            {
                previousDisplayAlerts = (int)app.DisplayAlerts;
                app.DisplayAlerts = PpAlertsNone;
            }
            catch (COMException)
            {
            }

            presentation = app.Presentations.Open(
                filePath,
                ReadOnly: -1,
                Untitled: -1,
                WithWindow: 0);

            ct.ThrowIfCancellationRequested();

            dynamic deck = presentation!;
            deck.SaveAs(output, PpSaveAsPdf);
            return new PreviewResult(PreviewKind.Pdf, output, null, RequiresOfficeFallback: false);
        }
        catch (COMException ex)
        {
            TryDeleteFile(output);
            return PreviewResult.Unavailable($"Office COM failure: {ex.Message}");
        }
        catch
        {
            TryDeleteFile(output);
            throw;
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
                    dynamic app = application;
                    if (!shouldQuitApplication)
                    {
                        if (previousAutomationSecurity.HasValue)
                        {
                            app.AutomationSecurity = previousAutomationSecurity.Value;
                        }

                        if (previousDisplayAlerts.HasValue)
                        {
                            app.DisplayAlerts = previousDisplayAlerts.Value;
                        }
                    }
                    else if ((int)app.Presentations.Count == 0)
                    {
                        app.Quit();
                    }
                }
                catch (COMException)
                {
                }

                Marshal.FinalReleaseComObject(application);
            }
        }
    }

    private static bool HasRunningPowerPointProcess()
    {
        var processes = Process.GetProcessesByName("POWERPNT");
        try
        {
            return processes.Length > 0;
        }
        finally
        {
            foreach (var p in processes)
            {
                p.Dispose();
            }
        }
    }

    private static string GetPreviewCacheDirectory()
    {
        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(baseDir))
        {
            baseDir = Path.GetTempPath();
        }

        return Path.Combine(baseDir, "QpnManager", "preview-cache");
    }

    private static void CleanupStaleCacheBestEffort(string cacheDir)
    {
        try
        {
            var cutoff = DateTime.UtcNow - PreviewCacheTtl;
            foreach (var file in Directory.EnumerateFiles(cacheDir, "*.pdf"))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) < cutoff)
                    {
                        File.Delete(file);
                    }
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
