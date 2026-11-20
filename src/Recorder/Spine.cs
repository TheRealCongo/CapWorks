// SPDX-License-Identifier: GPL-2.0-or-later
// The two custom controls of the Spine frame: the spine itself (the app colour down the left edge: the icon, the vertical name, the switcher of the
// six Works apps, the utilities) and the Ctrl K command list. Painted from Palette (Look.cs). C# 5.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// The spine: 64 px wide, in the app colour. From the top: the app icon, "CapWorks" set vertically, then (from the bottom) the utilities and above
// them the switcher, one 32x26 button per Works app in that app's colour. The current app has a 2 px outline; an app that can't be opened from here is dimmed.
class SpineBar : Control {
  public float Scale = 1f;
  public Image Icon;
  public string Title = "CapWorks";
  public Func<string, bool> Available;                       // can the switcher open this app (by id)? null = all
  public event Action<string> SwitchClicked;                 // an app's id
  public event Action<string> UtilityClicked;                // "settings" or "folder"
  public static readonly string[] UtilityKeys = { "settings", "folder" };
  public static readonly string[] UtilityTips = { "Settings", "Open recordings folder" };
  static readonly string[] UtilityGlyphs = { "gear", "folder" };

  readonly ToolTip tip = new ToolTip();
  string hot, shownTip;                                       // "app:<id>" or "util:<key>" under the pointer

  public SpineBar() {
    SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    Palette.Changed += Restyle;
  }

  protected override void Dispose(bool disposing) { if (disposing) { Palette.Changed -= Restyle; tip.Dispose(); } base.Dispose(disposing); }
  void Restyle() { try { if (IsHandleCreated && !IsDisposed) BeginInvoke((MethodInvoker)delegate { Invalidate(); }); } catch (Exception) { } }

  float P(float v) { return v * Scale; }

  RectangleF SwitchRect(int i) {
    float bottom = Height - P(10) - UtilityKeys.Length * P(30) - (UtilityKeys.Length - 1) * P(4) - P(12);   // where the switcher ends: above the divider
    float total = Works.Apps.Length * P(26) + (Works.Apps.Length - 1) * P(5);
    return new RectangleF(P(16), bottom - total + i * P(31), P(32), P(26));
  }

  RectangleF UtilityRect(int i) { return new RectangleF(P(16), Height - P(10) - (UtilityKeys.Length - i) * P(30) - (UtilityKeys.Length - 1 - i) * P(4), P(32), P(30)); }

