using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Shiki.Shell;

namespace Shiki.UI;

/// <summary>A row in <see cref="BroMenu"/>. Give <see cref="IsOn"/> to make it a switch.</summary>
public sealed record MenuEntry(string Glyph, string Text, Action OnClick, Func<bool>? IsOn = null);

/// <summary>A row of picture chips, e.g. which cat to show.</summary>
public sealed record MenuChoice(string Text, IReadOnlyList<ChoiceOption> Options, Func<string> Current, Action<string> Select);

public sealed record ChoiceOption(string Id, string Label, ImageSource? Image = null, FontFamily? Font = null);

/// <summary>
/// The menu for the tray icon and a right-click on the cat, in the same card as every other popup.
/// </summary>
public sealed class BroMenu : Window
{
    const double MenuWidth = 300, Pad = 18;

    readonly Palette _p = Theme.Current;
    const double Radius = 16;
    readonly Point _anchorPx;
    readonly Grid _host = new();
    readonly Grid _outer = new();
    readonly Border _panel;
    readonly TranslateTransform _slide = new();
    readonly DispatcherTimer _outsideClick = new() { Interval = TimeSpan.FromMilliseconds(40) };
    bool _closing, _opensUp;

    readonly string _title;
    readonly string? _stats;

    /// <param name="title">The cat's name at the top.</param>
    /// <param name="stats">A tally line under it ("142 files converted…"), or null for none yet.</param>
    public BroMenu(Point anchorPx, string subtitle, IReadOnlyList<object?> entries, ImageSource? avatar, string title = "Shiki", string? stats = null)
    {
        _title = title;
        _stats = stats;
        _anchorPx = anchorPx;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Left = -10000;
        Opacity = 0;
        UseLayoutRounding = true;

        var stack = new StackPanel { Margin = new Thickness(8) };
        stack.Children.Add(Header(subtitle, avatar));
        foreach (var entry in entries)
            stack.Children.Add(entry switch
            {
                MenuEntry row => Row(row),
                MenuChoice choice => Choice(choice),
                _ => Separator(),
            });

        // Taller than the screen (a small or zoomed display): scroll rather than run off the edge.
        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)anchorPx.X, (int)anchorPx.Y)).WorkingArea;
        double room = screen.Height / NativeMethods.SystemScale - 24;
        stack.Measure(new Size(MenuWidth, double.PositiveInfinity));
        UIElement body = stack;
        if (stack.DesiredSize.Height > room)
            body = new ScrollViewer { Content = stack, Height = room, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        _panel = new Border { Width = MenuWidth, CornerRadius = new CornerRadius(Radius), Child = body };
        _host.Margin = new Thickness(Pad);
        _outer.Children.Add(_host);
        _outer.RenderTransform = _slide;
        Content = _outer;

        // Size is known up front so it can open towards the free side.
        _panel.Measure(new Size(MenuWidth, double.PositiveInfinity));
        Width = MenuWidth + Pad * 2;
        Height = Math.Ceiling(_panel.DesiredSize.Height) + Pad * 2;

        SourceInitialized += (_, _) => PlaceAndBuild();
        Loaded += (_, _) => Open();
        Deactivated += (_, _) => CloseAnimated();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) CloseAnimated(); };
        _outsideClick.Tick += (_, _) =>
        {
            bool pressed = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_LBUTTON) & 0x8000) != 0
                || (NativeMethods.GetAsyncKeyState(NativeMethods.VK_RBUTTON) & 0x8000) != 0;
            if (pressed && !_panel.IsMouseOver) CloseAnimated();
        };
        Closed += (_, _) => { _outsideClick.Stop(); };
    }

    void PlaceAndBuild()
    {
        var fromDevice = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var anchor = fromDevice.Transform(_anchorPx);
        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)_anchorPx.X, (int)_anchorPx.Y)).WorkingArea;
        var area = new Rect(fromDevice.Transform(new Point(screen.Left, screen.Top)), fromDevice.Transform(new Point(screen.Right, screen.Bottom)));

        // Open toward the free side of the screen, like Windows does for tray menus.
        _opensUp = anchor.Y + Height - Pad > area.Bottom;
        double left = anchor.X - Pad, top = _opensUp ? anchor.Y - Height + Pad : anchor.Y - Pad;
        // Max before min: if it's still bigger than the screen, it sits at the top-left rather than throwing.
        Left = Snap(Math.Max(area.Left - Pad, Math.Min(left, area.Right - Width + Pad)));
        Top = Snap(Math.Max(area.Top - Pad, Math.Min(top, area.Bottom - Height + Pad)));

        _host.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(Radius),
            Background = Theme.Brush(_p.WedgeRest),
            BorderBrush = Theme.Brush(_p.SurfaceBorder),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Direction = 270, Opacity = 0.5 },
        });
        _host.Children.Add(_panel);

        var hwnd = new WindowInteropHelper(this).Handle;
        var style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(style | NativeMethods.WS_EX_TOOLWINDOW));
    }

    /// <summary>Dev aid: the card as it looks open, for a picture.</summary>
    public FrameworkElement Picture()
    {
        var card = new Border { CornerRadius = new CornerRadius(Radius), Background = Theme.Brush(_p.WedgeRest), BorderBrush = Theme.Brush(_p.SurfaceBorder), BorderThickness = new Thickness(1), Margin = new Thickness(Pad), Child = _panel };
        return card;
    }

    static double Snap(double dip)
    {
        double scale = NativeMethods.SystemScale;
        return Math.Round(dip * scale) / scale;
    }

    void Open()
    {
        NativeMethods.ForceForeground(new WindowInteropHelper(this).Handle);
        Activate();
        _outsideClick.Start();
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(_opensUp ? 10 : -10, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
    }

    public void CloseAnimated()
    {
        if (_closing) return;
        _closing = true;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(110));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
    }

    // ---- Pieces ----

    UIElement Header(string subtitle, ImageSource? avatar)
    {
        var picture = new Image { Width = Snap(36), Height = Snap(36), Source = avatar, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.NearestNeighbor);

        var name = new TextBlock
        {
            Text = _title,
            FontFamily = Theme.DisplayFont,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = Theme.Brush(_p.Text),
        };
        var sub = new TextBlock { Text = subtitle, FontFamily = Theme.TextFont, FontSize = 11.5, Foreground = Theme.Brush(_p.SubtleText), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
        var text = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { name } };
        if (_stats != null)
            text.Children.Add(new TextBlock
            {
                Text = _stats,
                FontFamily = Theme.LabelFont,
                FontSize = 12,
                Foreground = Theme.Brush(Theme.Lighten(Theme.Brand, _p.Dark ? 0.3 : 0)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0),
            });
        text.Children.Add(sub);

        var row = new DockPanel { Margin = new Thickness(10, 10, 10, 8) };
        DockPanel.SetDock(picture, Dock.Left);
        row.Children.Add(picture);
        row.Children.Add(text);
        return row;
    }

    UIElement Separator() => new Rectangle
    {
        Height = 1,
        Margin = new Thickness(10, 4, 10, 4),
        Fill = Theme.Brush(_p.SurfaceBorder),
    };

    TextBlock Label(string text) => new()
    {
        Text = text,
        FontFamily = Theme.LabelFont,
        FontSize = 13,
        Foreground = Theme.Brush(_p.Text),
        VerticalAlignment = VerticalAlignment.Center,
    };

    Border HoverRow(double height, out SolidColorBrush hover)
    {
        var brush = new SolidColorBrush(Colors.Transparent);
        hover = brush;
        var row = new Border
        {
            Height = height,
            CornerRadius = new CornerRadius(10),
            Background = brush,
            Padding = new Thickness(10, 0, 10, 0),
            Cursor = Cursors.Hand,
        };
        var fast = TimeSpan.FromMilliseconds(90);
        var hot = _p.RowHover;
        row.MouseEnter += (_, _) => brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(hot, fast));
        row.MouseLeave += (_, _) => brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Colors.Transparent, fast));
        return row;
    }

    UIElement Row(MenuEntry entry)
    {
        var row = HoverRow(36, out _);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var glyph = new TextBlock { Text = entry.Glyph, FontFamily = Theme.IconFont, FontSize = 15, Foreground = Theme.Brush(_p.SubtleText), VerticalAlignment = VerticalAlignment.Center };
        var label = Label(entry.Text);
        Grid.SetColumn(label, 1);
        grid.Children.Add(glyph);
        grid.Children.Add(label);

        Switch? toggle = null;
        if (entry.IsOn != null)
        {
            toggle = new Switch(entry.IsOn(), _p);
            Grid.SetColumn(toggle.View, 2);
            grid.Children.Add(toggle.View);
        }
        row.Child = grid;

        row.MouseLeftButtonUp += (_, _) =>
        {
            if (_closing) return;
            if (toggle != null)
            {
                entry.OnClick();
                toggle.Set(entry.IsOn!());
            }
            else
            {
                CloseAnimated();
                // Run after the menu is gone, e.g. so a file dialog isn't hidden behind it.
                Dispatcher.BeginInvoke(entry.OnClick, DispatcherPriority.Background);
            }
        };
        return row;
    }

    UIElement Choice(MenuChoice choice)
    {
        var grid = new Grid { Margin = new Thickness(10, 4, 10, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = Label(choice.Text);
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);

        var chips = new StackPanel { Orientation = Orientation.Horizontal };
        Grid.SetColumn(chips, 2);
        grid.Children.Add(chips);

        var borders = new List<(ChoiceOption option, Border chip)>();
        void Refresh()
        {
            string current = choice.Current();
            foreach (var (option, chip) in borders)
                chip.BorderBrush = Theme.Brush(option.Id == current ? Theme.Brand : Colors.Transparent);
        }

        foreach (var option in choice.Options)
        {
            UIElement content;
            if (option.Image != null)
            {
                var image = new Image { Source = option.Image, Width = Snap(32), Height = Snap(32) };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
                content = image;
            }
            else
            {
                content = new TextBlock
                {
                    Text = option.Label,
                    FontFamily = option.Font ?? Theme.LabelFont,
                    FontSize = 12.5,
                    Foreground = Theme.Brush(_p.Text),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 6, 0),
                };
            }

            var chip = new Border
            {
                Height = Snap(40),
                MinWidth = Snap(40),
                Margin = new Thickness(4, 0, 0, 0),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1.5),
                Background = Theme.Brush(_p.RowHover),
                Cursor = Cursors.Hand,
                ToolTip = option.Label,
                Child = content,
            };
            if (content is FrameworkElement fe) { fe.HorizontalAlignment = HorizontalAlignment.Center; fe.VerticalAlignment = VerticalAlignment.Center; }
            chip.MouseLeftButtonUp += (_, _) =>
            {
                if (_closing) return;
                choice.Select(option.Id);
                Refresh();
            };
            borders.Add((option, chip));
            chips.Children.Add(chip);
        }
        Refresh();
        return grid;
    }

    /// <summary>An on/off switch: rounded.</summary>
    sealed class Switch
    {
        public Border View { get; }
        readonly SolidColorBrush _track, _border, _knob;
        readonly TranslateTransform _knobMove = new();
        readonly Palette _p;

        public Switch(bool on, Palette p)
        {
            _p = p;
            _track = new SolidColorBrush(on ? Theme.Brand : Colors.Transparent);
            _border = new SolidColorBrush(on ? Theme.Brand : p.SubtleText);
            _knob = new SolidColorBrush(on ? Colors.White : p.SubtleText);
            var knob = new Ellipse { Width = 12, Height = 12, Fill = _knob, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(3, 0, 0, 0), RenderTransform = _knobMove };
            View = new Border
            {
                Width = 38,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Background = _track,
                BorderBrush = _border,
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = knob,
            };
            _knobMove.X = on ? 18 : 0;
        }

        public void Set(bool on)
        {
            var time = TimeSpan.FromMilliseconds(160);
            _knobMove.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(on ? 18 : 0, time) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            _track.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(on ? Theme.Brand : Colors.Transparent, time));
            _border.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(on ? Theme.Brand : _p.SubtleText, time));
            _knob.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(on ? Colors.White : _p.SubtleText, time));
        }
    }
}
