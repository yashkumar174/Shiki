using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Shiki.Shell;
using Shiki.UI.Dashboard;

namespace Shiki.UI;

/// <summary>Something the bar can do: its name, icon, words it's found by, and what it does.</summary>
public sealed record BarAction(string Title, string Glyph, Action Run, string Keywords = "", string? Hint = null);

/// <summary>What the bar offers first for what's on screen ("For the text you selected": Fix, Shorter…).</summary>
public sealed record BarContext(string Label, string? Detail, IReadOnlyList<BarAction> Chips);

/// <summary>
/// The Shiki bar, from the one Shiki key: a box to type to the cat or find an action, what fits
/// what's on screen right now as buttons, then every action, searchable. Enter does the
/// highlighted row; typing anything that isn't an action asks the cat.
/// </summary>
public sealed class ShikiBar : Window
{
    public const double CardWidth = 620;
    const double Shadow = 18;
    const int Rows = 7;

    readonly DashKit _k;
    readonly string _catName;
    readonly IReadOnlyList<BarAction> _actions;
    readonly Action<string> _ask;
    readonly TextBox _box;
    readonly StackPanel _list = new();
    readonly ScrollViewer _scroll;
    readonly List<(Border Row, Action Run)> _rows = [];
    UIElement? _suggestions;
    int _selected;
    bool _closing;

    DashPalette P => _k.P;