  bool IsAvailable(string id) { return id == Works.SelfId || Available == null || Available(id); }

  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics;
    g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
    g.Clear(Palette.Accent);
    // the icon, on a soft tile so it reads on any app colour
    var tile = new RectangleF(P(12), P(12), P(40), P(40));
    using (var path = PillButton.Round(tile, P(8))) using (var b = new SolidBrush(Palette.Alpha(Palette.OnAccent, 0.14))) g.FillPath(b, path);
    if (Icon != null) g.DrawImage(Icon, tile.X + P(4), tile.Y + P(4), tile.Width - P(8), tile.Height - P(8));
    // the name, set vertically (reads bottom to top), 800 weight
    var font = Fonts.Get(Fonts.Brand, P(27), Fonts.Brand == "Segoe UI" ? FontStyle.Bold : FontStyle.Regular);
    var size = g.MeasureString(Title, font, 1000, StringFormat.GenericTypographic);
    var state = g.Save();
    g.TranslateTransform(P(32) - size.Height / 2, P(66) + size.Width);
    g.RotateTransform(-90);
    using (var b = new SolidBrush(Palette.OnAccent)) g.DrawString(Title, font, b, 0, 0, StringFormat.GenericTypographic);
    g.Restore(state);
    // the switcher
    var cf = Fonts.Get(Fonts.UiBold, P(11.5f));
    for (int i = 0; i < Works.Apps.Length; i++) {
      var a = Works.Apps[i]; var r = SwitchRect(i);
      Color col = Palette.Hex(a.Colour);
      bool can = IsAvailable(a.Id), self = a.Id == Works.SelfId, over = hot == "app:" + a.Id;
      Color fill = can ? (over && !self ? Palette.Over(col, Color.White, 0.18) : col) : Palette.Over(Palette.Accent, col, 0.40);
      using (var path = PillButton.Round(r, P(5))) {
        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
        if (self) using (var p = new Pen(Palette.OnAccent, Math.Max(2f, P(2)))) using (var inner = PillButton.Round(new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), P(4))) g.DrawPath(p, inner);
      }
      Color tc = Palette.TextOn(col);
      using (var b = new SolidBrush(can ? tc : Palette.Alpha(tc, 0.55)))
      using (var f = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
        g.DrawString(a.Code, cf, b, r, f);
    }
    // a divider and the utilities
    var first = UtilityRect(0);
    using (var p = new Pen(Palette.Alpha(Palette.OnAccent, 0.35))) g.DrawLine(p, P(12), first.Y - P(8), Width - P(12), first.Y - P(8));
    for (int i = 0; i < UtilityKeys.Length; i++) {
      var r = UtilityRect(i);
      if (hot == "util:" + UtilityKeys[i]) using (var path = PillButton.Round(r, P(5))) using (var b = new SolidBrush(Palette.Alpha(Palette.OnAccent, 0.18))) g.FillPath(b, path);
      Glyphs.Draw(g, UtilityGlyphs[i], new RectangleF(r.X + P(5), r.Y + P(4), P(22), P(22)), Palette.OnAccent);
    }
  }

  string HitKey(Point pt) {
    for (int i = 0; i < Works.Apps.Length; i++) if (SwitchRect(i).Contains(pt)) return "app:" + Works.Apps[i].Id;
    for (int i = 0; i < UtilityKeys.Length; i++) if (UtilityRect(i).Contains(pt)) return "util:" + UtilityKeys[i];
    return null;
  }

  // What the tooltip of a button says: an app's name, or the utility's.
  public string TipOf(string key) {
    if (key == null) return "";
    if (key.StartsWith("app:")) { var a = Works.Find(key.Substring(4)); return a == null ? "" : a.Name; }
    int i = Array.IndexOf(UtilityKeys, key.Substring(5));
    return i < 0 ? "" : UtilityTips[i];
  }

  protected override void OnMouseMove(MouseEventArgs e) {
    base.OnMouseMove(e);
    string k = HitKey(e.Location);
    if (k == hot) return;
    hot = k; Cursor = k != null ? Cursors.Hand : Cursors.Default; Invalidate();
    if (k != null && k != shownTip) { tip.SetToolTip(this, TipOf(k)); shownTip = k; }
    else if (k == null) { tip.SetToolTip(this, ""); shownTip = null; }
  }

  protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = null; Invalidate(); }

  protected override void OnMouseClick(MouseEventArgs e) {
    base.OnMouseClick(e);
    if (e.Button != MouseButtons.Left) return;
    string k = HitKey(e.Location);
    if (k == null) return;
    if (k.StartsWith("app:")) PressSwitch(k.Substring(4)); else PressUtility(k.Substring(5));
  }

  // The same as clicking: the tests use these.
  public void PressSwitch(string id) { var h = SwitchClicked; if (h != null && id != Works.SelfId) h(id); }
  public void PressUtility(string key) { var h = UtilityClicked; if (h != null) h(key); }
  public bool IsDimmed(string id) { return !IsAvailable(id); }
}

class Command {
  public string Label, Cap;     // Cap is a key shown at the right ("Ctrl+Alt+R"), or null
  public bool Enabled = true;
  public Action Run;
}

// The Ctrl K command list: a box over the top of the window, a search field and the commands the app already has, filtered as you type.
// Up and Down choose, Enter runs, Esc (or a click elsewhere in the window) closes. It is a child of the window, not a window of its own.
class CommandBox : Control {
  public float Scale = 1f;
  public Func<List<Command>> Source;
  readonly TextBox input = new TextBox();
  List<Command> shown = new List<Command>();
  int sel;

  public CommandBox() {
    SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    Visible = false; TabStop = false;
    input.BorderStyle = BorderStyle.None;
    input.TextChanged += delegate { Refilter(); };
    input.KeyDown += InputKey;
    Controls.Add(input);
    Palette.Changed += Restyle;
  }

  protected override void Dispose(bool disposing) { if (disposing) Palette.Changed -= Restyle; base.Dispose(disposing); }
  void Restyle() { try { if (IsHandleCreated && !IsDisposed) BeginInvoke((MethodInvoker)delegate { Look_(); Invalidate(); }); } catch (Exception) { } }
  void Look_() { input.BackColor = Palette.Field; input.ForeColor = Palette.Fg; input.Font = Fonts.Get(Fonts.Ui, 14 * Scale); }

  float P(float v) { return v * Scale; }
  float RowH { get { return P(32); } }
  float HeadH { get { return P(44); } }

  public bool IsOpen { get { return Visible; } }
  public List<string> Labels { get { var l = new List<string>(); foreach (var c in shown) l.Add(c.Label); return l; } }

