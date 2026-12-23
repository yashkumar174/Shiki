using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Shiki.Core;

namespace Shiki.Shell;

/// <summary>A picture of part of the screen, for the snip, the paw, the colour picker and page captures.</summary>
public static class ScreenPicture
{
    /// <summary>A screen area in physical pixels. Null if Windows won't allow it.</summary>
    public static BitmapSource? Capture(Int32Rect px)
    {
        if (px.Width <= 0 || px.Height <= 0) return null;
        try
        {
            using var bitmap = new System.Drawing.Bitmap(px.Width, px.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = System.Drawing.Graphics.FromImage(bitmap))
                g.CopyFromScreen(px.X, px.Y, 0, 0, bitmap.Size);
            var hbitmap = bitmap.GetHbitmap();
            try
            {
                var source = Imaging.CreateBitmapSourceFromHBitmap(hbitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally
            {
                DeleteObject(hbitmap);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Taking a picture of the screen failed", ex);
            return null;
        }
    }

    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
}
