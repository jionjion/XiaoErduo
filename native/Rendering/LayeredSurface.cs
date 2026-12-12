using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace XiaoErduo
{
    // A persistent top-down DIB is both the GDI+ drawing target and the
    // premultiplied BGRA source for Windows. No per-frame HBITMAP allocation.
    internal sealed class LayeredSurface : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapHeader
        {
            public uint Size;
            public int Width, Height;
            public ushort Planes, Bits;
            public uint Compression, ImageSize;
            public int XPels, YPels;
            public uint Used, Important;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct Blend
        {
            public byte Operation, Flags, Opacity, AlphaFormat;
        }

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapHeader header, uint mode, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr value);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dest, ref Point position, ref Size size,
            IntPtr source, ref Point origin, uint key, ref Blend blend, uint flags);

        private IntPtr dc, dib, old;
        private Bitmap bitmap;
        public Graphics Canvas { get; private set; }

        public LayeredSurface(int edge)
        {
            try
            {
                dc = CreateCompatibleDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) throw new Win32Exception();
                var header = new BitmapHeader {
                    Size = (uint)Marshal.SizeOf(typeof(BitmapHeader)), Width = edge,
                    Height = -edge, Planes = 1, Bits = 32
                };
                IntPtr bits;
                dib = CreateDIBSection(dc, ref header, 0, out bits, IntPtr.Zero, 0);
                if (dib == IntPtr.Zero || bits == IntPtr.Zero) throw new Win32Exception();
                old = SelectObject(dc, dib);
                if (old == IntPtr.Zero) throw new Win32Exception();
                bitmap = new Bitmap(edge, edge, edge * 4, PixelFormat.Format32bppPArgb, bits);
                Canvas = Graphics.FromImage(bitmap);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Present(IntPtr window, Point position)
        {
            Canvas.Flush(FlushIntention.Sync);
            var size = bitmap.Size;
            var origin = Point.Empty;
            var blend = new Blend { Opacity = 255, AlphaFormat = 1 };
            if (!UpdateLayeredWindow(window, IntPtr.Zero, ref position, ref size, dc, ref origin, 0, ref blend, 2))
                throw new Win32Exception();
        }

        public void Dispose()
        {
            Canvas?.Dispose();
            Canvas = null;
            bitmap?.Dispose();
            bitmap = null;
            if (old != IntPtr.Zero) SelectObject(dc, old);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            if (dc != IntPtr.Zero) DeleteDC(dc);
            old = dib = dc = IntPtr.Zero;
        }
    }
}
