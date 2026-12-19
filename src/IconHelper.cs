using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PrePlay
{
    public static class IconHelper
    {
        private static readonly Dictionary<string, ImageSource> _iconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        private static ImageSource _defaultAppIcon;

        public static ImageSource GetAppIcon(string exePath)
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
                return GetDefaultAppIcon();

            ImageSource cached;
            if (_iconCache.TryGetValue(exePath, out cached))
                return cached;

            try
            {
                using (Icon icon = Icon.ExtractAssociatedIcon(exePath))
                {
                    if (icon != null)
                    {
                        ImageSource src = ConvertIconToImageSource(icon);
                        if (src != null)
                        {
                            _iconCache[exePath] = src;
                            return src;
                        }
                    }
                }
            }
            catch
            {
                // Fallback to default icon
            }

            ImageSource def = GetDefaultAppIcon();
            _iconCache[exePath] = def;
            return def;
        }

        private static ImageSource GetDefaultAppIcon()
        {
            if (_defaultAppIcon != null)
                return _defaultAppIcon;

            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.Transparent);
                using (GraphicsPath path = CreateRoundedRect(new Rectangle(2, 2, 28, 28), 7))
                using (SolidBrush bg = new SolidBrush(System.Drawing.Color.FromArgb(42, 48, 66)))
                {
                    g.FillPath(bg, path);
                }
                using (SolidBrush dot = new SolidBrush(System.Drawing.Color.FromArgb(148, 163, 184)))
                {
                    g.FillRectangle(dot, 9, 10, 14, 12);
                }
                using (SolidBrush topBar = new SolidBrush(System.Drawing.Color.FromArgb(99, 102, 241)))
                {
                    g.FillRectangle(topBar, 9, 10, 14, 3);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    ImageSource src = Imaging.CreateBitmapSourceFromHIcon(
                        hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    _defaultAppIcon = src;
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }

            return _defaultAppIcon;
        }

        public static Icon CreateTrayIcon(bool gameModeActive)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.Transparent);

                System.Drawing.Color c1 = gameModeActive
                    ? System.Drawing.Color.FromArgb(16, 185, 129)   // Emerald
                    : System.Drawing.Color.FromArgb(99, 102, 241);  // Indigo
                System.Drawing.Color c2 = gameModeActive
                    ? System.Drawing.Color.FromArgb(5, 150, 105)
                    : System.Drawing.Color.FromArgb(139, 92, 246);  // Violet

                using (GraphicsPath bgPath = CreateRoundedRect(new Rectangle(1, 1, 30, 30), 8))
                using (System.Drawing.Drawing2D.LinearGradientBrush brush = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, 32, 32), c1, c2, 45f))
                {
                    g.FillPath(brush, bgPath);
                }

                // Draw crisp lightning / boost bolt in white
                PointF[] bolt = new PointF[]
                {
                    new PointF(18.5f, 5.5f),
                    new PointF(9.5f, 17.5f),
                    new PointF(15.5f, 17.5f),
                    new PointF(13.5f, 26.5f),
                    new PointF(22.5f, 14.5f),
                    new PointF(16.5f, 14.5f)
                };
                using (SolidBrush white = new SolidBrush(System.Drawing.Color.White))
                {
                    g.FillPolygon(white, bolt);
                }

                // Small active status indicator dot
                if (gameModeActive)
                {
                    using (SolidBrush ring = new SolidBrush(System.Drawing.Color.FromArgb(15, 17, 23)))
                    using (SolidBrush dot = new SolidBrush(System.Drawing.Color.FromArgb(167, 243, 208)))
                    {
                        g.FillEllipse(ring, 21, 21, 10, 10);
                        g.FillEllipse(dot, 23, 23, 6, 6);
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }

        public static ImageSource CreateWindowIcon(bool gameModeActive)
        {
            using (Icon ic = CreateTrayIcon(gameModeActive))
            {
                return ConvertIconToImageSource(ic);
            }
        }

        private static ImageSource ConvertIconToImageSource(Icon icon)
        {
            if (icon == null) return null;
            ImageSource src = Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }

        private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
