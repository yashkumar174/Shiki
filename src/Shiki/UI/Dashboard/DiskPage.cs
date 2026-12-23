using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Shiki.Core;
using Shiki.Shell;

namespace Shiki.UI.Dashboard;

/// <summary>
/// Disk space: how full the Windows drive is, what's safe to delete (ticked; one button, one yes),
/// and the biggest things only the person can judge, with a way to find them. What it found is
/// kept while the dashboard is rebuilt around it.
/// </summary>
public sealed class DiskPage(DashKit k)
{
    internal enum Phase { Looking, Ready, Asking, Cleaning }

    internal sealed class State
    {
        public Phase Phase = Phase.Looking;
        public List<DiskCare.Found> Found = [];
        public readonly HashSet<string> Ticked = [];
        public List<(string Path, string Note, long Bytes, bool Folder)>? Big;
        public string Now = "";
        public string? Done;
        public DateTime Looked;
        public Action? Changed;
    }

    static readonly State Mine = new();
    internal State S { get; init; } = Mine;
    readonly StackPanel _body = new();
    DashPalette P => k.P;

    public UIElement Build()
    {
        var page = new StackPanel { Margin = new Thickness(48, 40, 48, 56), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Stretch };
        page.Children.Add(k.Text("Disk space", 40, font: DashKit.Pixel));
        page.Children.Add(_body);
        // The page on screen now is the one that follows along.
        S.Changed = Fill;
        Fill();
        if (S == Mine && S.Phase is Phase.Looking or Phase.Ready && DateTime.Now - S.Looked > TimeSpan.FromMinutes(2)) Look();
        return page;
    }

    void Look()
    {
        S.Looked = DateTime.Now;
        S.Phase = Phase.Looking;
        S.Changed?.Invoke();
        _ = Work();
        async Task Work()
        {
            var at = DiskCare.Places.Real;
            try
            {
                S.Found = await Task.Run(() => DiskCare.Scan(at, default));
                S.Ticked.Clear();
                foreach (var f in S.Found.Where(f => f.Spot.Ticked && f.Blocked == null)) S.Ticked.Add(f.Spot.Id);
            }
            catch (Exception ex) { Log.Error("Looking for what can go", ex); }
            S.Phase = Phase.Ready;
            S.Changed?.Invoke();
            try { S.Big = await Task.Run(() => DiskCare.Big(at, default)); }
            catch (Exception ex) { Log.Error("Looking for big files", ex); S.Big = []; }
            S.Changed?.Invoke();
        }
    }

    async void Clean()
    {
        var ids = S.Ticked.ToList();
        S.Phase = Phase.Cleaning;
        S.Now = "";
        S.Changed?.Invoke();
        try
        {
            var progress = new Progress<string>(name => { S.Now = name; if (S.Phase == Phase.Cleaning) S.Changed?.Invoke(); });
            var outcome = await Task.Run(() => DiskCare.Clean(DiskCare.Places.Real, ids, progress, default));
            S.Done = Say(outcome);
        }
        catch (Exception ex)
        {
            Log.Error("Disk clean-up", ex);
            S.Done = "Something went wrong part-way. What was already deleted is gone; the rest is still there.";
        }
        Look();
    }

    /// <summary>"Freed 14 GB. C: now has 31 GB free. 12 files were in use and stayed."</summary>
    internal static string Say(DiskCare.Outcome outcome)
    {
        var left = outcome.Skipped switch { 0 => "", 1 => " One thing was in use, so it stayed.", _ => $" {outcome.Skipped:N0} things were in use, so they stayed." };
        return outcome.Bytes == 0 ? $"Nothing was deleted.{left}" : $"Freed {FileChores.Size(outcome.Bytes)}. {DiskCare.Drive.TrimEnd('\\')} now has {FileChores.Size(DiskCare.Room().Free)} free.{left}";
    }

