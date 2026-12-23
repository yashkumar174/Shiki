using System;
using System.Windows.Media;
using Shiki.Core;

namespace Shiki.UI;

/// <summary>Design tokens: night (ink blue) or day, as the dashboard is set. Every popup, menu and editor uses these.</summary>
public sealed class Palette
{
    public required bool Dark { get; init; }
    /// <summary>The wheel's disc, and its edge.</summary>
    public required Color GlassTint { get; init; }
    public required Color GlassRim { get; init; }
    public required Color WedgeRest { get; init; }
    public required Color WedgeEdge { get; init; }
    public required Color Label { get; init; }
    public required Color SubLabel { get; init; }
    public required Color HubPill { get; init; }
    /// <summary>Menus and toasts.</summary>
    public required Color Surface { get; init; }
    public required Color SurfaceBorder { get; init; }
    public required Color RowHover { get; init; }
    public required Color Text { get; init; }
    public required Color SubtleText { get; init; }
    public required Color Track { get; init; }
}

public static class Theme
{
    /// <summary>Moonlight blue: what can be pressed or is chosen.</summary>
    public static readonly Color Brand = Color.FromRgb(0x5A, 0xB9, 0xFC);
    public static readonly Color BrandDeep = Color.FromRgb(0x19, 0x71, 0xC2);

    /// <summary>Manrope for everything read; Segoe UI for what it doesn't cover (Devanagari, symbols).</summary>
    public static readonly FontFamily TextFont = new(new Uri("pack://application:,,,/"), "./Assets/Fonts/#Manrope ExtraLight, Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily DisplayFont = TextFont;
    public static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    public static readonly FontFamily PixelFont = new(new Uri("pack://application:,,,/"), "./Assets/Fonts/#Pixelify Sans");

    /// <summary>Short UI labels such as menu rows.</summary>
    public static FontFamily LabelFont => TextFont;

    /// <summary>The one look: menus, notes, the wheel and the pills by the cat.</summary>
    public static Palette Current => Editor;

    // ---- The dashboard's look, shared by everything Shiki shows ----

    /// <summary>Light or dark for the dashboard and its editors; set from settings (or Windows).</summary>
    public static bool EditorDark { get; set; }
    public static Palette Editor => EditorDark ? NightEditor : DayEditor;
    /// <summary>What can be pressed in the dashboard's editors and settings (the dashboard's accent).</summary>
    public static Color EditorAccent => EditorDark ? Color.FromRgb(0x5A, 0xB9, 0xFC) : Color.FromRgb(0x19, 0x71, 0xC2);
    public static Color EditorAccentText => EditorDark ? Color.FromRgb(0x06, 0x11, 0x1F) : Colors.White;

    static readonly Palette DayEditor = new()
    {
        Dark = false,
        GlassTint = Color.FromRgb(0xF4, 0xF7, 0xFB),
        GlassRim = Color.FromRgb(0xD8, 0xE0, 0xEB),
        WedgeRest = Color.FromRgb(0xFF, 0xFF, 0xFF),
        WedgeEdge = Color.FromRgb(0xD8, 0xE0, 0xEB),
        Label = Color.FromRgb(0x0E, 0x17, 0x26),
        SubLabel = Color.FromRgb(0x52, 0x60, 0x77),
        HubPill = Color.FromRgb(0xE6, 0xEC, 0xF4),
        Surface = Color.FromRgb(0xF4, 0xF7, 0xFB),
        SurfaceBorder = Color.FromRgb(0xD8, 0xE0, 0xEB),
        RowHover = Color.FromRgb(0xE6, 0xEC, 0xF4),
        Text = Color.FromRgb(0x0E, 0x17, 0x26),
        SubtleText = Color.FromRgb(0x52, 0x60, 0x77),
        Track = Color.FromRgb(0xDC, 0xE5, 0xF0),
    };

    static readonly Palette NightEditor = new()
    {
        Dark = true,
        GlassTint = Color.FromRgb(0x0E, 0x12, 0x1B),
        GlassRim = Color.FromRgb(0x22, 0x2B, 0x3C),
        WedgeRest = Color.FromRgb(0x14, 0x1A, 0x27),
        WedgeEdge = Color.FromRgb(0x22, 0x2B, 0x3C),
        Label = Color.FromRgb(0xE9, 0xED, 0xF3),
        SubLabel = Color.FromRgb(0x9A, 0xA5, 0xB8),
        HubPill = Color.FromRgb(0x1A, 0x21, 0x32),
        Surface = Color.FromRgb(0x0E, 0x12, 0x1B),
        SurfaceBorder = Color.FromRgb(0x22, 0x2B, 0x3C),
        RowHover = Color.FromRgb(0x1A, 0x21, 0x32),
        Text = Color.FromRgb(0xE9, 0xED, 0xF3),
        SubtleText = Color.FromRgb(0x9A, 0xA5, 0xB8),
        Track = Color.FromRgb(0x1D, 0x28, 0x40),
    };

    public static Color Accent(FileKind kind) => kind switch
    {
        FileKind.Image => Color.FromRgb(0xFF, 0x8A, 0x3D), // tangerine
        FileKind.Video => Color.FromRgb(0x4C, 0x8D, 0xF6), // blue
        FileKind.Audio => Color.FromRgb(0x2F, 0xD3, 0xA0), // mint
        FileKind.Pdf => Color.FromRgb(0xFF, 0x5A, 0x6E),   // coral
        FileKind.Document => Color.FromRgb(0xE6, 0xB3, 0x4A), // amber
        _ => Brand,
    };

    public static string KindGlyph(FileKind kind) => kind switch
    {
        FileKind.Image => "\uE91B",
        FileKind.Video => "\uE714",
        FileKind.Audio => "\uE8D6",
        FileKind.Pdf => "\uEA90",
        _ => "\uE8A5",
    };

    public static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public static Color Lighten(Color c, double amount) => Color.FromArgb(c.A,
        (byte)(c.R + (255 - c.R) * amount), (byte)(c.G + (255 - c.G) * amount), (byte)(c.B + (255 - c.B) * amount));

    public static Color WithAlpha(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);
}
