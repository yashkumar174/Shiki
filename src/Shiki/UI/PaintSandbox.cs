using System;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shiki.Core;
using Shiki.Core.Ai;
using Bitmap = System.Drawing.Bitmap;

namespace Shiki.UI;

/// <summary>
/// A pretend Paint for testing how the agent draws (a dev aid): brushes, colours, a fill tool and a
/// canvas. Lines go onto its own picture, never through the real mouse.
/// </summary>
public sealed class PaintSandbox : IAgentScreen
{
    const int W = 1280, H = 800, Top = 120, Side = 60;
    static readonly (string Name, System.Drawing.Color Colour)[] Colours =
    [
        ("Black", System.Drawing.Color.Black), ("Grey-50%", System.Drawing.Color.Gray), ("Dark red", System.Drawing.Color.DarkRed), ("Red", System.Drawing.Color.Red),
        ("Orange", System.Drawing.Color.Orange), ("Yellow", System.Drawing.Color.Yellow), ("Green", System.Drawing.Color.ForestGreen), ("Turquoise", System.Drawing.Color.DeepSkyBlue),
        ("Indigo", System.Drawing.Color.Indigo), ("Purple", System.Drawing.Color.Purple), ("White", System.Drawing.Color.White), ("Brown", System.Drawing.Color.SaddleBrown),
        ("Rose", System.Drawing.Color.LightPink), ("Gold", System.Drawing.Color.Gold), ("Lime", System.Drawing.Color.LimeGreen), ("Light turquoise", System.Drawing.Color.LightSkyBlue),
    ];

    readonly Grid _root = new() { Width = W, Height = H, Background = new SolidColorBrush(Color.FromRgb(0xE8, 0xEC, 0xF2)) };
    readonly Bitmap _canvas = new(W - 2 * Side, H - Top - 40);
    readonly Image _picture = new() { Stretch = Stretch.None };
    readonly TextBlock _now = new() { FontSize = 14, Margin = new Thickness(Side, 90, 0, 0) };
    string _tool = "Brushes";
    (string Name, System.Drawing.Color Colour) _colour = Colours[0];
    (int X, int Y) _cursor;

    public FrameworkElement Root => _root;
    public int Lines { get; private set; }
    public int Fills { get; private set; }
    /// <summary>Lines and fills by colour, in the order the colours were first used.</summary>
    public List<string> Used { get; } = [];
    public string? Misused { get; private set; }

    public PaintSandbox()
    {
        var bar = new WrapPanel { Margin = new Thickness(Side, 8, Side, 0), VerticalAlignment = VerticalAlignment.Top };
        foreach (var tool in new[] { "Pencil", "Brushes", "Fill with color", "Eraser", "Text" }) bar.Children.Add(Button(tool, null, () => _tool = tool));
        foreach (var colour in Colours) bar.Children.Add(Button(colour.Name, new SolidColorBrush(Color.FromRgb(colour.Colour.R, colour.Colour.G, colour.Colour.B)), () => _colour = colour));
        _root.Children.Add(bar);
        _root.Children.Add(_now);
        _root.Children.Add(new Border { Child = _picture, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(Side, Top, 0, 0) });
        _canvas.SetResolution(96, 96);
        using (var g = System.Drawing.Graphics.FromImage(_canvas)) g.Clear(System.Drawing.Color.White);
        Show();

        Button Button(string name, Brush? swatch, Action press)
        {
            var b = new Button { Content = swatch == null ? name : new Border { Width = 18, Height = 18, Background = swatch, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) }, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(8, 4, 8, 4), FontSize = 14 };
            AutomationProperties.SetName(b, name);
            b.Click += (_, _) => { press(); Show(); };
            return b;
        }
    }

    void Show()
    {
        using var stream = new MemoryStream();
        _canvas.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        stream.Position = 0;
        _picture.Source = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        _now.Text = $"Tool: {_tool}   Colour: {_colour.Name}";
    }

    void Note()
    {
        if (!Used.Contains(_colour.Name)) Used.Add(_colour.Name);
    }

    public (int Width, int Height) Size => (W, H);

    public byte[] Screenshot() => Zoom(0, 0, W, H);

    public byte[] Zoom(int x0, int y0, int x1, int y1)
    {
        _root.Measure(new Size(W, H));
        _root.Arrange(new Rect(0, 0, W, H));
        _root.UpdateLayout();
        var bitmap = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(_root);
        var area = new Int32Rect(Math.Clamp(Math.Min(x0, x1), 0, W - 8), Math.Clamp(Math.Min(y0, y1), 0, H - 8), 0, 0);
        area.Width = Math.Clamp(Math.Abs(x1 - x0), 8, W - area.X);
        area.Height = Math.Clamp(Math.Abs(y1 - y0), 8, H - area.Y);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(new CroppedBitmap(bitmap, area)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    public Task Stroke(IReadOnlyList<(double X, double Y)> points, CancellationToken ct)
    {
        if (_tool is not ("Pencil" or "Brushes" or "Eraser")) Misused ??= $"drew with {_tool}";
        var on = points.Select(p => new System.Drawing.PointF((float)p.X - Side, (float)p.Y - Top)).ToArray();
        if (on.Any(p => p.X < 0 || p.Y < 0 || p.X >= _canvas.Width || p.Y >= _canvas.Height)) Misused ??= "drew outside the canvas";
        using (var g = System.Drawing.Graphics.FromImage(_canvas))
        using (var pen = new System.Drawing.Pen(_tool == "Eraser" ? System.Drawing.Color.White : _colour.Colour, _tool == "Pencil" ? 2 : 5) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            if (on.Length == 1) on = [on[0], new(on[0].X + 0.5f, on[0].Y)];
            g.DrawLines(pen, on);
        }
        Lines++;
        Note();
        Show();
        return Task.CompletedTask;
    }

    public void Click(string button, int count, (int X, int Y)? at, string? modifiers)
    {
        if (at is { } p) _cursor = p;
        int x = _cursor.X - Side, y = _cursor.Y - Top;
        if (x < 0 || y < 0 || x >= _canvas.Width || y >= _canvas.Height) { Log.Info($"draw-test: clicked off the canvas at {_cursor}"); return; }
        if (_tool != "Fill with color") return;
        var from = _canvas.GetPixel(x, y).ToArgb();
        int to = _colour.Colour.ToArgb();
        if (from != to)
        {
            var todo = new Stack<(int X, int Y)>([(x, y)]);
            while (todo.TryPop(out var spot))
            {
                if (spot.X < 0 || spot.Y < 0 || spot.X >= _canvas.Width || spot.Y >= _canvas.Height || _canvas.GetPixel(spot.X, spot.Y).ToArgb() != from) continue;
                _canvas.SetPixel(spot.X, spot.Y, _colour.Colour);
                todo.Push((spot.X + 1, spot.Y)); todo.Push((spot.X - 1, spot.Y)); todo.Push((spot.X, spot.Y + 1)); todo.Push((spot.X, spot.Y - 1));
            }
        }
        Fills++;
        Note();
        Show();
    }

    public void Move(int x, int y) => _cursor = (x, y);
    public void Drag((int X, int Y) from, (int X, int Y) to, string? modifiers) => Stroke([from, to], default);
    public void Button(bool down) { }
    public (int X, int Y) Cursor() => _cursor;
    public void Scroll(string direction, int amount, (int X, int Y)? at, string? modifiers) { }
    public System.Threading.Tasks.Task Type(string text, System.Threading.CancellationToken ct) => System.Threading.Tasks.Task.CompletedTask;
    public void Key(string combo, int repeat) { }
    public void HoldKey(string combo, double seconds) { }
}