  public void Open() {
    Look_();
    input.Text = "";
    Refilter();
    Visible = true; BringToFront();
    input.Focus();
  }

  public void Close() { Visible = false; var p = Parent as Form; if (p != null) p.Focus(); }

  public void SetQuery(string text) { input.Text = text; }

  public void RunSelected() {
    if (sel < 0 || sel >= shown.Count) return;
    var c = shown[sel];
    if (!c.Enabled || c.Run == null) return;
    Close();
    c.Run();
  }

  void Refilter() {
    var all = Source != null ? Source() : new List<Command>();
    string q = input.Text.Trim().ToLowerInvariant();
    shown = new List<Command>();
    foreach (var c in all) {
      bool ok = true;
      foreach (string w in q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) if (c.Label.ToLowerInvariant().IndexOf(w, StringComparison.Ordinal) < 0) ok = false;
      if (ok) shown.Add(c);
    }
    sel = 0;
    Height = (int)(HeadH + Math.Max(1, shown.Count) * RowH + P(6));
    LayoutInput();
    Invalidate();
  }

  void LayoutInput() { input.SetBounds((int)P(40), (int)(HeadH / 2 - input.PreferredHeight / 2), Width - (int)P(52), input.PreferredHeight); }
  protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutInput(); }

  void InputKey(object sender, KeyEventArgs e) {
    if (e.KeyCode == Keys.Escape) { Close(); e.Handled = e.SuppressKeyPress = true; }
    else if (e.KeyCode == Keys.Down) { if (shown.Count > 0) sel = (sel + 1) % shown.Count; Invalidate(); e.Handled = e.SuppressKeyPress = true; }
    else if (e.KeyCode == Keys.Up) { if (shown.Count > 0) sel = (sel + shown.Count - 1) % shown.Count; Invalidate(); e.Handled = e.SuppressKeyPress = true; }
    else if (e.KeyCode == Keys.Enter) { RunSelected(); e.Handled = e.SuppressKeyPress = true; }
  }

  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics;
    g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
    g.Clear(Palette.Surface);
    using (var b = new SolidBrush(Palette.Field)) g.FillRectangle(b, 0, 0, Width, HeadH);
    using (var p = new Pen(Palette.Rule)) { g.DrawLine(p, 0, HeadH, Width, HeadH); g.DrawRectangle(p, 0, 0, Width - 1, Height - 1); }
    Glyphs.Draw(g, "search", new RectangleF(P(12), HeadH / 2 - P(10), P(20), P(20)), Palette.Dim);
    var f = Fonts.Get(Fonts.Ui, P(13.5f));
    using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter }) {
      if (shown.Count == 0) using (var b = new SolidBrush(Palette.Dim)) g.DrawString("No command matches", f, b, new RectangleF(P(14), HeadH, Width - P(28), RowH), sf);
      for (int i = 0; i < shown.Count; i++) {
        var r = new RectangleF(P(4), HeadH + P(3) + i * RowH, Width - P(8), RowH);
        if (i == sel) using (var path = PillButton.Round(r, P(5))) using (var b = new SolidBrush(Palette.Over(Palette.Surface, Palette.Accent, 0.16))) g.FillPath(b, path);
        var c = shown[i];
        using (var b = new SolidBrush(c.Enabled ? Palette.Fg : Palette.Dim)) g.DrawString(c.Label, f, b, new RectangleF(r.X + P(12), r.Y, r.Width - P(150), r.Height), sf);
        if (c.Cap != null) {
          var cf = Fonts.Get(Fonts.Mono, P(10.5f));
          float cw = g.MeasureString(c.Cap, cf).Width + P(4);
          var capR = new RectangleF(r.Right - cw - P(10), r.Y + (r.Height - P(18)) / 2, cw, P(18));
          using (var path = PillButton.Round(capR, P(3))) { using (var b = new SolidBrush(Palette.Card)) g.FillPath(b, path); using (var p = new Pen(Palette.Rule)) g.DrawPath(p, path); }
          using (var b = new SolidBrush(Palette.Muted)) using (var cs = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }) g.DrawString(c.Cap, cf, b, capR, cs);
        }
      }
    }
  }

  protected override void OnMouseClick(MouseEventArgs e) {
    base.OnMouseClick(e);
    int i = (int)((e.Y - HeadH - P(3)) / RowH);
    if (e.Y > HeadH && i >= 0 && i < shown.Count) { sel = i; RunSelected(); }
  }
}
