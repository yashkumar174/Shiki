using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Shiki.Core;

namespace Shiki.UI.Dashboard;

/// <summary>
/// Every screen recording made with Shiki, newest first, by day: a picture of each, how long and
/// how big it is. Click to play it here; right-click to convert, share, show in its folder or
/// delete it. The files stay in Videos\Shiki (or the results folder); this is the way to them.
/// </summary>
public sealed class RecordingsPage(DashKit k, DashboardHost host)
{
    DashPalette P => k.P;
    static readonly HashSet<string> Videos = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mkv", ".webm", ".mov" };
    const double TileWidth = 300, PictureHeight = 169;

    public UIElement Build()
    {
        var folder = OutputPaths.RecordingsFolder;
        var files = List(folder);
        var page = new StackPanel { Margin = new Thickness(48, 40, 48, 56), MaxWidth = 1180, HorizontalAlignment = HorizontalAlignment.Stretch };

        // ---- The top ----
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel();
        left.Children.Add(k.Text("Recordings", 40, font: DashKit.Pixel));
        var line = files.Count == 0
            ? "What you record with Shiki shows up here."
            : $"{(files.Count == 1 ? "1 recording" : $"{files.Count} recordings")}, {PhonePage.Size(files.Sum(f => f.Length))}. They're kept in {Friendly(folder)}.";
        var intro = k.Text(line, 15, P.Muted, wrap: true);
        intro.Margin = new Thickness(0, 8, 0, 0);
        left.Children.Add(intro);
        head.Children.Add(left);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(16, 0, 0, 2) };
        var record = k.Button("Record the screen", host.Record, DashKit.Pill.Accent, "\uE714");
        record.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(record);
        buttons.Children.Add(k.Button("Open folder", () => Open(folder), DashKit.Pill.Quiet, "\uE838"));
        Grid.SetColumn(buttons, 1);
        head.Children.Add(buttons);
        page.Children.Add(head);

        if (files.Count == 0)
        {
            var empty = k.Text("Nothing recorded yet. Press Record the screen, pick an area (or Enter for the whole screen), and stop it from the same button or by saying \"stop recording\".", 15, P.Muted, wrap: true);
            empty.Margin = new Thickness(0, 40, 0, 0);
            empty.MaxWidth = 640;
            empty.HorizontalAlignment = HorizontalAlignment.Left;
            page.Children.Add(empty);
            return page;
        }

        foreach (var day in files.GroupBy(f => f.CreationTime.Date))
        {
            var label = k.Text(DayName(day.Key), 18, P.Text, FontWeights.Bold);
            label.Margin = new Thickness(2, 30, 0, 12);
            page.Children.Add(label);
            var wrap = new WrapPanel();
            foreach (var file in day) wrap.Children.Add(Tile(file));
            page.Children.Add(wrap);
        }
        return page;
    }

    UIElement Tile(FileInfo file)
    {
        var picture = new Border
        {
            Width = TileWidth,
            Height = PictureHeight,
            CornerRadius = new CornerRadius(14),
            Background = DashKit.B(P.Dark ? Color.FromRgb(0x05, 0x07, 0x0C) : Color.FromRgb(0x10, 0x16, 0x22)),
            BorderBrush = DashKit.B(P.Line),
            BorderThickness = new Thickness(1),
        };
        var play = new Border
        {
            Width = 40,
            Height = 40,
            CornerRadius = new CornerRadius(20),
            Background = DashKit.B(DashKit.A(Colors.Black, 0x88)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "\uE768", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 15, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 0, 0) },
        };
        var length = new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = DashKit.B(DashKit.A(Colors.Black, 0xA0)),
            Padding = new Thickness(7, 2, 7, 3),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(8),
            Visibility = Visibility.Collapsed,
        };
        var lengthText = k.Text("", 12, Colors.White, FontWeights.SemiBold);
        length.Child = lengthText;
        var layers = new Grid { Children = { picture, play, length } };

        var title = k.Text($"{file.CreationTime:HH:mm}", 14.5, P.Text, FontWeights.SemiBold);
        var sub = k.Text(PhonePage.Size(file.Length), 13, P.Muted);
        sub.Margin = new Thickness(8, 0, 0, 0);
        var caption = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 8, 0, 0), Children = { title, sub } };

        var tile = new StackPanel { Width = TileWidth, Margin = new Thickness(0, 0, 16, 18), Cursor = Cursors.Hand, Children = { layers, caption } };
        tile.ToolTip = file.Name;
        DashKit.Press(tile);
        tile.MouseLeftButtonUp += (_, e) => { e.Handled = true; host.OpenFile(file.FullName); };

        var menu = new ContextMenu();
        void Item(string header, Action act)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => act();
            menu.Items.Add(item);
        }
        Item("Play", () => host.OpenFile(file.FullName));
        Item("Convert…", () => host.Convert([file.FullName]));
        Item("Share", () => { if (Window.GetWindow(tile) is { } w) Shell.ShareSheet.Share(w, [file.FullName]); });
        Item("Copy", () => Shell.ShareSheet.Copy([file.FullName]));
        Item("Show in folder", () => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file.FullName}\"") { UseShellExecute = true })?.Dispose());
        Item("Delete (to the Recycle Bin)", () =>
        {
            if (MessageBox.Show($"Move \"{file.Name}\" to the Recycle Bin? You can put it back from there.", "Delete recording", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            if (Shell.ShareSheet.Recycle([file.FullName]) > 0 && Window.GetWindow(tile) is DashboardWindow dash) dash.RecordingsChanged();
        });
        tile.ContextMenu = menu;

        PhonePage.Thumb(file.FullName, image => picture.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill });
        // How long it is: read off the file in the background.
        var ui = tile.Dispatcher;
        _ = Task.Run(async () =>
        {
            var info = await Core.Phone.MediaInfo.ReadAsync(file.FullName);
            if (info.Duration is not { } d) return;
            var text = d.TotalHours >= 1 ? d.ToString(@"h\:mm\:ss") : TimeSpan.FromSeconds(Math.Max(1, Math.Round(d.TotalSeconds))).ToString(@"m\:ss");
            await ui.BeginInvoke(() => { lengthText.Text = text; length.Visibility = Visibility.Visible; });
        });
        return tile;
    }

    static List<FileInfo> List(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return [];
            return new DirectoryInfo(folder).EnumerateFiles()
                // Only Shiki's own recordings ("Recording 2026-12-11 23.25.24.mp4"): the folder may be the Desktop, with other videos in it.
                .Where(f => Videos.Contains(f.Extension) && f.Name.StartsWith("Recording ", StringComparison.OrdinalIgnoreCase) && (f.Attributes & FileAttributes.Hidden) == 0)
                .OrderByDescending(f => f.CreationTime)
                .ToList();
        }
        catch (Exception) { return []; }
    }

    static string Friendly(string folder)
    {
        var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        return folder.StartsWith(videos, StringComparison.OrdinalIgnoreCase) ? "Videos" + folder[videos.Length..] : folder;
    }

    static string DayName(DateTime day) =>
        day == DateTime.Today ? "Today"
        : day == DateTime.Today.AddDays(-1) ? "Yesterday"
        : day.Year == DateTime.Today.Year ? day.ToString("dddd, d MMMM")
        : day.ToString("d MMMM yyyy");

    static void Open(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true })?.Dispose();
        }
        catch (Exception) { }
    }
}
