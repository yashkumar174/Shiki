using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shiki.UI;

/// <summary>
/// The same cats drawn twice as fine, for the one place they're looked at up close: the swing at
/// the top of the screen. The outline comes from the everyday drawing (smoothed as it's doubled),
/// so every cat and everything it wears works; the face, the shading, the paws and the tail are
/// drawn at the finer size.
/// </summary>
public static class CatFine
{
    /// <summary>The cat down to its chest (the swing's edge hides the rest), in fine pixels.</summary>
    public const int Width = 40, Height = 34, PawWidth = 12, PawHeight = 9, TailWidth = 32, TailHeight = 25, TailFrames = 16;

    public enum Ear { None, Left, Right }

    static readonly Dictionary<string, BitmapSource> Cache = [];

    static BitmapSource Cached(string key, Func<BitmapSource> make) => Cache.TryGetValue(key, out var b) ? b : Cache[key] = make();

    public static BitmapSource Cat(CatSkin skin, CatPose pose, Ear twitch = Ear.None) => Cached($"{skin.Id}/{pose}/{twitch}", () =>
    {
        // Headphones get a finer drawing of their own, over the bare cat.
        bool headphones = skin.Id.EndsWith("+headphones");
        var bare = headphones ? CatSprites.Skins.FirstOrDefault(s => s.Id == skin.Id.Split('+')[0]) ?? skin : skin;
        var small = CatSprites.Plain(bare);
        // The small face goes; its place takes the fur (or the mask) beside it.
        void Clear(int row, int col, int from) => small[row][col] = small[row][from] is 'E' or 'W' or 'k' ? 'b' : small[row][from];
        foreach (int r in new[] { 7, 8 })
        {
            Clear(r, 4, 3);
            Clear(r, 5, 4);
            Clear(r, 15, 16);
            Clear(r, 14, 15);
        }
        small[9][3] = small[9][2];
        small[9][16] = small[9][17];
        foreach (var (r, c) in new[] { (9, 9), (9, 10), (10, 8), (10, 11), (11, 9), (11, 10) }) small[r][c] = small[r][c is 8 or 9 ? 7 : 12] is var near && near != 'k' ? near : 'b';
        // The tail hangs behind the swing instead.
        for (int r = 13; r < small.Length; r++) for (int c = 17; c < 20; c++) small[r][c] = '.';
        var g = Double(small).Take(Height).ToArray();
        Shade(g);
        if (twitch != Ear.None)
            for (int r = 0; r < 6; r++)
            {
                var row = new string(g[r]);
                g[r] = (twitch == Ear.Left ? row[1..12] + "." + row[12..] : row[..28] + "." + row[28..39]).ToCharArray();
            }
        Face(g, pose);
        if (headphones)
        {
            Put(g, 9, 3,
                "....kkkkkkkkkkkkkk....",
                "..kkDLLLLLLLLLDDDDkk..",
                ".kDDDDDDDDDDDDDDDDDDk.",
                "kDDkkkkkkkkkkkkkkkkDDk");
            Put(g, 0, 11, ".kkk.", "kDDDk", "kLDDk", "kLDDk", "kLDDk", "kLDDk", "kDDDk", "kDDDk", ".kkk.");
            Put(g, 35, 11, ".kkk.", "kDDDk", "kDDLk", "kDDLk", "kDDLk", "kDDLk", "kDDDk", "kDDDk", ".kkk.");
        }
        return Render(g, skin);
    });

    /// <summary>A front paw hooked over the swing's edge, toes and all.</summary>
    public static BitmapSource Paw(CatSkin skin) => Cached($"{skin.Id}/finepaw", () => Render(new[]
    {
        "..kkkkkkkk..",
        ".kffffffffk.",
        "kffffffffffk",
        "kffffffffffk",
        "kffkffffkffk",
        "kfskffffksfk",
        "ksskssssksk.",
        ".kkkkkkkkk..",
        "............",
    }.Select(r => r.ToCharArray()).ToArray(), skin));

    /// <summary>The tail hanging down behind the swing, one moment of its swish (0 to <see cref="TailFrames"/> - 1).</summary>
    public static BitmapSource Tail(CatSkin skin, int frame) => Cached($"{skin.Id}/finetail/{frame}", () =>
    {
        var g = Enumerable.Range(0, TailHeight).Select(_ => new string('.', TailWidth).ToCharArray()).ToArray();
        double swing = Math.Sin(frame * 2 * Math.PI / TailFrames);
        // A curve from the root down: it swings more towards the tip, and the tip curls up the way it goes.
        var line = new List<(double X, double Y)>();
        double x = TailWidth / 2.0, y = -1, angle = 0;
        for (int i = 0; i < 22; i++)
        {
            line.Add((x, y));
            angle = swing * (0.12 + i * 0.03) + (i > 12 ? (i - 12) * 0.16 * (swing >= 0 ? 1 : -1) * Math.Min(1, Math.Abs(swing) * 1.6 + 0.25) : 0);
            x += Math.Sin(angle);
            y += Math.Cos(angle);
        }
        void Dab(double radius, char ink, double dx = 0)
        {
            foreach (var (cx, cy) in line)
                for (int r = 0; r < TailHeight; r++)
                    for (int c = 0; c < TailWidth; c++)
                        if ((c - cx - dx) * (c - cx - dx) + (r - cy) * (r - cy) <= radius * radius) g[r][c] = ink;
        }
        Dab(3.4, 'k');
        Dab(2.3, 'q');
        Dab(1.5, 'p', -0.6);
        return Render(g, skin);
    });

