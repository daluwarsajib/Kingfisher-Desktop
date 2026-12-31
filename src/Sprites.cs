using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;

namespace Kingfisher
{
    /// <summary>Scales, mirrors and caches frames from the 9-column sprite sheet.</summary>
    internal sealed class Sprites : IDisposable
    {
        // Layout units: a frame is 128 units square, whatever resolution the artwork is drawn at.
        public const int Cell = 128, FootX = 64, FootY = 122, HangY = 35;
        const int Art = 172; // pixels per frame in sprites.png
        readonly Bitmap sheet;
        readonly Dictionary<(int Frame, bool Flip, int Side), IntPtr> cache = new();

        public static int Side(double scale) => (int)Math.Round(Cell * scale);

        public Sprites()
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("sprites.png");
            using var png = new Bitmap(stream);
            sheet = png.Clone(new Rectangle(0, 0, png.Width, png.Height), PixelFormat.Format32bppPArgb);
        }

        /// <summary>Shared by all birds; screens with different scaling each get their own size.</summary>
        public IntPtr Get(int frame, bool flip, int side)
        {
            if (cache.TryGetValue((frame, flip, side), out var handle)) return handle;
            using var cell = sheet.Clone(new Rectangle(frame % 9 * Art, frame / 9 * Art, Art, Art), PixelFormat.Format32bppPArgb);
            if (flip) cell.RotateFlip(RotateFlipType.RotateNoneFlipX);
            using var scaled = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(scaled))
            using (var wrap = new ImageAttributes())
            {
                wrap.SetWrapMode(WrapMode.TileFlipXY);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(cell, new Rectangle(0, 0, side, side), 0, 0, Art, Art, GraphicsUnit.Pixel, wrap);
            }
            return cache[(frame, flip, side)] = scaled.GetHbitmap(Color.FromArgb(0));
        }

        public void Clear()
        {
            foreach (var h in cache.Values) Native.DeleteObject(h);
            cache.Clear();
        }

        public void Dispose() { Clear(); sheet.Dispose(); }
    }
}
