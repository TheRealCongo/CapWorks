// SPDX-License-Identifier: GPL-2.0-or-later
// CapWorks's window, in the Works Spine frame (Look.cs, Spine.cs): the spine down the left (name, app switcher, Settings and the recordings folder),
// a top bar, a toolbar, the windows you can record in the middle, Record and Stop below them, and a status bar. Everything a test needs to drive it,
// and to take its picture, is public at the bottom.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

class MainForm : Form {
  public enum State { Idle, Starting, Recording, Saving }

  // The tests set this before opening the window: it then opens off the monitors, off the taskbar and never takes the focus.
  public static bool Quiet;

  [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string list);

  class WindowList : ListBox {
    public WindowList() { SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
  }

  readonly WindowList list = new WindowList();
  readonly PillButton record = new PillButton(), refresh = new PillButton(), open = new PillButton(), search = new PillButton();
  readonly SpineBar spine = new SpineBar();
  readonly CommandBox commands = new CommandBox();
  readonly Dictionary<string, bool> appsOpenable = new Dictionary<string, bool>();   // which other Works apps the switcher can open from here (looked up on start and on activation)
  public int ShowMeCount;                        // how many times a second copy asked this window to come forward
  string prefsFile;
  string encoderNote = "";                       // when the first encoder or the chosen capture didn't start and another is in use
  string engineMissing;                          // what is missing for the recording engine (libobs) to start, or null
  EncoderProfile chipEncoder;                    // the encoder the chip names
  SettingsForm settingsWindow;
  string hotkeyText = "", hotkeyProblem;       // what is shown for the global key; why it isn't registered, if it isn't
  WindowInfo lastTarget;                          // the window recorded last, for the hotkey when nothing is selected
  readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
  readonly Dictionary<string, Image> icons = new Dictionary<string, Image>();
  float S = 1f;
  State state = State.Idle;
  Recording current;
  WindowInfo target;
  string status = "Pick a window, then press Record.";
  Palette.Tone statusTone = Palette.Tone.Muted;
  string encoderText = "Checking the encoder…";
  string recordingsFolder, logsFolder;
  AppSettings cfg = new AppSettings();
  bool closeWhenDone;
  ManualResetEvent stopDone;                     // set when the stop under way has finished the file (a shutdown waits for it)
  bool encoderReady;

  // Tests: which windows may be listed (null = all), where recordings go, what "Open recordings folder" does.
  public Func<WindowInfo, bool> WindowFilter;
  public Action<string> OpenFolder;
  public event Action<RecordingResult> Saved;
  public RecordingResult LastResult;

  // Tests: no beeps, and a place to see which cue would have played.
  public static bool NoSound;
  public static bool SkipEncoderCheck;   // the tests that don't even look at the GPU's maker (nothing is recorded in them)
  public static Action<string> CueHook;
  public static bool KeepEngine;         // the tests open many windows in one process: the engine is started once and shut down at their end

