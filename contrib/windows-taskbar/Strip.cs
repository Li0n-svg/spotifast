using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

/// The visible strip. A layered child of the taskbar: it follows auto-hide, full screen and z-order by
/// itself, and each frame replaces the last in one call, so nothing ever flickers.
sealed class Strip : NativeWindow
{
    readonly Media md;
    readonly Host host;
    Bitmap? dib;
    Rectangle rPrev, rPlay, rNext;
    int w, h, hot = -1, down = -1;
    float sc = 1;
    bool tracking;

    public Strip(Media m, Host hst) { md = m; host = hst; }

    public void Create(IntPtr bar) => CreateHandle(new CreateParams
    {
        Caption = "SpotifastTaskbarStrip",
        Style = 0x40000000 | 0x04000000,            // WS_CHILD | WS_CLIPSIBLINGS
        ExStyle = 0x00080000 | 0x08000000 | 0x80,   // WS_EX_LAYERED | NOACTIVATE | TOOLWINDOW
        Parent = bar, X = 0, Y = 0, Width = 1, Height = 1,
    });

    public void Place(int x, int y, int nw, int nh, float scale, bool moved)
    {
        if (moved)
        {
            w = nw; h = nh; sc = scale;
            Native.SetWindowPos(Handle, IntPtr.Zero, x, y, w, h, 0x10);
            Render();
            Native.ShowWindow(Handle, 8);
        }
        // Keep above the taskbar's own content, without moving, sizing or activating.
        else Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
    }

    int S(float v) => (int)Math.Round(v * sc);

    public void Render()
    {
        if (Handle == IntPtr.Zero || w <= 0) return;
        bool light;
        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            light = (k?.GetValue("SystemUsesLightTheme") as int? ?? 0) == 1;
        var fg = light ? Color.FromArgb(230, 0, 0, 0) : Color.White;
        var dim = light ? Color.FromArgb(160, 0, 0, 0) : Color.FromArgb(190, 255, 255, 255);
        if (dib == null || dib.Width != w || dib.Height != h)
        {
            dib?.Dispose();
            dib = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        }
        using (var g = Graphics.FromImage(dib))
        {
            g.Clear(Color.FromArgb(1, light ? Color.White : Color.Black)); // alpha 1 keeps it clickable
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (hot >= 0) Fill(g, new Rectangle(0, S(4), w - 1, h - S(8)), S(5), Color.FromArgb(light ? 90 : 18, 255, 255, 255));

            int c = Math.Min(S(34), h - S(8));
            var rc = new Rectangle(w < S(52) ? (w - c) / 2 : S(8), (h - c) / 2, c, c);
            using (var p = Round(rc, S(4)))
            {
                if (md.Cover != null)
                {
                    using var tb = new TextureBrush(md.Cover, WrapMode.TileFlipXY);
                    tb.ScaleTransform(c / 128f, c / 128f);
                    tb.TranslateTransform(rc.X, rc.Y, MatrixOrder.Append);
                    g.FillPath(tb, p);
                }
                else
                {
                    using var b = new SolidBrush(Color.FromArgb(40, fg));
                    g.FillPath(b, p);
                    Glyph(g, "", rc, 14, fg);
                }
            }

            int bs = S(32), left = rc.Right + S(8), right = w - S(4);
            rPrev = rPlay = rNext = Rectangle.Empty;
            if (md.Active && right - left >= bs)
            {
                int n = right - left >= bs * 3 ? 3 : 1, bx = right - bs * n, by = (h - bs) / 2;
                if (n == 3)
                {
                    rPrev = new Rectangle(bx, by, bs, bs);
                    rPlay = new Rectangle(bx + bs, by, bs, bs);
                    rNext = new Rectangle(bx + 2 * bs, by, bs, bs);
                }
                else rPlay = new Rectangle(bx, by, bs, bs);
                Button(g, rPrev, 1, "", 12, fg, light);
                Button(g, rPlay, 2, md.Playing ? "" : "", 14, fg, light);
                Button(g, rNext, 3, "", 12, fg, light);
                right = bx - S(4);
            }
            if (right - left >= S(40))
            {
                int half = S(17);
                Line(g, md.Active ? md.Title : "Spotifast", new Rectangle(left, h / 2 - half, right - left, half), 13, true, fg);
                Line(g, md.Active ? md.Artist : "Click to open", new Rectangle(left, h / 2, right - left, half), 12, false, dim);
            }
        }
        Push();
    }

