using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Shiki.UI.Dashboard;

namespace Shiki.UI;

/// <summary>Something the bar can do: its name, icon, words it's found by, and what it does.</summary>
public sealed record BarAction(string Title, string Glyph, Action Run, string Keywords = "", string? Hint = null);

/// <summary>What the bar offers first for what's on screen ("Selected text": Fix, Shorter…).</summary>
public sealed record BarContext(string Label, string? Detail, IReadOnlyList<BarAction> Chips);

/// <summary>
/// The Shiki bar, from the one Shiki key: a small card that pops up from the cat. A slim box to
/// type to the cat (or find a tool), and a row of what fits what's on screen right now. The list
/// of tools shows only while typing. Enter does the highlighted row, or the first suggestion.
/// </summary>
public sealed class ShikiBar : Window
{
    public const double CardWidth = 440;
    const double Shadow = 16;
    const int Rows = 5;

    readonly DashKit _k;
    readonly string _catName;
    readonly IReadOnlyList<BarAction> _actions;
    readonly IReadOnlyList<BarAction> _chips;
    readonly Action<string> _ask;
    readonly TextBox _box;
    readonly StackPanel _list = new();
    readonly Border _results;
    readonly List<(Border Row, Action Run)> _rows = [];
    UIElement? _suggestions;
    int _selected;
    bool _closing;
    double _bottom = -1;

    DashPalette P => _k.P;

    public ShikiBar(DashPalette palette, ImageSource head, string catName, string keyText, BarContext? context, IReadOnlyList<BarAction> actions, Action<string> ask, Action talk)
    {
        _k = new DashKit(palette);
        _catName = catName;
        _actions = actions;
        _chips = context?.Chips ?? [];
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
        var face = new Image { Source = head, Width = 20, Height = 20, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.NearestNeighbor);
        _box = new TextBox
        {
            FontFamily = DashKit.Sans,
            FontSize = 15,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = DashKit.B(P.Text),
            CaretBrush = DashKit.B(P.Text),
            SelectionBrush = DashKit.B(P.Accent),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        var hint = _k.Text($"Ask {catName}, or find a tool…", 15, P.Faint);
        hint.IsHitTestVisible = false;
        hint.VerticalAlignment = VerticalAlignment.Center;
        _box.TextChanged += (_, _) =>
        {
            hint.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            // Typing: the search results matter now; the suggestions step aside.
            if (_suggestions != null) _suggestions.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Fill();
        };
        var mic = _k.IconButton("\uE720", () => { Close(); talk(); }, $"Talk (or hold {keyText})", 13, P.Muted, 30);
        mic.VerticalAlignment = VerticalAlignment.Center;
        var top = new DockPanel { Margin = new Thickness(14, 10, 8, 10) };
        DockPanel.SetDock(face, Dock.Left);
        DockPanel.SetDock(mic, Dock.Right);
        top.Children.Add(face);
        top.Children.Add(mic);
        top.Children.Add(new Grid { Children = { hint, _box } });

        var stack = new StackPanel();
        stack.Children.Add(top);

        // ---- One row: what fits what's on screen ----
        if (_chips.Count > 0)
        {
            var area = new StackPanel { Margin = new Thickness(14, 0, 14, 8) };
            var label = _k.Text(context!.Label, 11.5, P.Faint, FontWeights.SemiBold);
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            area.Children.Add(label);
            var chips = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            for (int i = 0; i < _chips.Count; i++)
            {
                var chip = _chips[i];
                var button = _k.Button(chip.Title, () => Do(chip.Run), i == 0 ? DashKit.Pill.Accent : DashKit.Pill.Quiet, chip.Glyph, 12);
                button.Padding = new Thickness(10, 5, 11, 6);
                button.Margin = new Thickness(0, 0, 6, 6);
                if (i < 9) button.ToolTip = i == 0 ? "Enter, or Alt+1" : $"Alt+{i + 1}";
                chips.Children.Add(button);
            }
            area.Children.Add(chips);
            stack.Children.Add(area);
            _suggestions = area;
            PreviewKeyDown += (_, e) =>
            {
                // Alt+1…9: the suggestions, without the mouse.
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (Keyboard.Modifiers == ModifierKeys.Alt && key >= Key.D1 && key <= Key.D9 && key - Key.D1 < _chips.Count)
                {
                    e.Handled = true;
                    Do(_chips[key - Key.D1].Run);
                }
            };
        }

        // ---- The tools, only while typing ----
        var scroll = new ScrollViewer { Content = _list, MaxHeight = Rows * 40 + 6, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        scroll.Resources.Add(typeof(ScrollBar), DashboardWindow.ThinScrollBar(P, "0,4,2,4"));
        _results = new Border
        {
            BorderBrush = DashKit.B(P.Line),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(6, 6, 6, 6),
            Child = scroll,
            Visibility = Visibility.Collapsed,
        };
        stack.Children.Add(_results);

        var card = new Border
        {
            Margin = new Thickness(Shadow),
            Background = DashKit.B(P.Card),
            BorderBrush = DashKit.B(P.Line),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Child = stack,
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Direction = 270, Opacity = P.Dark ? 0.5 : 0.18 },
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
                    if (_rows.Count > 0 && _selected < _rows.Count) Do(_rows[_selected].Run);
                    else if (_chips.Count > 0) Do(_chips[0].Run);
                    break;
            }
        };
        // It grows upwards from the cat: the bottom stays put as the list comes and goes.
        SizeChanged += (_, _) => { if (_bottom >= 0) Top = _bottom - ActualHeight; };
        Closing += (_, _) => _closing = true;
        Deactivated += (_, _) => { if (!_closing) Close(); };
        Content = card;
        var thought = new Thought(this, card, Shadow);
        Loaded += (_, _) => { thought.Open(wait: false); _box.Focus(); Keyboard.Focus(_box); };
    }