    /// <summary>Every pixel becomes four, and corners are rounded where two edges meet (Scale2x).</summary>
    static char[][] Double(char[][] g)
    {
        int h = g.Length, w = g[0].Length;
        char At(int y, int x) => y >= 0 && y < h && x >= 0 && x < w ? g[y][x] : '.';
        var o = Enumerable.Range(0, h * 2).Select(_ => new char[w * 2]).ToArray();
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                char p = g[y][x], up = At(y - 1, x), right = At(y, x + 1), left = At(y, x - 1), down = At(y + 1, x);
                o[2 * y][2 * x] = left == up && left != down && up != right ? up : p;
                o[2 * y][2 * x + 1] = up == right && up != left && right != down ? right : p;
                o[2 * y + 1][2 * x] = down == left && down != right && left != up ? left : p;
                o[2 * y + 1][2 * x + 1] = right == down && right != up && down != left ? down : p;
            }
        return o;
    }

    /// <summary>Soft shade along the right side and under the chin, so it's round, not flat.</summary>
    static void Shade(char[][] g)
    {
        int h = g.Length, w = g[0].Length;
        var o = g.Select(r => r.ToArray()).ToArray();
        for (int y = 8; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (o[y][x] is not ('b' or 'w' or 'p')) continue;
                bool edge = false;
                for (int d = 1; d <= 2 && !edge; d++)
                    edge = x + d < w && o[y][x + d] == 'k' || y is > 20 and < 27 && y + d < h && o[y + d][x] == 'k';
                if (edge) g[y][x] = o[y][x] == 'p' ? 'q' : 's';
            }
        // The chin's shadow on the chest.
        for (int x = 11; x < 29; x++) for (int y = 27; y < 29; y++) if (g[y][x] is 'b' or 'w' && (y == 27 || x is > 13 and < 26)) g[y][x] = 's';
    }

    static void Put(char[][] g, int x, int y, params string[] art)
    {
        for (int r = 0; r < art.Length; r++)
            for (int c = 0; c < art[r].Length; c++)
                if (art[r][c] != '.' && y + r < g.Length) g[y + r][x + c] = art[r][c];
    }

    static void Face(char[][] g, CatPose pose)
    {
        // Blush, nose, and the mouth's little w.
        foreach (int x in new[] { 5, 32 }) Put(g, x, 20, "eee", "eee");
        Put(g, 18, 19, "PPPP", ".PP.");
        bool open = pose is CatPose.Happy or CatPose.Talk or CatPose.Pop or CatPose.Yawn;
        if (pose is CatPose.Grumpy or CatPose.GrumpyFlick) Put(g, 17, 22, ".kkkk.", "k....k");
        else if (pose == CatPose.Startled) Put(g, 18, 22, ".kk.", "kmmk", "kmmk", ".kk.");
        else if (open) Put(g, 15, 21, "k...kk...k", ".kkkkkkkk.", "..kmmmmk..", "..kmMMmk..", "...kkkk...");
        else Put(g, 15, 21, "k...kk...k", ".kkk..kkk.");

        int look = pose is CatPose.LookLeft or CatPose.TapLeft or CatPose.PointLeft ? -2 : pose is CatPose.LookRight or CatPose.TapRight or CatPose.PointRight ? 2 : 0;
        foreach (int x in new[] { 7, 28 })
            switch (pose)
            {
                // Shut, resting: a soft curve down.
                case CatPose.Blink or CatPose.Yawn:
                    Put(g, x, 16, "k...k", "kkkkk", ".kkk.");
                    break;
                // Shut, glad: arches.
                case CatPose.Happy or CatPose.Purr:
                    Put(g, x, 14, ".kkk.", "kkkkk", "k...k");
                    break;
                case CatPose.Grumpy or CatPose.GrumpyFlick:
                    Put(g, x, 14, "kkkkk", "EhhEE", "EEEEE", ".EEE.");
                    break;
                case CatPose.StrainLeft or CatPose.StrainRight:
                    Put(g, x, 14, x < 20 ? ["kk...", "..kk.", "...kk", "..kk.", "kk..."] : ["...kk", ".kk..", "kk...", ".kk..", "...kk"]);
                    break;
                // All ears: big round eyes.
                case CatPose.Listen or CatPose.Startled:
                    Put(g, x - 1, 11, "..EEE..", ".EEEEE.", "EhhEEEE", "EhhEEEE", "EEEEEEE", "EEEEWhE", ".EWWWE.", "..EEE..");
                    break;
                default:
                    Put(g, x + look, 13, ".EEE.", "EhhEE", "EhhEE", "EEEEE", "EEEWE", ".EWE.");
                    break;
            }
    }

    static BitmapSource Render(char[][] grid, CatSkin skin)
    {
        var palette = new Dictionary<char, Color>(skin.Palette) { ['h'] = Color.FromRgb(0xFF, 0xFF, 0xFF) };
        static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        palette['q'] = Mix(palette['p'], palette['k'], 0.2);
        // The light at the bottom of the eye: the iris, or a glint where the eyes are plain dark.
        if (palette['W'] == palette['E']) palette['W'] = Mix(palette['E'], palette['p'], 0.45);
        // A shade that's nearly the fur itself wouldn't show at this size.
        palette['s'] = Mix(palette['s'], palette['k'], 0.05);
        return CatSprites.Render(grid, palette);
    }
}
