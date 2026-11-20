// SPDX-License-Identifier: GPL-2.0-or-later
// The Recorder's look: the Works Spine style (Segoe UI and Cascadia Mono, which Windows ships; the web font packages the Electron apps bundle
// are not used here), drawn from the theme tokens and the app colour chosen in Settings (Theme.cs, the same colours as VoxWorks). Palette holds
// the colours in use; Palette.Apply changes them, and every window repaints from it. The app icon is not themed. C# 5 for Windows' own compiler.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

static class Palette {
  // Accent is the app colour (--app) and OnAccent the text on it (--on-app); Band is the top bar's colour, which the title bar takes too.
  public static Color Bg, Surface, Card, Field, Rule, Edge, Fg, Soft, Muted, Dim, Faint, Track, Accent, AccentInk, AccentLift, OnAccent, Red, OnRed, Green, Amber, Band;
  public static ThemeDef Theme;
  public static string AccentSpec = "theme";
  public static bool Dark = false;

  // Windows (and anything that caches a colour) listen to this to restyle themselves.
  public static event Action Changed;

  static Palette() { Apply(Theming.DefaultThemeId, "theme"); }

  public static Color Hex(string hex) {
    hex = hex.TrimStart('#');
    return Color.FromArgb(Convert.ToInt32(hex.Substring(0, 2), 16), Convert.ToInt32(hex.Substring(2, 2), 16), Convert.ToInt32(hex.Substring(4, 2), 16));
  }

  public static Color Alpha(Color c, double a) { return Color.FromArgb((int)Math.Round(a * 255), c); }
  public static Color Over(Color under, Color over, double a) {
    return Color.FromArgb((int)(under.R + (over.R - under.R) * a), (int)(under.G + (over.G - under.G) * a), (int)(under.B + (over.B - under.B) * a));
  }
  static Color Rgb(int[] c) { return Color.FromArgb(c[0], c[1], c[2]); }

  // A status line keeps which colour it is (not the colour), so it follows the theme when the theme changes.
  public enum Tone { Muted, Soft, Fg, Accent, Red, Amber }
  public static Tone ToneOf(Color c) { return c == Red ? Tone.Red : c == Amber ? Tone.Amber : c == Accent ? Tone.Accent : c == Soft ? Tone.Soft : c == Fg ? Tone.Fg : Tone.Muted; }
  public static Color OfTone(Tone t) { switch (t) { case Tone.Red: return Red; case Tone.Amber: return Amber; case Tone.Accent: return AccentInk; case Tone.Soft: return Soft; case Tone.Fg: return Fg; default: return Muted; } }

  // The text colour that reads on a given fill (the contrast rule for --on-app).
  public static Color TextOn(Color fill) { return Hex(Theming.OnAccent(new int[] { fill.R, fill.G, fill.B })); }

  // Sets the theme and the app colour ("theme" is CapWorks blue, or a hue, "white" or "black") and tells the windows.
  public static void Apply(string themeId, string accent) {
    var t = Theming.Find(themeId);
    Theme = t; Dark = t.Dark; AccentSpec = Theming.NormalizeAccent(accent);
    Bg = Hex(t.Bg); Surface = Hex(t.Surface); Card = Hex(t.Card); Field = Hex(t.Field); Rule = Hex(t.Rule);
    Fg = Hex(t.Fg); Muted = Hex(t.Muted); Dim = Hex(t.Dim); Faint = Hex(t.Faint);
    Green = Hex(t.On); Red = Hex(t.Off); Amber = Hex(t.Warn);
    var alphas = Theming.SoftAlphas(t);
    Edge = Over(Bg, Fg, alphas[2]);                 // the --outline over the background
    Track = Rule;
    Soft = Over(Muted, Fg, 0.5);
    var rgb = Theming.AccentRgb(t, AccentSpec);
    Accent = Rgb(rgb); AccentLift = Rgb(Theming.Lift(t, rgb)); OnAccent = Hex(Theming.OnAccent(rgb));
    OnRed = TextOn(Red);
    Band = Surface;
    // The app colour as TEXT or a thin line: itself unless it can't be read on the panels (the white accent on Light), then the text colour.
    var onSurface = new int[] { Surface.R, Surface.G, Surface.B }; var onBand = new int[] { Band.R, Band.G, Band.B };
    AccentInk = Theming.Contrast(rgb, onSurface) >= 3.0 && Theming.Contrast(rgb, onBand) >= 3.0 ? Accent : Fg;
    var h = Changed; if (h != null) h();
  }

  // The title bar of a window in the theme (Windows 10 1809+ for the dark flag, Windows 11 for the colours).
  public static void StyleTitleBar(IntPtr handle) {
    int dark = Dark ? 1 : 0, caption = Colorref(Band), text = Colorref(Fg);
    Native.DwmSetWindowAttribute(handle, 20, ref dark, 4);
    Native.DwmSetWindowAttribute(handle, 35, ref caption, 4);
    Native.DwmSetWindowAttribute(handle, 36, ref text, 4);
  }