    /// <summary>Just above the cat (its bottom centre here), kept on the screen.</summary>
    public void Place(Point bottomCentre)
    {
        var area = SystemParameters.WorkArea;
        Left = Math.Clamp(bottomCentre.X - Width / 2, area.Left - Shadow + 8, area.Right - Width + Shadow - 8);
        _bottom = Math.Min(bottomCentre.Y + Shadow, area.Bottom + Shadow - 8);
        Top = _bottom - (ActualHeight > 0 ? ActualHeight : 140);
    }

    void Do(Action run)
    {
        Close();
        // After the bar has gone (so the app underneath has the keyboard back).
        Dispatcher.BeginInvoke(run, System.Windows.Threading.DispatcherPriority.Background);
    }

    /// <summary>The rows for what's typed: matching tools, and "Ask the cat" for anything else.</summary>
    void Fill()
    {
        var query = _box.Text.Trim();
        _rows.Clear();
        _list.Children.Clear();
        _results.Visibility = query.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (query.Length == 0) return;

        var words = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = new List<(BarAction Action, int Score)>();
        foreach (var a in _actions)
        {
            var title = a.Title.ToLowerInvariant();
            var all = title + " " + a.Keywords.ToLowerInvariant();
            if (!words.All(w => all.Contains(w))) continue;
            found.Add((a, title.StartsWith(words[0]) ? 3 : title.Contains(words[0]) ? 2 : 1));
        }
        var ordered = found.OrderByDescending(f => f.Score).Select(f => f.Action).Take(8).ToList();

        void Row(string title, string glyph, Action run, bool askRow = false)
        {
            var icon = _k.Icon(glyph, 13, askRow ? P.Accent : P.Muted);
            icon.Width = 20;
            icon.VerticalAlignment = VerticalAlignment.Center;
            var text = _k.Text(title, 13.5, P.Text, askRow ? FontWeights.SemiBold : FontWeights.Medium);
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            text.VerticalAlignment = VerticalAlignment.Center;
            text.Margin = new Thickness(10, 0, 0, 0);
            var dock = new DockPanel();
            DockPanel.SetDock(icon, Dock.Left);
            dock.Children.Add(icon);
            dock.Children.Add(text);
            var row = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 8, 12, 8), Child = dock, Cursor = Cursors.Hand, Background = Brushes.Transparent };
            int index = _rows.Count;
            row.MouseEnter += (_, _) => Select(index);
            row.MouseLeftButtonUp += (_, e) => { e.Handled = true; Do(run); };
            _rows.Add((row, run));
            _list.Children.Add(row);
        }

        // Typed something that's not clearly a tool: asking the cat comes first.
        bool toolFirst = ordered.Count > 0 && found.Max(f => f.Score) >= 3;
        void AskRow() => Row($"Ask {_catName}: “{query}”", "\uE8BD", () => _ask(query), askRow: true);
        if (!toolFirst) AskRow();
        foreach (var a in ordered) Row(a.Title, a.Glyph, a.Run);
        if (toolFirst) AskRow();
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
