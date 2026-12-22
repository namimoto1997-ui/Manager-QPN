using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace QpnManager.Presentation.Wpf;

internal static class ThemeManager
{
    private static readonly IReadOnlyDictionary<string, string> LightPalette =
        new Dictionary<string, string>
        {
            ["AppBackgroundBrush"] = "#F8F6FA",
            ["SurfaceBrush"] = "#FFFFFF",
            ["SurfaceMutedBrush"] = "#F3EFF6",
            ["SidebarBrush"] = "#271C30",
            ["SidebarHoverBrush"] = "#392B43",
            ["AccentBrush"] = "#783F82",
            ["AccentHoverBrush"] = "#60316A",
            ["TextPrimaryBrush"] = "#271C30",
            ["MutedTextBrush"] = "#62576B",
            ["BorderBrush"] = "#E5DFEA",
            ["SuccessBrush"] = "#047857",
            ["WarningBrush"] = "#B45309",
            ["DangerBrush"] = "#B91C1C",
            ["FocusBrush"] = "#C58AD4",
            ["OnAccentBrush"] = "#FFFFFF",
            ["SidebarTextBrush"] = "#E5DFEA",
            ["SidebarMutedTextBrush"] = "#C9B9D2",
            ["SidebarBorderBrush"] = "#392B43",
            ["SidebarSelectedBrush"] = "#54365F",
            ["AlternateRowBrush"] = "#FCFBFD",
            ["HoverRowBrush"] = "#F7F0FA",
            ["SelectedRowBrush"] = "#EBD9F1",
            ["SuccessSurfaceBrush"] = "#ECFDF5",
            ["WarningSurfaceBrush"] = "#FFF7ED",
            ["DangerSurfaceBrush"] = "#FEF2F2",
            ["OnlineBorderBrush"] = "#A7F3D0",
            ["OverlayBrush"] = "#D9FFFFFF",
        };

    private static readonly IReadOnlyDictionary<string, string> DarkPalette =
        new Dictionary<string, string>
        {
            ["AppBackgroundBrush"] = "#19151E",
            ["SurfaceBrush"] = "#241D2B",
            ["SurfaceMutedBrush"] = "#392B43",
            ["SidebarBrush"] = "#17111E",
            ["SidebarHoverBrush"] = "#30243A",
            ["AccentBrush"] = "#E1AAEB",
            ["AccentHoverBrush"] = "#ECC7F4",
            ["TextPrimaryBrush"] = "#FAF6FC",
            ["MutedTextBrush"] = "#D6CCD9",
            ["BorderBrush"] = "#54445E",
            ["SuccessBrush"] = "#6EE7B7",
            ["WarningBrush"] = "#FCD34D",
            ["DangerBrush"] = "#FCA5A5",
            ["FocusBrush"] = "#ECC7F4",
            ["OnAccentBrush"] = "#35183C",
            ["SidebarTextBrush"] = "#E5DFEA",
            ["SidebarMutedTextBrush"] = "#C9B9D2",
            ["SidebarBorderBrush"] = "#392B43",
            ["SidebarSelectedBrush"] = "#573861",
            ["AlternateRowBrush"] = "#271C30",
            ["HoverRowBrush"] = "#392943",
            ["SelectedRowBrush"] = "#573861",
            ["SuccessSurfaceBrush"] = "#063B32",
            ["WarningSurfaceBrush"] = "#422006",
            ["DangerSurfaceBrush"] = "#450A0A",
            ["OnlineBorderBrush"] = "#065F46",
            ["OverlayBrush"] = "#E60B1220",
        };

    public static bool IsDark { get; private set; }
    public static void Apply(bool darkMode)
    {
        IsDark = darkMode;
        var resources = System.Windows.Application.Current.Resources;
        var palette = darkMode ? DarkPalette : LightPalette;

        foreach (var (key, value) in palette)
        {
            resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        }
    }
}