  static int Colorref(Color c) { return (c.B << 16) | (c.G << 8) | c.R; }   // 0x00BBGGRR
}

static class Fonts {
  static readonly HashSet<string> installed = Installed();
  static readonly Dictionary<string, Font> cache = new Dictionary<string, Font>();

  static HashSet<string> Installed() {
    var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    using (var fc = new InstalledFontCollection()) foreach (var f in fc.Families) set.Add(f.Name);
    return set;
  }

  static string Pick(params string[] names) { foreach (var n in names) if (installed.Contains(n)) return n; return "Segoe UI"; }

  // The spec's stacks, with the fallbacks Windows has: Segoe UI for text (600 is Semibold, 700 Bold, 800 Black), Cascadia Mono then Consolas for numbers.
  public static readonly string Ui = Pick("Segoe UI"), UiBold = Pick("Segoe UI Semibold", "Segoe UI"), Brand = Pick("Segoe UI Black", "Segoe UI"),
    Mono = Pick("Cascadia Mono", "Consolas");

  // Sizes are in pixels, already scaled by the caller.
  public static Font Get(string family, float px) { return Get(family, px, FontStyle.Regular); }

  public static Font Get(string family, float px, FontStyle style) {
    string key = family + "|" + px.ToString("0.0") + "|" + (int)style;
    lock (cache) {
      Font f;
      if (!cache.TryGetValue(key, out f)) { f = new Font(family, px, style, GraphicsUnit.Pixel); cache[key] = f; }
      return f;
    }
  }
}

// The small line pictures of the buttons, drawn in one colour (no image files).
static class Glyphs {
  public static void Draw(Graphics g, string name, RectangleF r, Color c) {
    var old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
    float u = Math.Min(r.Width, r.Height); float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
    using (var p = new Pen(c, Math.Max(1.3f, u / 11f)) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) {
      if (name == "folder") {
        float w = u * 0.86f, h = u * 0.64f, x = cx - w / 2, y = cy - h / 2 + u * 0.04f, tab = u * 0.3f;
        g.DrawLines(p, new[] { new PointF(x, y + h), new PointF(x, y), new PointF(x + tab, y), new PointF(x + tab + u * 0.1f, y + u * 0.12f), new PointF(x + w, y + u * 0.12f), new PointF(x + w, y + h), new PointF(x, y + h) });
      } else if (name == "refresh") {
        float d = u * 0.62f;
        g.DrawArc(p, cx - d / 2, cy - d / 2, d, d, -60, 290);
        float ax = cx + (float)Math.Cos(-60 * Math.PI / 180) * d / 2, ay = cy + (float)Math.Sin(-60 * Math.PI / 180) * d / 2;
        g.DrawLines(p, new[] { new PointF(ax + u * 0.2f, ay - u * 0.03f), new PointF(ax + u * 0.03f, ay - u * 0.03f), new PointF(ax + u * 0.03f, ay + u * 0.2f) });
      } else if (name == "gear") {
        float ro = u * 0.30f;
        g.DrawEllipse(p, cx - ro, cy - ro, ro * 2, ro * 2);
        float ri = u * 0.11f; g.DrawEllipse(p, cx - ri, cy - ri, ri * 2, ri * 2);
        for (int i = 0; i < 8; i++) {
          double a = i * Math.PI / 4;
          g.DrawLine(p, cx + (float)Math.Cos(a) * ro, cy + (float)Math.Sin(a) * ro, cx + (float)Math.Cos(a) * u * 0.43f, cy + (float)Math.Sin(a) * u * 0.43f);
        }
      } else if (name == "search") {
        float d = u * 0.5f;
        g.DrawEllipse(p, cx - d / 2 - u * 0.06f, cy - d / 2 - u * 0.06f, d, d);
        g.DrawLine(p, cx + d / 2 - u * 0.02f, cy + d / 2 - u * 0.02f, cx + u * 0.42f, cy + u * 0.42f);
      }
    }
    g.SmoothingMode = old;
  }
}

// A flat button in the Spine style, 5 px radius, 12.5 px 600. Primary is filled with the app colour, Danger is filled red (Stop: the recording red),
// Ghost has a 1 px rule border, Tool is borderless until the pointer is over it (the toolbar's), Search is the top bar's "Search commands" with its key cap.
// Behind says what colour is behind it (a function, so it follows the theme).
class PillButton : Control {
  public enum Kind { Primary, Danger, Ghost, Tool, Search }
  public Kind Look = Kind.Primary;
  public float Scale = 1f;
  public string Glyph;          // "folder", "refresh", "gear", "search" or null: drawn before the text
  public string Cap;            // a key cap drawn at the right end ("Ctrl K")
  public Func<Color> Behind;
  bool hover;