    public ShikiBar(DashPalette palette, ImageSource head, string catName, string keyText, BarContext? context, IReadOnlyList<BarAction> actions, Action<string> ask, Action talk)
    {
        _k = new DashKit(palette);
        _catName = catName;
        _actions = actions;
        _ask = ask;

        Title = "Shiki";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Width = CardWidth + Shadow * 2;
        SizeToContent = SizeToContent.Height;
        UseLayoutRounding = true;

        // ---- The box ----
        var face = new Image { Source = head, Width = 24, Height = 24, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.NearestNeighbor);
        _box = new TextBox
        {
            FontFamily = DashKit.Sans,
            FontSize = 18,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = DashKit.B(P.Text),
            CaretBrush = DashKit.B(P.Text),
            SelectionBrush = DashKit.B(P.Accent),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        var hint = _k.Text($"Ask {catName}, or find something to do…", 18, P.Faint);
        hint.IsHitTestVisible = false;
        hint.VerticalAlignment = VerticalAlignment.Center;
        _box.TextChanged += (_, _) =>
        {
            hint.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            // Typing: the search results matter now; the suggestions step aside.
            if (_suggestions != null) _suggestions.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Fill();
        };
        var mic = _k.IconButton("\uE720", () => { Close(); talk(); }, $"Talk (or hold {keyText})", 15, P.Muted, 36);
        mic.VerticalAlignment = VerticalAlignment.Center;
        var top = new DockPanel { Margin = new Thickness(18, 14, 12, 12) };
        DockPanel.SetDock(face, Dock.Left);
        DockPanel.SetDock(mic, Dock.Right);
        top.Children.Add(face);
        top.Children.Add(mic);
        top.Children.Add(new Grid { Children = { hint, _box } });

        var stack = new StackPanel();
        stack.Children.Add(top);

        // ---- What fits what's on screen ----
        if (context != null && context.Chips.Count > 0)
        {
            var area = new StackPanel { Margin = new Thickness(18, 0, 18, 10) };
            var label = _k.Text(context.Label, 12.5, P.Muted, FontWeights.SemiBold);
            area.Children.Add(label);
            if (!string.IsNullOrWhiteSpace(context.Detail))
            {
                var detail = _k.Text(context.Detail, 12.5, P.Faint);
                detail.TextTrimming = TextTrimming.CharacterEllipsis;
                detail.Margin = new Thickness(0, 2, 0, 0);
                area.Children.Add(detail);
            }
            var chips = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            for (int i = 0; i < context.Chips.Count; i++)
            {
                var chip = context.Chips[i];
                var button = _k.Button(chip.Title, () => Do(chip.Run), i == 0 ? DashKit.Pill.Accent : DashKit.Pill.Quiet, chip.Glyph, 13);
                button.Margin = new Thickness(0, 0, 8, 8);
                if (i < 9) button.ToolTip = $"Alt+{i + 1}";
                chips.Children.Add(button);
            }
            area.Children.Add(chips);
            stack.Children.Add(area);
            _suggestions = area;
            PreviewKeyDown += (_, e) =>
            {
                // Alt+1…9: the suggestions, without the mouse.
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (Keyboard.Modifiers == ModifierKeys.Alt && key >= Key.D1 && key <= Key.D9 && key - Key.D1 < context.Chips.Count)
                {
                    e.Handled = true;
                    Do(context.Chips[key - Key.D1].Run);
                }
            };
        }

        // ---- Everything, searchable ----
        stack.Children.Add(new Border { Height = 1, Background = DashKit.B(P.Line), Margin = new Thickness(0, 0, 0, 6) });
        _scroll = new ScrollViewer { Content = _list, MaxHeight = Rows * 46 + 8, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(8, 0, 8, 4) };
        _scroll.Resources.Add(typeof(ScrollBar), DashboardWindow.ThinScrollBar(P, "0,4,2,4"));
        stack.Children.Add(_scroll);
        var keys = _k.Text($"Enter chooses · Esc closes · hold {keyText} to talk", 12, P.Faint);
        keys.Margin = new Thickness(20, 4, 18, 14);
        stack.Children.Add(keys);

        Content = new Border
        {
            Margin = new Thickness(Shadow),
            Background = DashKit.B(P.Card),
            BorderBrush = DashKit.B(P.Line),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(22),
            Child = stack,
            Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 6, Direction = 270, Opacity = P.Dark ? 0.55 : 0.2 },
        };

        PreviewKeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Escape: e.Handled = true; Close(); break;
                case Key.Down: e.Handled = true; Select(_selected + 1); break;
                case Key.Up: e.Handled = true; Select(_selected - 1); break;
                case Key.Enter:
                    e.Handled = true;
                    if (_selected >= 0 && _selected < _rows.Count) Do(_rows[_selected].Run);
                    break;
            }
        };
        Closing += (_, _) => _closing = true;
        Deactivated += (_, _) => { if (!_closing) Close(); };
        Loaded += (_, _) => { _box.Focus(); Keyboard.Focus(_box); };
        Fill();
    }

    /// <summary>Centred on the screen with the mouse, a little above the middle (where the eye goes).</summary>
    public void Place()
    {
        double scale = NativeMethods.SystemScale;
        NativeMethods.GetCursorPos(out var cursor);
        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(cursor.X, cursor.Y)).WorkingArea;
        Left = screen.Left / scale + (screen.Width / scale - Width) / 2;
        Top = screen.Top / scale + screen.Height / scale * 0.18;
    }

    void Do(Action run)
    {
        Close();
        // After the bar has gone (so the app underneath has the keyboard back).
        Dispatcher.BeginInvoke(run, System.Windows.Threading.DispatcherPriority.Background);
    }

    /// <summary>The rows for what's typed: matching actions, and "Ask the cat" for anything else.</summary>
    void Fill()
    {
        var query = _box.Text.Trim();
        var words = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = new List<(BarAction Action, int Score)>();
        foreach (var a in _actions)
        {
            if (words.Length == 0) { found.Add((a, 0)); continue; }
            var title = a.Title.ToLowerInvariant();
            var all = title + " " + a.Keywords.ToLowerInvariant();
            if (!words.All(w => all.Contains(w))) continue;
            int score = title.StartsWith(words[0]) ? 3 : title.Contains(words[0]) ? 2 : 1;
            found.Add((a, score));
        }
        var ordered = found.OrderByDescending(f => f.Score).Select(f => f.Action).ToList();

        _rows.Clear();
        _list.Children.Clear();
        void Row(string title, string glyph, string? hint, Action run, bool askRow = false)
        {
            var icon = _k.Icon(glyph, 15, askRow ? P.Accent : P.Muted);
            icon.Width = 22;
            icon.VerticalAlignment = VerticalAlignment.Center;
            var text = _k.Text(title, 15, P.Text, askRow ? FontWeights.SemiBold : FontWeights.Medium);
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            text.VerticalAlignment = VerticalAlignment.Center;
            text.Margin = new Thickness(12, 0, 0, 0);
            var dock = new DockPanel();
            if (hint != null)
            {
                var h = _k.Text(hint, 12.5, P.Faint);
                h.VerticalAlignment = VerticalAlignment.Center;
                h.Margin = new Thickness(12, 0, 0, 0);
                DockPanel.SetDock(h, Dock.Right);
                dock.Children.Add(h);
            }
            DockPanel.SetDock(icon, Dock.Left);
            dock.Children.Add(icon);
            dock.Children.Add(text);
            var row = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 10, 14, 10), Child = dock, Cursor = Cursors.Hand, Background = Brushes.Transparent };
            int index = _rows.Count;
            row.MouseEnter += (_, _) => Select(index);
            row.MouseLeftButtonUp += (_, e) => { e.Handled = true; Do(run); };
            _rows.Add((row, run));
            _list.Children.Add(row);
        }

        // Typed something that's not clearly an action: asking the cat comes first.
        bool actionFirst = ordered.Count > 0 && found.Max(f => f.Score) >= 3;
        void AskRow() { if (query.Length > 0) Row($"Ask {_catName}: “{query}”", "\uE8BD", "Enter", () => _ask(query), askRow: true); }
        if (!actionFirst) AskRow();
        foreach (var a in ordered) Row(a.Title, a.Glyph, a.Hint, a.Run);
        if (actionFirst) AskRow();
        Select(0);
    }

    void Select(int index)
    {
        if (_rows.Count == 0) return;
        _selected = Math.Clamp(index, 0, _rows.Count - 1);
        for (int i = 0; i < _rows.Count; i++) _rows[i].Row.Background = i == _selected ? DashKit.B(P.Hover) : Brushes.Transparent;
        _rows[_selected].Row.BringIntoView();
    }

    /// <summary>Dev aid: the card as it is, for a snapshot.</summary>
    public FrameworkElement Card()
    {
        var card = (FrameworkElement)Content;
        Content = null;
        return card;
    }

    /// <summary>Dev aid: types into the box (to snapshot a search).</summary>
    public void Type(string text) => _box.Text = text;
}
