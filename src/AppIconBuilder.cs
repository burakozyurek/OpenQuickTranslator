using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;

namespace QuickTranslateTR
{
    /// <summary>
    /// Renders the QuickTranslate TR vector badge icon cleanly with no GDI handle leaks,
    /// and can write a multi-size Windows .ico file at build time.
    /// </summary>
    public static class AppIconBuilder
    {
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static Bitmap RenderBadgeBitmap(int size)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                float pad = Math.Max(1f, size * 0.05f);
                float diameter = size - (pad * 2f);
                float penWidth = Math.Max(1.5f, size * 0.07f);

                using (var bgBrush = new LinearGradientBrush(
                    new RectangleF(0, 0, size, size),
                    Color.FromArgb(36, 36, 56),
                    Color.FromArgb(24, 24, 37),
                    LinearGradientMode.ForwardDiagonal))
                using (var borderPen = new Pen(Color.FromArgb(137, 180, 250), penWidth))
                using (var font = new Font("Segoe UI", size * 0.39f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var textBrush = new SolidBrush(Color.White))
                {
                    g.FillEllipse(bgBrush, pad, pad, diameter, diameter);
                    g.DrawEllipse(borderPen, pad + penWidth * 0.3f, pad + penWidth * 0.3f, diameter - penWidth * 0.6f, diameter - penWidth * 0.6f);

                    var sf = new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center
                    };
                    g.DrawString("TR", font, textBrush, new RectangleF(0, size * 0.02f, size, size), sf);
                }
            }
            return bmp;
        }

        public static Icon CreateManagedIcon(int size)
        {
            using (var bmp = RenderBadgeBitmap(size))
            {
                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (var temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        /// <summary>
        /// Writes a standard PNG-compressed multi-resolution Windows .ico file (16, 32, 48, 64, 256 px).
        /// </summary>
        public static void WriteIcoFile(string outputPath)
        {
            int[] sizes = new[] { 16, 32, 48, 64, 256 };
            byte[][] pngPayloads = new byte[sizes.Length][];

            for (int i = 0; i < sizes.Length; i++)
            {
                using (var bmp = RenderBadgeBitmap(sizes[i]))
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    pngPayloads[i] = ms.ToArray();
                }
            }

            string dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using (var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs))
            {
                // ICONDIR header
                bw.Write((ushort)0);             // Reserved
                bw.Write((ushort)1);             // Type: 1 = ICO
                bw.Write((ushort)sizes.Length);  // Image count

                int offset = 6 + (16 * sizes.Length);
                for (int i = 0; i < sizes.Length; i++)
                {
                    int s = sizes[i];
                    byte dim = s >= 256 ? (byte)0 : (byte)s;
                    int len = pngPayloads[i].Length;

                    bw.Write(dim);               // Width
                    bw.Write(dim);               // Height
                    bw.Write((byte)0);           // Color palette
                    bw.Write((byte)0);           // Reserved
                    bw.Write((ushort)1);         // Color planes
                    bw.Write((ushort)32);        // Bits per pixel
                    bw.Write(len);               // Data size
                    bw.Write(offset);            // Data offset

                    offset += len;
                }

                for (int i = 0; i < sizes.Length; i++)
                {
                    bw.Write(pngPayloads[i]);
                }
            }
        }
    }
}
