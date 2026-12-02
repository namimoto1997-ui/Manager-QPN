using Microsoft.Win32;
using QpnManager.Office.Abstractions;

namespace QpnManager.Office.Interop;

/// <summary>
/// Reads the installed Office version, bitness and WebView2 runtime from the registry.
/// Used by the Phase 0 PoC and the Settings screen; never starts Office.
/// </summary>
public sealed class OfficeEnvironmentProbe : IOfficeEnvironmentProbe
{
    public Task<OfficeEnvironmentInfo> ProbeAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            return Task.FromResult(new OfficeEnvironmentInfo(
                null, false, false, false, false, ["Not running on Windows."]));
        }

        var problems = new List<string>();
        string? version = null;
        var is64 = false;

        using (var clickToRun = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Office\ClickToRun\Configuration"))
        {
            version = clickToRun?.GetValue("VersionToReport") as string;
            var platform = clickToRun?.GetValue("Platform") as string;
            is64 = string.Equals(platform, "x64", StringComparison.OrdinalIgnoreCase);
        }

        if (version is null)
        {
            using var office = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Office");
            version = office?.GetSubKeyNames()
                .OrderByDescending(name => name)
                .FirstOrDefault(name => Version.TryParse(name, out _));
            problems.Add("Office version not found in ClickToRun configuration; detected from registry keys only.");
        }

        var powerPoint = Type.GetTypeFromProgID("PowerPoint.Application") is not null;
        var excel = Type.GetTypeFromProgID("Excel.Application") is not null;
        if (!powerPoint)
        {
            problems.Add("PowerPoint COM ProgID is not registered.");
        }

        if (!excel)
        {
            problems.Add("Excel COM ProgID is not registered.");
        }

        var webView2 = IsWebView2Installed();
        if (!webView2)
        {
            problems.Add("WebView2 runtime not detected.");
        }

        return Task.FromResult(new OfficeEnvironmentInfo(version, is64, powerPoint, excel, webView2, problems));
    }

    private static bool IsWebView2Installed()
    {
        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            using var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F1E7E4C0-0B7A-4C0B-9F9F-7A1B0C9E1F11}");
            if (key?.GetValue("pv") is string)
            {
                return true;
            }
        }

        using var client = Registry.LocalMachine.OpenSubKey(
            @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F1E7E4C0-0B7A-4C0B-9F9F-7A1B0C9E1F11}");
        return client?.GetValue("pv") is string;
    }
}