  [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
  [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
  const int WM_HOTKEY = 0x0312, HotkeyId = 0xB1F2;

  public MainForm() {
    Text = "CapWorks";
    BackColor = Palette.Bg; ForeColor = Palette.Fg;
    KeyPreview = true;
    SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    using (var g = Graphics.FromHwnd(IntPtr.Zero)) S = g.DpiX / 96f;
    ClientSize = new Size(P(820), P(678));
    MinimumSize = SizeFromClientSize(new Size(P(640), P(560)));
    try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
    if (Quiet) { StartPosition = FormStartPosition.Manual; Location = new Point(-32000, -32000); }
    else StartPosition = FormStartPosition.CenterScreen;

    string settingsFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Settings.FileName);
    prefsFile = Settings.PrefsFile(settingsFile, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
    string prefsProblem;
    cfg = Settings.LoadAll(settingsFile, prefsFile, out prefsProblem);   // the member's own choices over the settings file over the defaults
    if (prefsProblem != null) { status = prefsProblem; statusTone = Palette.Tone.Amber; }
    Palette.Apply(cfg.ThemeId, cfg.Accent);
    BackColor = Palette.Bg; ForeColor = Palette.Fg;
    recordingsFolder = Settings.RecordingsFolder(settingsFile, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    logsFolder = Settings.LogsFolder(settingsFile, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    list.DrawMode = DrawMode.OwnerDrawFixed; list.BorderStyle = BorderStyle.None; list.BackColor = Palette.Surface; list.ForeColor = Palette.Fg;
    list.IntegralHeight = false; list.ItemHeight = P(48);
    list.DrawItem += DrawRow;
    list.SelectedIndexChanged += delegate { UpdateButtons(); Invalidate(); };
    list.DoubleClick += delegate { if (state == State.Idle && record.Enabled) record.Press(); };
    Controls.Add(list);

    record.Scale = S; record.Text = "Record"; record.Click += delegate { Toggle(); };
    refresh.Scale = S; refresh.Look = PillButton.Kind.Tool; refresh.Glyph = "refresh"; refresh.Text = "Refresh"; refresh.Click += delegate { if (state == State.Idle) ReloadWindows(); };
    open.Scale = S; open.Look = PillButton.Kind.Tool; open.Glyph = "folder"; open.Text = "Open recordings folder"; open.Click += delegate { OpenRecordings(); };
    search.Scale = S; search.Look = PillButton.Kind.Search; search.Glyph = "search"; search.Text = "Search commands"; search.Cap = "Ctrl K"; search.Click += delegate { OpenCommands(); };
    record.Behind = delegate { return Palette.Surface; };   // each sits on the colour behind it
    open.Behind = refresh.Behind = delegate { return Palette.Card; };
    search.Behind = delegate { return Palette.Surface; };
    spine.Scale = S; spine.Available = delegate(string id) { bool ok; return appsOpenable.TryGetValue(id, out ok) && ok; };
    try { spine.Icon = new Bitmap(Icon.ToBitmap()); } catch (Exception) { }
    spine.SwitchClicked += delegate(string id) { SwitchTo(id); };
    spine.UtilityClicked += delegate(string key) { if (key == "settings") OpenSettings(); else if (key == "folder") OpenRecordings(); };
    commands.Scale = S; commands.Source = BuildCommands;
    Controls.Add(record); Controls.Add(refresh); Controls.Add(open); Controls.Add(search); Controls.Add(spine); Controls.Add(commands);
    RefreshApps();
    Palette.Changed += OnPalette;

    tick.Interval = 250;
    tick.Tick += delegate { if (state == State.Recording && current != null) { UpdateRecordingStatus(); InvalidateBottom(); } };
    DoLayout();
  }

  int P(float v) { return (int)Math.Round(v * S); }

  // The frame, in 96 dpi pixels: a 64 px spine, a 42 px top bar, a 38 px toolbar, the panels, a 26 px status bar.
  const float SpineW = 64, TopH = 42, ToolH = 38, StatH = 26, Gap = 10, RecH = 172, HeadH = 30;

  void DoLayout() {
    int w = ClientSize.Width, h = ClientSize.Height;
    int x0 = P(SpineW + Gap), x1 = w - P(Gap);
    int y0 = P(TopH + ToolH + Gap), recTop = h - P(StatH + Gap + RecH);
    spine.SetBounds(0, 0, P(SpineW), h);
    search.SetBounds(w - P(12) - P(210), (P(TopH) - P(28)) / 2, P(210), P(28));
    open.SetBounds(P(SpineW + 10), P(TopH) + (P(ToolH) - P(28)) / 2, P(190), P(28));
    refresh.SetBounds(P(SpineW + 10 + 190 + 17), P(TopH) + (P(ToolH) - P(28)) / 2, P(96), P(28));
    list.SetBounds(x0 + 1, y0 + P(HeadH), x1 - x0 - 2, recTop - P(Gap) - y0 - P(HeadH) - 1);
    record.SetBounds(x1 - P(16) - P(190), recTop + P(HeadH) + P(20), P(190), P(48));
    commands.Width = Math.Min(P(440), w - P(SpineW) - P(2 * Gap));
    commands.Location = new Point(P(SpineW) + (w - P(SpineW) - commands.Width) / 2, P(TopH) + P(6));
  }

  protected override void OnResize(EventArgs e) { base.OnResize(e); if (record != null) DoLayout(); }

  protected override CreateParams CreateParams {
    get {
      var cp = base.CreateParams;
      if (Quiet) cp.ExStyle = (cp.ExStyle | 0x80 | 0x08000000) & ~0x40000;   // tool window, no activate, no taskbar button
      return cp;
    }
  }
  protected override bool ShowWithoutActivation { get { return Quiet; } }

  protected override void OnHandleCreated(EventArgs e) {
    base.OnHandleCreated(e);
    Palette.StyleTitleBar(Handle);
    try { SetWindowTheme(list.Handle, Palette.Dark ? "DarkMode_Explorer" : "Explorer", null); } catch (Exception) { }
    RegisterGlobalKey();
  }

  protected override void OnHandleDestroyed(EventArgs e) { try { UnregisterHotKey(Handle, HotkeyId); } catch (Exception) { } base.OnHandleDestroyed(e); }

  // The global start/stop key, so nobody has to switch to the Recorder (and away from the game) to start or stop.
  void RegisterGlobalKey() {
    hotkeyProblem = null; hotkeyText = "";
    if (string.Equals(cfg.Hotkey, "off", StringComparison.OrdinalIgnoreCase)) { hotkeyProblem = "off"; return; }
    uint mods, vk; string shown;
    if (!Hotkeys.TryParse(cfg.Hotkey, out mods, out vk, out shown)) { hotkeyProblem = "the Hotkey setting isn't a key like Ctrl+Alt+R"; if (!Hotkeys.TryParse(Hotkeys.Default, out mods, out vk, out shown)) return; }
    if (Quiet) { hotkeyText = shown; return; }   // the tests don't take a real global key
    if (RegisterHotKey(Handle, HotkeyId, mods | 0x4000, vk)) { hotkeyText = shown; return; }
    // Taken by another program (Ctrl+Alt+R is, on the PC this was built on). The default then falls back to the same key with Shift added;
    // a key the member chose themselves is not swapped for another: it is reported.
    uint m2, v2; string s2;
    if (string.Equals(cfg.Hotkey, Hotkeys.Default, StringComparison.OrdinalIgnoreCase) && Hotkeys.TryParse(Hotkeys.Fallback, out m2, out v2, out s2) && RegisterHotKey(Handle, HotkeyId, m2 | 0x4000, v2)) { hotkeyText = s2; hotkeyProblem = null; return; }
    hotkeyProblem = shown + " is taken by another program";
  }

  protected override void WndProc(ref Message m) {
    if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HotkeyId) { HotkeyPressed(); return; }
    if ((uint)m.Msg == SingleInstance.ShowMessage) { BringForward(); return; }   // a second copy of CapWorks was started: this one comes to the front
    base.WndProc(ref m);
  }

  // A second copy asked for this window: restore it if it is minimized and bring it to the front. The tests' quiet window only counts the request.
  public void BringForward() {
    ShowMeCount++;
    if (Quiet || !IsHandleCreated) return;
    if (SingleInstance.IsIconic(Handle)) SingleInstance.ShowWindow(Handle, 9);   // SW_RESTORE
    SingleInstance.SetForegroundWindow(Handle);
  }

  // The same as pressing Record or Stop. With nothing selected, the window recorded last is used if it is still there.
  public void HotkeyPressed() {
    if (state == State.Recording) { BeginStop(null); return; }
    if (state != State.Idle) return;
    ReloadWindows();
    if (list.SelectedItem == null && lastTarget != null && Native.IsWindow(lastTarget.Handle)) SelectHwnd(lastTarget.Handle);
    if (list.SelectedItem == null) { SetStatus("The hotkey needs a window: pick one in the list first.", Palette.Red); Cue("error"); return; }
    BeginStart();
  }

  // A short beep on start and stop, so a recording started or ended from inside a game can be heard (the beep isn't part of what is recorded).
  void Cue(string what) {
    var hook = CueHook; if (hook != null) hook(what);
    if (NoSound || !cfg.Cue) return;
    ThreadPool.QueueUserWorkItem(delegate {
      try {
        if (what == "start") { Console.Beep(660, 90); Console.Beep(990, 120); }
        else if (what == "stop") { Console.Beep(990, 90); Console.Beep(660, 140); }
        else { Console.Beep(330, 260); }
      } catch (Exception) { }
    });
  }

  protected override void OnShown(EventArgs e) {
    base.OnShown(e);
    ReloadWindows();
    tick.Start();
    engineMissing = Obs.Missing();
    if (engineMissing != null) { SetStatus(engineMissing + " Reinstall CapWorks.", Palette.Red); encoderText = "No recording engine"; UpdateButtons(); Invalidate(); return; }
    // The engine starts now, on its own thread (Obs.cs says why not at the first Record). Until it is ready the chip names the encoder for the
    // GPU's maker and Record waits; then the chip names the encoder that really works here.
    if (SkipEncoderCheck) { encoderText = "Encoder not checked (test)"; Invalidate(); return; }
    ShowChip(EncoderChoice.Picked ?? EncoderChoice.ByVendor());
    string waiting = "Starting the recording engine…";
    if (!Obs.Started) SetStatus(waiting, Palette.Muted);
    Obs.StartInBackground(delegate(string err) {
      Ui(delegate {
        if (err != null) { engineMissing = err; SetStatus(err, Palette.Red); encoderText = "No recording engine"; UpdateButtons(); Invalidate(); return; }
        var picked = Obs.PickEncoder(); EncoderChoice.Set(picked); ShowChip(picked);
        encoderReady = true;
        if (status == waiting) SetStatus("Pick a window, then press Record.", Palette.Muted);
        UpdateButtons(); Invalidate();
      });
    });
  }

  // The header chip: the active set, e.g. "HEVC · NVENC · light · 1080p · game capture · mic · GPU normal".
  public static string ChipText(EncoderProfile e, AppSettings c) {
    return (e.Codec == "hevc" ? "HEVC" : "H.264") + " · " + e.Short + " · " + (c.Quality ? "quality" : "light") + " · " + (c.MaxHeight > 0 ? c.MaxHeight + "p" : "native") +
           " · " + (c.CaptureMethod == "window" ? "window" : c.Screen ? "screen" : "game capture") + (c.WithMic ? " · mic" : "") + " · GPU " + c.GpuPriority;
  }

  protected override void OnActivated(EventArgs e) { base.OnActivated(e); if (state == State.Idle && IsHandleCreated && !Quiet) { ReloadWindows(); RefreshApps(); } }

  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool ShutdownBlockReasonCreate(IntPtr h, string reason);
  [DllImport("user32.dll")] static extern bool ShutdownBlockReasonDestroy(IntPtr h);

  protected override void OnFormClosing(FormClosingEventArgs e) {
    if (e.CloseReason == CloseReason.WindowsShutDown) {   // Windows is shutting down or the member is logging off: Windows closes the window next, so the file is finished now
      SaveForShutdown();
      base.OnFormClosing(e);
      return;
    }
    if (state != State.Idle) {   // finish the file first
      e.Cancel = true; closeWhenDone = true;
      if (state == State.Recording) BeginStop("Saving before closing…");
    }
    base.OnFormClosing(e);
  }

  // A recording in progress is stopped and saved on this thread (it is quick: the file is finished as it goes), with Windows told why it waits;
  // no cue plays and nothing is left running. A save already under way is waited for. The close is then allowed.
  void SaveForShutdown() {
    if (state == State.Saving) { var d = stopDone; if (d != null) d.WaitOne(35000); return; }
    if (state != State.Recording || current == null) return;
    var rec = current;
    state = State.Saving;
    try { ShutdownBlockReasonCreate(Handle, "Saving the recording"); } catch (Exception) { }
    RecordingResult res;
    try { res = rec.Stop(); }
    catch (Exception ex) { res = new RecordingResult { Message = "Stopping failed: " + ex.Message }; }
    try { ShutdownBlockReasonDestroy(Handle); } catch (Exception) { }
    LastResult = res;
    state = State.Idle; UpdateButtons();
    if (res.Ok) SetStatus("Saved " + Path.GetFileName(res.Mp4) + "  ·  " + FormatTime(res.Seconds) + "  ·  " + Megabytes(res.Bytes), Palette.Accent);
    else SetStatus(res.Message, Palette.Red);
    var handler = Saved; if (handler != null) handler(res);
  }

  protected override void OnFormClosed(FormClosedEventArgs e) { tick.Stop(); Palette.Changed -= OnPalette; if (!KeepEngine) Obs.Shutdown(); base.OnFormClosed(e); }

  void ShowChip(EncoderProfile e) { chipEncoder = e; encoderText = ChipText(e, cfg); }

  // The colours changed (the Settings window, live): the controls that hold a colour take the new one, everything else repaints from Palette.
  void OnPalette() { Ui(delegate { ApplyTheme(); }); }

  void ApplyTheme() {
    BackColor = Palette.Bg; ForeColor = Palette.Fg;
    list.BackColor = Palette.Surface; list.ForeColor = Palette.Fg;
    if (IsHandleCreated) { Palette.StyleTitleBar(Handle); try { SetWindowTheme(list.Handle, Palette.Dark ? "DarkMode_Explorer" : "Explorer", null); } catch (Exception) { } }
    Invalidate(true);
  }

  // Settings: the six recording choices and the look. Changes are saved at once (the prefs file) and apply to the next recording; the chip follows.
  void OpenSettings() {
    if (settingsWindow != null && !settingsWindow.IsDisposed) { settingsWindow.Focus(); return; }
    settingsWindow = new SettingsForm(cfg, delegate { return BusyForTest || state != State.Idle; }, SettingsChanged);
    if (Quiet) { settingsWindow.Show(); return; }
    settingsWindow.ShowDialog(this);
    settingsWindow.Dispose(); settingsWindow = null;
  }

  void SettingsChanged() {
    Palette.Apply(cfg.ThemeId, cfg.Accent);
    try { Settings.SavePrefs(prefsFile, cfg); }
    catch (Exception ex) { SetStatus("Couldn't save your choices: " + ex.Message, Palette.Red); }
    if (chipEncoder != null) { ShowChip(chipEncoder); }
    Invalidate();
  }

  void Ui(MethodInvoker action) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(action); } catch (Exception) { } }

  // ---------------------------------------------------------------------------------------------- the list
  public void ReloadWindows() {
    IntPtr keep = list.SelectedItem is WindowInfo ? ((WindowInfo)list.SelectedItem).Handle : IntPtr.Zero;
    var found = Native.ListWindows();
    list.BeginUpdate();
    list.Items.Clear();
    foreach (var w in found) if (WindowFilter == null || WindowFilter(w)) list.Items.Add(w);
    if (keep != IntPtr.Zero) SelectHwnd(keep);
    list.EndUpdate();
    UpdateButtons();
    Invalidate();
  }

  void DrawRow(object sender, DrawItemEventArgs e) {
    if (e.Index < 0) return;
    var w = (WindowInfo)list.Items[e.Index];
    var g = e.Graphics;
    g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.SmoothingMode = SmoothingMode.AntiAlias;
    var r = e.Bounds;
    bool sel = (e.State & DrawItemState.Selected) != 0;
    bool busy = state != State.Idle;
    using (var b = new SolidBrush(sel ? Palette.Over(Palette.Surface, busy && state != State.Idle ? Palette.Red : Palette.Accent, 0.16) : Palette.Surface)) g.FillRectangle(b, r);
    using (var b = new SolidBrush(Palette.Rule)) g.FillRectangle(b, r.X, r.Bottom - 1, r.Width, 1);
    if (sel) using (var b = new SolidBrush(busy ? Palette.Red : Palette.Accent)) g.FillRectangle(b, r.X, r.Y, P(3), r.Height - 1);
    var icon = IconFor(w);
    if (icon != null) g.DrawImage(icon, r.X + P(14), r.Y + (r.Height - P(26)) / 2, P(26), P(26));
    using (var f = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) {
      float x = r.X + P(52), width = r.Width - P(52) - P(14);
      using (var b = new SolidBrush(busy && !sel ? Palette.Dim : Palette.Fg)) g.DrawString(w.Title, Fonts.Get(Fonts.UiBold, P(14)), b, new RectangleF(x, r.Y + P(6), width, P(20)), f);
      string size = w.Width > 0 ? w.Width + " × " + w.Height : "";
      string line = (w.ExeName.Length > 0 ? w.ExeName : "unknown program") + (size.Length > 0 ? "  ·  " + size : "") + (w.Minimized ? "  ·  minimized" : "");
      using (var b = new SolidBrush(Palette.Dim)) g.DrawString(line, Fonts.Get(Fonts.Mono, P(11.5f)), b, new RectangleF(x, r.Y + P(27), width, P(16)), f);
    }
  }

  Image IconFor(WindowInfo w) {
    string key = w.ExePath ?? "";
    Image img;
    if (icons.TryGetValue(key, out img)) return img;
    try {
      using (var ic = key.Length > 0 ? Icon.ExtractAssociatedIcon(key) : null) img = ic != null ? new Bitmap(ic.ToBitmap()) : null;
    } catch (Exception) { img = null; }
    if (img == null) img = new Bitmap(SystemIcons.Application.ToBitmap());
    icons[key] = img;
    return img;
  }

  // ---------------------------------------------------------------------------------------------- painting
  static string Clock(TimeSpan t) { return string.Format("{0:00}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds); }
  TimeSpan Elapsed { get { return current != null && (state == State.Recording || state == State.Saving) ? current.Elapsed : TimeSpan.Zero; } }

  // What the status bar says first: the recording's state, else whether the engine is ready.
  string StateWord() {
    if (state == State.Recording) return "Recording";
    if (state == State.Saving) return "Saving";
    if (state == State.Starting) return "Starting";
    if (engineMissing != null) return "No recording engine";
    if (!encoderReady && !SkipEncoderCheck) return "Starting the recording engine";
    return "Ready";
  }

  Color StateDot() {
    if (state == State.Recording) return Palette.Red;
    if (state != State.Idle) return Palette.Amber;
    if (engineMissing != null) return Palette.Red;
    return encoderReady || SkipEncoderCheck ? Palette.Green : Palette.Amber;
  }

  // A panel: a 30 px head (card colour, 12 px 700 muted) over a body on the surface, with a rule round it.
  void Panel(Graphics g, Rectangle r, string title, string badge) {
    using (var path = PillButton.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), P(5))) {
      using (var b = new SolidBrush(Palette.Surface)) g.FillPath(b, path);
      var saved = g.Save();
      g.SetClip(path);
      using (var b = new SolidBrush(Palette.Card)) g.FillRectangle(b, r.X, r.Y, r.Width, P(HeadH));
      using (var b = new SolidBrush(Palette.Rule)) g.FillRectangle(b, r.X, r.Y + P(HeadH) - 1, r.Width, 1);
      g.Restore(saved);
      using (var p = new Pen(Palette.Rule)) g.DrawPath(p, path);
    }
    var head = Fonts.Get(Fonts.Ui, P(12), FontStyle.Bold);
    using (var b = new SolidBrush(Palette.Muted)) g.DrawString(title, head, b, r.X + P(12), r.Y + P(8));
    if (badge != null) {
      var bf = Fonts.Get(Fonts.Mono, P(11));
      float bw = g.MeasureString(badge, bf).Width - P(4) + P(10), x = r.X + P(12) + g.MeasureString(title, head).Width - P(2) + P(8);
      var br = new RectangleF(x, r.Y + P(6), bw, P(18));
      using (var path = PillButton.Round(br, P(3))) using (var p = new Pen(Palette.Rule)) g.DrawPath(p, path);
      using (var b = new SolidBrush(Palette.Muted)) using (var f = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(badge, bf, b, br, f);
    }
  }

  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics;
    g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
    int w = ClientSize.Width, h = ClientSize.Height;
    using (var b = new SolidBrush(Palette.Bg)) g.FillRectangle(b, 0, 0, w, h);
    int sx = P(SpineW);

    // top bar: the page tab, the readouts, then the search button (a child control)
    using (var b = new SolidBrush(Palette.Surface)) g.FillRectangle(b, sx, 0, w - sx, P(TopH));
    using (var b = new SolidBrush(Palette.Rule)) g.FillRectangle(b, sx, P(TopH) - 1, w - sx, 1);
    var tabFont = Fonts.Get(Fonts.UiBold, P(13.5f));
    float tabW = g.MeasureString("Record", tabFont).Width - P(4);
    using (var b = new SolidBrush(Palette.Fg)) g.DrawString("Record", tabFont, b, sx + P(16), P(11));
    using (var b = new SolidBrush(Palette.Accent)) g.FillRectangle(b, sx + P(16), P(TopH) - P(2) - 1, tabW + P(2), P(2));
    float rx = search.Left - P(20);
    var lab = Fonts.Get(Fonts.Ui, P(10)); var val = Fonts.Get(Fonts.Mono, P(11.5f));
    string enc = chipEncoder != null ? chipEncoder.Short : "-";
    string[][] readouts = { new[] { "Elapsed", Clock(Elapsed) }, new[] { "Encoder", enc } };
    foreach (var ro in readouts) {
      float vw = g.MeasureString(ro[1], val).Width - P(4), lw = g.MeasureString(ro[0], lab).Width - P(4), cw = Math.Max(vw, lw);
      rx -= cw;
      using (var b = new SolidBrush(Palette.Dim)) g.DrawString(ro[0], lab, b, rx, P(7));
      using (var b = new SolidBrush(Palette.Fg)) g.DrawString(ro[1], val, b, rx, P(20));
      rx -= P(18);
    }

    // toolbar: Open recordings folder | Refresh on the left, the start/stop key on the right
    int ty = P(TopH);
    using (var b = new SolidBrush(Palette.Card)) g.FillRectangle(b, sx, ty, w - sx, P(ToolH));
    using (var b = new SolidBrush(Palette.Rule)) g.FillRectangle(b, sx, ty + P(ToolH) - 1, w - sx, 1);
    using (var b = new SolidBrush(Palette.Rule)) g.FillRectangle(b, open.Right + P(8), ty + P(9), 1, P(ToolH) - P(18));
    var small = Fonts.Get(Fonts.Ui, P(11.5f));
    if (hotkeyText.Length > 0) {
      string cap = Hotkeys.Pretty(hotkeyText);
      var cf = Fonts.Get(Fonts.Mono, P(10.5f));
      float cw = g.MeasureString(cap, cf).Width - P(4) + P(10);
      var capR = new RectangleF(w - P(12) - cw, ty + (P(ToolH) - P(18)) / 2f, cw, P(18));
      using (var path = PillButton.Round(capR, P(3))) { using (var b = new SolidBrush(Palette.Surface)) g.FillPath(b, path); using (var p = new Pen(Palette.Rule)) g.DrawPath(p, path); }
      using (var b = new SolidBrush(Palette.Muted)) using (var f = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }) g.DrawString(cap, cf, b, capR, f);
      const string startStop = "Start or stop with";
      using (var b = new SolidBrush(Palette.Dim)) g.DrawString(startStop, small, b, capR.X - P(8) - g.MeasureString(startStop, small).Width + P(4), ty + P(11));
    } else {
      string t = hotkeyProblem == "off" ? "Hotkey off" : "No hotkey: " + hotkeyProblem;
      using (var b = new SolidBrush(hotkeyProblem == "off" ? Palette.Dim : Palette.Amber)) g.DrawString(t, small, b, w - P(12) - g.MeasureString(t, small).Width + P(4), ty + P(11));
    }

    // the panels: the windows, then the recording
    int x0 = sx + P(Gap), x1 = w - P(Gap), y0 = P(TopH + ToolH + Gap), recTop = h - P(StatH + Gap + RecH);
    var winPanel = new Rectangle(x0, y0, x1 - x0, recTop - P(Gap) - y0);
    Panel(g, winPanel, "Windows", list.Items.Count.ToString());
    if (list.Items.Count == 0) {
      using (var b = new SolidBrush(Palette.Surface)) g.FillRectangle(b, list.Bounds);
      using (var b = new SolidBrush(Palette.Dim)) g.DrawString("No windows to record. Open the game or program, then select Refresh.", Fonts.Get(Fonts.Ui, P(13)), b, list.Left + P(16), list.Top + P(16));
    }
    var recPanel = new Rectangle(x0, recTop, x1 - x0, P(RecH));
    Panel(g, recPanel, "Recording", null);
    int by = recTop + P(HeadH);
    using (var b = new SolidBrush(state == State.Recording ? Palette.Red : Palette.Fg)) g.DrawString(Clock(Elapsed), Fonts.Get(Fonts.Mono, P(40)), b, x0 + P(14), by + P(8));
    using (var b = new SolidBrush(Palette.Dim)) g.DrawString(state == State.Recording ? "Recording" : state == State.Saving ? "Saving" : state == State.Starting ? "Starting" : "Elapsed", small, b, x0 + P(16), by + P(66));
    using (var f = new StringFormat { Trimming = StringTrimming.EllipsisWord })
    using (var b = new SolidBrush(Palette.OfTone(statusTone)))
      g.DrawString(status, Fonts.Get(Fonts.Ui, P(13)), b, new RectangleF(x0 + P(16), by + P(90), record.Left - x0 - P(32), recTop + P(RecH) - by - P(94)), f);

    // status bar: the state, the encoder chip, the version
    int sy = h - P(StatH);
    using (var b = new SolidBrush(Palette.Card)) g.FillRectangle(b, sx, sy, w - sx, P(StatH));
    using (var b = new SolidBrush(Palette.Rule)) g.FillRectangle(b, sx, sy, w - sx, 1);
    using (var b = new SolidBrush(StateDot())) g.FillEllipse(b, sx + P(12), sy + P(9), P(8), P(8));
    string word = StateWord();
    using (var b = new SolidBrush(Palette.Dim)) g.DrawString(word, small, b, sx + P(26), sy + P(5));
    string ver = Application.ProductVersion;
    float vwid = g.MeasureString(ver, Fonts.Get(Fonts.Mono, P(11))).Width - P(4);
    using (var b = new SolidBrush(Palette.Dim)) g.DrawString(ver, Fonts.Get(Fonts.Mono, P(11)), b, w - P(12) - vwid, sy + P(5));
    float cx = sx + P(26) + g.MeasureString(word, small).Width + P(8);
    var chip = new RectangleF(cx, sy + P(4), Math.Max(P(40), w - P(12) - vwid - P(14) - cx), P(18));
    using (var path = PillButton.Round(chip, P(3))) { using (var b = new SolidBrush(Palette.Surface)) g.FillPath(b, path); using (var p = new Pen(Palette.Rule)) g.DrawPath(p, path); }
    using (var b = new SolidBrush(Palette.Muted))
    using (var f = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
      g.DrawString(encoderText, Fonts.Get(Fonts.Mono, P(10.5f), FontStyle.Bold), b, new RectangleF(chip.X + P(6), chip.Y, chip.Width - P(10), chip.Height), f);
  }

  void InvalidateBottom() { Invalidate(new Rectangle(0, 0, ClientSize.Width, P(TopH))); Invalidate(new Rectangle(P(SpineW), ClientSize.Height - P(StatH + Gap + RecH), ClientSize.Width - P(SpineW + 12) - P(190 + 16), P(RecH))); }

  // ---------------------------------------------------------------------------------------------- recording
  void SetStatus(string text, Color c) { status = text; statusTone = Palette.ToneOf(c); Invalidate(); }

  void UpdateButtons() {
    bool idle = state == State.Idle;
    record.Enabled = (idle && list.SelectedItem != null && encoderReady && engineMissing == null) || state == State.Recording;
    record.Look = state == State.Recording ? PillButton.Kind.Danger : PillButton.Kind.Primary;
    record.Text = state == State.Recording ? "Stop" : state == State.Starting ? "Starting…" : state == State.Saving ? "Saving…" : "Record";
    refresh.Enabled = idle; list.Enabled = idle; open.Enabled = true;
    record.Invalidate(); refresh.Invalidate();
  }

  void Toggle() {
    if (state == State.Idle) BeginStart();
    else if (state == State.Recording) BeginStop(null);
  }

  void BeginStart() {
    var w = list.SelectedItem as WindowInfo;
    if (w == null) return;
    if (!Native.IsWindow(w.Handle)) { SetStatus("That window has gone. Press Refresh.", Palette.Red); ReloadWindows(); return; }
    if (Native.IsMinimized(w.Handle)) { SetStatus("That window is minimized: it sends no picture. Restore it first.", Palette.Red); return; }
    if (!Obs.Started) { SetStatus("The recording engine is still starting.", Palette.Amber); return; }
    target = w; lastTarget = w; encoderNote = "";
    var mine = cfg.Clone();   // what this recording is made with: later changes in Settings apply to the next one
    DxgiOutput screen = mine.Screen ? Dxgi.ForWindow(w.Handle) : null;
    if (mine.Screen && screen == null) { SetStatus("Screen capture needs the monitor that window is on, and Windows doesn't list it.", Palette.Red); return; }
    Size sz = Native.ClientSize(w.Handle);   // what the capture records: the client area
    if (sz.Width <= 0 || sz.Height <= 0) sz = Native.FrameSize(w.Handle);
    string folder = recordingsFolder;
    string baseName = FileNames.Unique(folder, FileNames.BaseName(FileNames.Friendly(w.ExePath, w.Title), DateTime.Now));
    var rec = new Recording(null, w, sz.Width > 0 ? sz.Width : w.Width, sz.Height > 0 ? sz.Height : w.Height, folder, baseName, mine, logsFolder, screen);
    state = State.Starting; UpdateButtons();
    SetStatus("Starting…", Palette.Muted);
    Obs.Sink = rec.LogLine;
    string engineError = Obs.Start(rec.BaseWidth, rec.BaseHeight, rec.OutWidth, rec.OutHeight);   // the engine runs: this sets the canvas for this recording
    if (engineError != null) { Obs.Sink = null; state = State.Idle; UpdateButtons(); SetStatus(engineError, Palette.Red); Cue("error"); return; }
    var picked = Obs.PickEncoder();
    EncoderChoice.Set(picked); ShowChip(picked);
    var t = new Thread(delegate() {
      string error;
      bool ok = rec.Start(out error, 15000);
      Ui(delegate {
        if (!ok) { state = State.Idle; UpdateButtons(); SetStatus(error, Palette.Red); Cue("error"); if (closeWhenDone) Close(); return; }
        current = rec; ShowChip(rec.Encoder);
        if (rec.Encoder != picked) encoderNote += "  ·  " + picked.Short + " didn't start, using " + rec.Encoder.Short;
        if (rec.Capture != mine.CaptureMethod) encoderNote += "  ·  " + (mine.CaptureMethod == "game" ? "game capture couldn't hook it" : mine.CaptureMethod + " capture sent nothing") + ", using " + rec.Capture + " capture";
        rec.Ended += delegate(string why) { Ui(delegate { if (state == State.Recording && current == rec) BeginStop(why + ". Saving…"); }); };
        state = State.Recording; UpdateButtons(); UpdateRecordingStatus(); Invalidate(); Cue("start");
        if (closeWhenDone) BeginStop("Saving before closing…");
      });
    });
    t.IsBackground = true; t.Name = "recording start"; t.Start();
  }

  void UpdateRecordingStatus() {
    if (current == null) return;
    string size = Megabytes(current.FileBytes);
    string drops = current.Skipped > 0 ? "  ·  " + current.Skipped + " frames late" : "";
    // whether the GPU and the encoder are keeping up: libobs's counters, worked out over the last few seconds (Telemetry)
    SetStatus("Recording " + (target.ExeName.Length > 0 ? target.ExeName : target.Title) + "  ·  " + size + drops + "  ·  " + current.Health + encoderNote, current.Behind ? Palette.Amber : Palette.Soft);
  }

  static string Megabytes(long bytes) { return bytes >= 1024L * 1024 * 1024 ? (bytes / 1073741824.0).ToString("0.00") + " GB" : (bytes / 1048576.0).ToString("0.0") + " MB"; }

  void BeginStop(string why) {
    if (state != State.Recording || current == null) return;
    state = State.Saving; UpdateButtons();
    var rec = current;
    var done = stopDone = new ManualResetEvent(false);
    SetStatus(why ?? "Saving…", Palette.Muted);
    var t = new Thread(delegate() {
      RecordingResult res;
      try { res = rec.Stop(); }
      catch (Exception ex) { res = new RecordingResult { Message = "Stopping failed: " + ex.Message }; }
      done.Set();
      Ui(delegate {
        LastResult = res;
        state = State.Idle; UpdateButtons(); Cue(res.Ok ? "stop" : "error");
        if (res.Ok) SetStatus("Saved " + Path.GetFileName(res.Mp4) + "  ·  " + FormatTime(res.Seconds) + "  ·  " + Megabytes(res.Bytes), Palette.Accent);
        else SetStatus(res.Message, Palette.Red);
        var handler = Saved; if (handler != null) handler(res);
        if (closeWhenDone) Close();
      });
    });
    t.IsBackground = true; t.Name = "recording stop"; t.Start();
  }

  static string FormatTime(double secs) { var t = TimeSpan.FromSeconds(Math.Round(secs)); return string.Format("{0:00}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds); }

  void OpenRecordings() {
    try { Directory.CreateDirectory(recordingsFolder); } catch (Exception ex) { SetStatus("Can't make the folder: " + ex.Message, Palette.Red); return; }
    if (OpenFolder != null) { OpenFolder(recordingsFolder); return; }
    try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + recordingsFolder + "\"") { UseShellExecute = false }); }
    catch (Exception ex) { SetStatus("Can't open the folder: " + ex.Message, Palette.Red); }
  }