    void Fill()
    {
        _body.Children.Clear();
        void Add(UIElement e, double top) { e.SetValue(FrameworkElement.MarginProperty, new Thickness(0, top, 0, 0)); _body.Children.Add(e); }

        Add(Gauge(), 18);
        if (S.Done != null) Add(k.Text(S.Done, 15.5, P.Text, FontWeights.SemiBold, wrap: true), 18);

        // ---- What can go ----
        Add(k.Text("Safe to delete", 26, font: DashKit.Pixel), 32);
        if (S.Phase == Phase.Looking && S.Found.Count == 0)
        {
            Add(k.Text("Looking for what can go…", 15, P.Muted), 8);
            return;
        }
        if (S.Found.Count == 0) Add(k.Text("Nothing worth deleting. It's already tidy.", 15, P.Muted), 8);
        else
        {
            Add(k.Text("Leftovers and copies that apps make again when they need them. Your own files aren't in here.", 15, P.Muted, wrap: true), 6);
            var rows = new StackPanel();
            foreach (var found in S.Found.Where(f => f.Spot.Way != DiskCare.Way.Bin)) rows.Children.Add(Row(found, rows.Children.Count > 0));
            if (rows.Children.Count > 0) Add(k.Card(rows, new Thickness(20, 6, 20, 6)), 14);
            foreach (var bin in S.Found.Where(f => f.Spot.Way == DiskCare.Way.Bin)) Add(k.Card(Row(bin, false), new Thickness(20, 6, 20, 6)), 12);
            Add(Act(), 18);
        }

        // ---- Big things ----
        Add(k.Text("Big things of yours", 26, font: DashKit.Pixel), 38);
        Add(k.Text(S.Big == null ? "Looking…" : S.Big.Count == 0 ? "No files over 200 MB in your folders." : "Shiki doesn't delete these. Look at each one, then move it to another drive or delete it yourself.", 15, P.Muted, wrap: true), 6);
        if (S.Big is { Count: > 0 } big)
        {
            var rows = new StackPanel();
            foreach (var (path, note, bytes, folder) in big)
                rows.Children.Add(Line(folder ? "\uE8B7" : "\uE7C3", folder ? path : Path.GetFileName(path), note, bytes, k.Button("Show", () => Show(path, folder), DashKit.Pill.Quiet, size: 13), rows.Children.Count > 0));
            Add(k.Card(rows, new Thickness(20, 6, 20, 6)), 14);
        }
        var windows = new StackPanel { Orientation = Orientation.Horizontal };
        windows.Children.Add(k.Button("Open Windows' own clean-up", () => Open("ms-settings:storagesense"), DashKit.Pill.Quiet, "\uE713"));
        var hint = k.Text("For leftovers of Windows updates.", 14, P.Muted);
        hint.Margin = new Thickness(14, 0, 0, 0);
        hint.VerticalAlignment = VerticalAlignment.Center;
        windows.Children.Add(hint);
        Add(windows, 24);
    }

