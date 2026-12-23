using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Shiki.Core.Ai;

/// <summary>SVG path data as lines for the mouse to follow: curves become many short steps, and nothing leaves the canvas.</summary>
public static class SvgStrokes
{
    const int MostPaths = 200, MostPoints = 20000;

    public static List<List<(double X, double Y)>> Read(IReadOnlyList<string> paths, double left, double top, double right, double bottom)
    {
        if (paths.Count > MostPaths) throw new ArgumentException($"At most {MostPaths} paths at a time.");
        var strokes = new List<List<(double X, double Y)>>();
        foreach (var path in paths)
        {
            PathGeometry flat;
            try { flat = PathGeometry.CreateFromGeometry(Geometry.Parse(path)).GetFlattenedPathGeometry(0.2, ToleranceType.Absolute); }
            catch (Exception ex) when (ex is FormatException or InvalidOperationException or ArgumentException or OverflowException) { throw new ArgumentException($"\"{(path.Length > 60 ? path[..60] + "…" : path)}\" isn't a path that can be drawn: {ex.Message}"); }
            foreach (var figure in flat.Figures)
            {
                var points = new List<Point> { figure.StartPoint };
                foreach (var segment in figure.Segments)
                {
                    if (segment is LineSegment line) points.Add(line.Point);
                    else if (segment is PolyLineSegment lines) points.AddRange(lines.Points);
                }
                if (figure.IsClosed && points[^1] != points[0]) points.Add(points[0]);
                if (points.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y))) throw new ArgumentException("A path has a number that isn't one.");
                strokes.Add([.. points.Select(p => (Math.Clamp(p.X, left, right), Math.Clamp(p.Y, top, bottom)))]);
            }
        }
        if (strokes.Count == 0) throw new ArgumentException("There's nothing to draw in those paths.");
        if (strokes.Sum(s => s.Count) > MostPoints) throw new ArgumentException("That's too much detail at once: draw it in parts.");
        return strokes;
    }
}