  // ---------------------------------------------------------------------------------------------- the switcher and the command list
  // Which other Works apps the spine's buttons can open from here (their exe beside this one, or BaseWorks to ask). Looked up now and when the window is activated.
  public void RefreshApps() {
    foreach (var a in Works.Apps) appsOpenable[a.Id] = a.Id != Works.SelfId && Switcher.Can(a.Id);
    if (spine != null) spine.Invalidate();
  }

  void SwitchTo(string id) {
    string text = Switcher.Open(id);
    if (text != null) SetStatus(text, Palette.Amber);
  }

  void OpenCommands() { if (commands.IsOpen) commands.Close(); else commands.Open(); }

  // The commands the window already has, as the Ctrl K list shows them.
  List<Command> BuildCommands() {
    var list_ = new List<Command>();
    list_.Add(new Command { Label = state == State.Recording ? "Stop recording" : "Start recording", Cap = hotkeyText.Length > 0 ? Hotkeys.Pretty(hotkeyText) : null, Enabled = record.Enabled, Run = delegate { Toggle(); } });
    list_.Add(new Command { Label = "Refresh the window list", Enabled = state == State.Idle, Run = delegate { ReloadWindows(); } });
    list_.Add(new Command { Label = "Open the recordings folder", Run = delegate { OpenRecordings(); } });
    list_.Add(new Command { Label = "Open settings", Run = delegate { OpenSettings(); } });
    foreach (var a in Works.Apps) { string id = a.Id; if (id != Works.SelfId) list_.Add(new Command { Label = "Switch to " + a.Name, Run = delegate { SwitchTo(id); } }); }
    return list_;
  }

  protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
    if (keyData == (Keys.Control | Keys.K)) { OpenCommands(); return true; }
    if (keyData == Keys.Escape && commands.IsOpen) { commands.Close(); return true; }
    return base.ProcessCmdKey(ref msg, keyData);
  }

  // ---------------------------------------------------------------------------------------------- for the tests
  public State Mode { get { return state; } }
  public string StatusText { get { return status; } }
  public string RecordingsFolder { get { return recordingsFolder; } set { recordingsFolder = value; } }
  public bool EncoderReady { get { return encoderReady; } }
  public int WindowCount { get { return list.Items.Count; } }
  public Recording Current { get { return current; } }
  public bool RecordEnabled { get { return record.Enabled; } }
  public string RecordText { get { return record.Text; } }
  public string ChipTextNow { get { return encoderText; } }
  public AppSettings Config { get { return cfg; } set { cfg = value; } }
  public string LogsFolder { get { return logsFolder; } set { logsFolder = value; } }

  public bool SelectHwnd(IntPtr h) {
    for (int i = 0; i < list.Items.Count; i++) if (((WindowInfo)list.Items[i]).Handle == h) { list.SelectedIndex = i; return true; }
    return false;
  }

  public void PressRecord() { record.Press(); }
  public void PressRefresh() { refresh.Press(); }
  public void PressOpen() { open.Press(); }
  public void PressSettings() { spine.PressUtility("settings"); }
  public SpineBar Spine { get { return spine; } }
  public void PressSwitch(string id) { spine.PressSwitch(id); }
  public bool SwitchDimmed(string id) { return spine.IsDimmed(id); }
  public string SwitchTip(string id) { return spine.TipOf("app:" + id); }
  public bool CommandsOpen { get { return commands.IsOpen; } }
  public void OpenCommandsForTest() { commands.Open(); }
  public void CloseCommandsForTest() { commands.Close(); }
  public void TypeCommand(string text) { commands.SetQuery(text); }
  public List<string> CommandLabels { get { return commands.Labels; } }
  public void RunSelectedCommand() { commands.RunSelected(); }
  public SettingsForm SettingsWindow { get { return settingsWindow; } }
  public string PrefsPath { get { return prefsFile; } set { prefsFile = value; } }
  public bool BusyForTest;                                     // makes the Settings window think a recording is running
  public void SetChipEncoderForTest(EncoderProfile e) { ShowChip(e); Invalidate(); }
  public string HotkeyShown { get { return hotkeyText; } }
  public string HotkeyProblem { get { return hotkeyProblem; } }
  public void SetResultForTest(RecordingResult r) { LastResult = r; UpdateButtons(); }
}