  public PillButton() {
    SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    Cursor = Cursors.Hand;
    TabStop = true;
    Palette.Changed += Restyle;
  }

  protected override void Dispose(bool disposing) { if (disposing) Palette.Changed -= Restyle; base.Dispose(disposing); }
  void Restyle() { try { if (IsHandleCreated && !IsDisposed) BeginInvoke((MethodInvoker)delegate { Invalidate(); }); } catch (Exception) { } }

  public override string Text { get { return base.Text; } set { base.Text = value; Invalidate(); } }
  public void Press() { if (Enabled) OnClick(EventArgs.Empty); }

  protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
  protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
  protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
  protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
  protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
  protected override bool IsInputKey(Keys k) { return k == Keys.Enter || k == Keys.Space || base.IsInputKey(k); }
  protected override void OnKeyDown(KeyEventArgs e) {
    if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Press(); e.Handled = true; }
    base.OnKeyDown(e);
  }

  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics;
    g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
    g.Clear(Behind != null ? Behind() : Palette.Bg);
    var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
    // a hover lifts a filled button toward white on dark themes and toward black on light ones (--lift)
    Color toward = Palette.Dark ? Color.White : Color.Black;
    Color fill, line, text;
    if (!Enabled) { fill = Look == Kind.Primary || Look == Kind.Danger ? Palette.Card : Color.Transparent; line = Look == Kind.Tool ? Color.Transparent : Palette.Rule; text = Palette.Dim; }
    else if (Look == Kind.Primary) { fill = hover ? Palette.Over(Palette.Accent, toward, 0.18) : Palette.Accent; line = fill; text = Palette.OnAccent; }
    else if (Look == Kind.Danger) { fill = hover ? Palette.Over(Palette.Red, toward, 0.15) : Palette.Red; line = fill; text = Palette.OnRed; }
    else if (Look == Kind.Tool) { fill = hover ? Palette.Over(Palette.Card, Palette.Fg, 0.08) : Color.Transparent; line = Color.Transparent; text = Palette.Fg; }
    else if (Look == Kind.Search) { fill = Palette.Field; line = hover ? Palette.Accent : Palette.Rule; text = Palette.Dim; }
    else { fill = hover ? Palette.Over(Palette.Surface, Palette.Fg, 0.06) : Color.Transparent; line = Palette.Rule; text = Palette.Fg; }
    float rad = 5 * Scale;
    using (var path = Round(r, rad)) {
      if (fill != Color.Transparent) using (var b = new SolidBrush(fill)) g.FillPath(b, path);
      if (line != Color.Transparent) using (var p = new Pen(line, 1f)) g.DrawPath(p, path);
    }
    if (Focused && Enabled) using (var p = new Pen(Palette.Accent, 2f)) using (var path = Round(new RectangleF(1, 1, Width - 3, Height - 3), rad)) g.DrawPath(p, path);
    var font = Fonts.Get(Fonts.UiBold, 12.5f * Scale);
    float x = 10 * Scale;
    if (Glyph != null) { Glyphs.Draw(g, Glyph, new RectangleF(x - 1, (Height - 16 * Scale) / 2, 16 * Scale, 16 * Scale), text); x += 22 * Scale; }
    float right = Width - 8 * Scale;
    if (Cap != null) {
      var cf = Fonts.Get(Fonts.Mono, 10.5f * Scale);
      float cw = g.MeasureString(Cap, cf).Width - 4 * Scale + 10 * Scale, ch = 18 * Scale;
      var capR = new RectangleF(Width - 8 * Scale - cw, (Height - ch) / 2, cw, ch);
      using (var p = new Pen(Palette.Rule)) using (var path = Round(capR, 3 * Scale)) { using (var b = new SolidBrush(Palette.Card)) g.FillPath(b, path); g.DrawPath(p, path); }
      using (var b = new SolidBrush(Palette.Muted)) using (var f = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }) g.DrawString(Cap, cf, b, capR, f);
      right = capR.X - 6 * Scale;
    }
    bool left = Look == Kind.Search || Glyph != null;
    using (var b = new SolidBrush(text))
    using (var f = new StringFormat { Alignment = left ? StringAlignment.Near : StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter }) {
      float tx = left ? x : 0, tw = left ? right - x : Width;
      g.DrawString(Text, font, b, new RectangleF(tx, 0, Math.Max(1, tw), Height + 1), f);
    }
  }

  public static GraphicsPath Round(RectangleF r, float radius) {
    var p = new GraphicsPath(); float d = Math.Max(1, radius * 2);
    p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
    p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
    p.CloseFigure();
    return p;
  }
}
