using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace QpnManager.Presentation.Wpf;

internal static class ThemeManager
{
    private static readonly IReadOnlyDictionary<string, string> LightPalette =
        new Dictionary<string, string>
        {
            ["AppBackgroundBrush"] = "#F6F8FB",
            ["SurfaceBrush"] = "#FFFFFF",
            ["SurfaceMutedBrush"] = "#F1F5F9",
            ["SidebarBrush"] = "#0F172A",
            ["SidebarHoverBrush"] = "#1E293B",
            ["AccentBrush"] = "#0F766E",
            ["AccentHoverBrush"] = "#115E59",
            ["TextPrimaryBrush"] = "#0F172A",
            ["MutedTextBrush"] = "#475569",
            ["BorderBrush"] = "#E2E8F0",
            ["SuccessBrush"] = "#047857",
            ["WarningBrush"] = "#B45309",
            ["DangerBrush"] = "#B91C1C",
            ["FocusBrush"] = "#14B8A6",
            ["OnAccentBrush"] = "#FFFFFF",
            ["SidebarTextBrush"] = "#E2E8F0",
            ["SidebarMutedTextBrush"] = "#94A3B8",
            ["SidebarBorderBrush"] = "#1E293B",
            ["SidebarSelectedBrush"] = "#1C3344",
            ["AlternateRowBrush"] = "#FAFCFD",
            ["HoverRowBrush"] = "#F0FDFA",
            ["SelectedRowBrush"] = "#CCFBF1",
            ["SuccessSurfaceBrush"] = "#ECFDF5",
            ["WarningSurfaceBrush"] = "#FFF7ED",
            ["DangerSurfaceBrush"] = "#FEF2F2",
            ["OnlineBorderBrush"] = "#A7F3D0",
            ["OverlayBrush"] = "#D9FFFFFF",
        };

    private static readonly IReadOnlyDictionary<string, string> DarkPalette =
        new Dictionary<string, string>
        {
            ["AppBackgroundBrush"] = "#0B1220",
            ["SurfaceBrush"] = "#111827",
            ["SurfaceMutedBrush"] = "#1E293B",
            ["SidebarBrush"] = "#020617",
            ["SidebarHoverBrush"] = "#172033",
            ["AccentBrush"] = "#2DD4BF",
            ["AccentHoverBrush"] = "#5EEAD4",
            ["TextPrimaryBrush"] = "#F8FAFC",
            ["MutedTextBrush"] = "#CBD5E1",
            ["BorderBrush"] = "#334155",
            ["SuccessBrush"] = "#6EE7B7",
            ["WarningBrush"] = "#FCD34D",
            ["DangerBrush"] = "#FCA5A5",
            ["FocusBrush"] = "#5EEAD4",
            ["OnAccentBrush"] = "#042F2E",
            ["SidebarTextBrush"] = "#E2E8F0",
            ["SidebarMutedTextBrush"] = "#94A3B8",
            ["SidebarBorderBrush"] = "#1E293B",
            ["SidebarSelectedBrush"] = "#134E4A",
            ["AlternateRowBrush"] = "#0F172A",
            ["HoverRowBrush"] = "#172F35",
            ["SelectedRowBrush"] = "#134E4A",
            ["SuccessSurfaceBrush"] = "#063B32",
            ["WarningSurfaceBrush"] = "#422006",
            ["DangerSurfaceBrush"] = "#450A0A",
            ["OnlineBorderBrush"] = "#065F46",
            ["OverlayBrush"] = "#E60B1220",
        };

    public static void Apply(bool darkMode)
    {
        var resources = System.Windows.Application.Current.Resources;
        var palette = darkMode ? DarkPalette : LightPalette;

        foreach (var (key, value) in palette)
        {
            resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        }
    }
}