    UIElement Gauge()
    {
        var (free, total) = DiskCare.Room();
        bool low = DiskCare.Low(free, total);
        var stack = new StackPanel();
        stack.Children.Add(k.Text($"{DiskCare.Drive.TrimEnd('\\')} has {FileChores.Size(free)} free of {FileChores.Size(total)}{(low ? ": nearly full" : "")}", 18, low ? P.Danger : P.Text, FontWeights.SemiBold));
        double used = total > 0 ? Math.Clamp(1 - (double)free / total, 0.01, 0.99) : 0.5;
        var bar = new Grid { Height = 12, Margin = new Thickness(0, 12, 0, 0) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(used, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - used, GridUnitType.Star) });
        var track = new Border { Background = DashKit.B(P.Selected), CornerRadius = new CornerRadius(6) };
        Grid.SetColumnSpan(track, 2);
        bar.Children.Add(track);
        bar.Children.Add(new Border { Background = DashKit.B(low ? P.Danger : P.Accent), CornerRadius = new CornerRadius(6) });
        stack.Children.Add(bar);
        return stack;
    }

    UIElement Row(DiskCare.Found found, bool rule)
    {
        bool can = found.Blocked == null && S.Phase == Phase.Ready;
        bool on = S.Ticked.Contains(found.Spot.Id);
        var box = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(on ? 0 : 1.5),
            BorderBrush = DashKit.B(P.Faint),
            Background = DashKit.B(on ? P.Accent : Colors.Transparent),
            Child = on ? k.Icon("\uE73E", 13, P.AccentText) : null,
            Opacity = found.Blocked == null ? 1 : 0.4,
        };
        if (box.Child is TextBlock tick) (tick.HorizontalAlignment, tick.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        var line = Line(null, found.Spot.Name, found.Blocked ?? found.Spot.Why, found.Bytes, null, rule, box);
        if (!can) return line;
        void Flip()
        {
            if (!S.Ticked.Remove(found.Spot.Id)) S.Ticked.Add(found.Spot.Id);
            S.Changed?.Invoke();
        }
        line.Cursor = Cursors.Hand;
        line.Focusable = true;
        System.Windows.Automation.AutomationProperties.SetName(line, $"{found.Spot.Name}, {FileChores.Size(found.Bytes)}, {(on ? "ticked" : "not ticked")}");
        line.MouseLeftButtonUp += (_, e) => { e.Handled = true; Flip(); };
        line.KeyDown += (_, e) => { if (e.Key == Key.Space) { e.Handled = true; Flip(); } };
        return line;
    }

    Border Line(string? glyph, string name, string note, long bytes, UIElement? button, bool rule, UIElement? lead = null)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        lead ??= k.Icon(glyph ?? "", 17, P.Muted);
        if (lead is FrameworkElement f) (f.HorizontalAlignment, f.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Center);
        grid.Children.Add(lead);
        var title = k.Text(name, 15.5, P.Text, FontWeights.SemiBold);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.ToolTip = name;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, k.Text(note, 13.5, P.Muted, wrap: true) } };
        Grid.SetColumn(words, 1);
        grid.Children.Add(words);
        var size = k.Text(FileChores.Size(bytes), 15.5, P.Text, FontWeights.SemiBold);
        size.Margin = new Thickness(18, 0, 0, 0);
        size.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(size, 2);
        grid.Children.Add(size);
        if (button != null)
        {
            button.SetValue(FrameworkElement.MarginProperty, new Thickness(16, 0, 0, 0));
            Grid.SetColumn(button, 3);
            grid.Children.Add(button);
        }
        return new Border { Background = Brushes.Transparent, Padding = new Thickness(0, 13, 0, 13), BorderBrush = DashKit.B(P.Line), BorderThickness = new Thickness(0, rule ? 1 : 0, 0, 0), Child = grid };
    }

    /// <summary>The button, then its yes, then how it's going.</summary>
    UIElement Act()
    {
        var chosen = S.Found.Where(f => S.Ticked.Contains(f.Spot.Id)).ToList();
        var size = FileChores.Size(chosen.Sum(f => f.Bytes));
        if (S.Phase == Phase.Cleaning) return k.Text(S.Now.Length > 0 ? $"Deleting: {S.Now}…" : "Deleting…", 15.5, P.Text, FontWeights.SemiBold);
        if (S.Phase == Phase.Looking) return k.Text("Checking again…", 15, P.Muted);
        if (chosen.Count == 0) return k.Text("Tick what you'd like to delete.", 15, P.Muted);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (S.Phase == Phase.Ready)
        {
            row.Children.Add(k.Button($"Free up {size}", () => { S.Phase = Phase.Asking; S.Changed?.Invoke(); }, DashKit.Pill.Accent, "\uE74D", 15));
            return row;
        }
        var stack = new StackPanel();
        bool bin = chosen.Any(f => f.Spot.Way == DiskCare.Way.Bin);
        stack.Children.Add(k.Text($"Delete {size} for good? {(bin ? "That includes everything in your Recycle Bin." : "It can't be put back, but apps make these again when they need them.")}", 15.5, P.Text, FontWeights.SemiBold, wrap: true));
        row.Margin = new Thickness(0, 12, 0, 0);
        row.Children.Add(k.Button("Delete", Clean, DashKit.Pill.Accent, "\uE74D"));
        var no = k.Button("Cancel", () => { S.Phase = Phase.Ready; S.Changed?.Invoke(); });
        no.Margin = new Thickness(10, 0, 0, 0);
        row.Children.Add(no);
        stack.Children.Add(row);
        return stack;
    }

    static void Show(string path, bool folder)
    {
        if (folder) Open(path); else ExplorerReveal.Show([path]);
    }

    static void Open(string what)
    {
        try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { Log.Error("Opening " + what, ex); }
    }
}