    void Push()
    {
        var dc = Native.CreateCompatibleDC(IntPtr.Zero);
        var bmp = dib!.GetHbitmap(Color.FromArgb(0));
        var old = Native.SelectObject(dc, bmp);
        var size = new Native.SIZE { W = w, H = h };
        var at = new Native.POINT();
        var blend = new Native.BLEND { Alpha = 255, Format = 1 };
        Native.UpdateLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, ref size, dc, ref at, 0, ref blend, 2);
        Native.SelectObject(dc, old);
        Native.DeleteObject(bmp);
        Native.DeleteDC(dc);
    }

    static GraphicsPath Round(Rectangle r, int rad)
    {
        int d = rad * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void Fill(Graphics g, Rectangle r, int rad, Color c)
    {
        using var p = Round(r, rad);
        using var b = new SolidBrush(c);
        g.FillPath(b, p);
    }

    void Glyph(Graphics g, string s, Rectangle r, float px, Color c)
    {
        using var f = new Font("Segoe Fluent Icons", px * sc, GraphicsUnit.Pixel);
        using var b = new SolidBrush(c);
        using var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(s, f, b, r, sf);
    }

    void Button(Graphics g, Rectangle r, int id, string s, float px, Color fg, bool light)
    {
        if (r.IsEmpty) return;
        if (hot == id) Fill(g, r, S(4), Color.FromArgb(down == id ? 20 : 38, light ? Color.Black : Color.White));
        Glyph(g, s, r, px, fg);
    }

    void Line(Graphics g, string s, Rectangle r, float px, bool bold, Color c)
    {
        using var f = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", px * sc, GraphicsUnit.Pixel);
        using var b = new SolidBrush(c);
        using var sf = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center };
        // Hebrew or Arabic text reads right to left but still starts beside the cover.
        foreach (char ch in s)
        {
            if (ch >= 0x590 && ch <= 0x8FF)
            {
                sf.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
                sf.Alignment = StringAlignment.Far;
                break;
            }
            if (char.IsLetter(ch)) break;
        }
        g.DrawString(s, f, b, r, sf);
    }

    int Hit(int x, int y) => rPrev.Contains(x, y) ? 1 : rPlay.Contains(x, y) ? 2 : rNext.Contains(x, y) ? 3 : 0;

    protected override void WndProc(ref Message m)
    {
        long lp = (long)m.LParam;
        int lx = (short)(lp & 0xFFFF), ly = (short)((lp >> 16) & 0xFFFF);
        switch (m.Msg)
        {
            case 0x200: // mouse move
                if (!tracking)
                {
                    var t = new Native.TME { Size = Marshal.SizeOf<Native.TME>(), Flags = 2, Hwnd = Handle };
                    tracking = Native.TrackMouseEvent(ref t);
                }
                int over = Hit(lx, ly);
                if (over != hot) { hot = over; Render(); }
                break;
            case 0x2A3: // mouse leave
                tracking = false;
                hot = down = -1;
                Render();
                break;
            case 0x201: // left down, double click
            case 0x203:
                down = Hit(lx, ly);
                Render();
                return;
            case 0x202: // left up
                int was = down, now = Hit(lx, ly);
                down = -1;
                Render();
                if (was != now) return;
                if (now == 1) md.Previous();
                else if (now == 2) md.Toggle();
                else if (now == 3) md.Next();
                else Host.Open();
                return;
            case 0x205: // right up
                host.ShowMenu();
                return;
            case 0x21: // mouse activate: never take focus
                m.Result = (IntPtr)3;
                return;
        }
        base.WndProc(ref m);
    }
}
