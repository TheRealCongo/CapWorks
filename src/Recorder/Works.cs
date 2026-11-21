// SPDX-License-Identifier: GPL-2.0-or-later
// The six Works apps (the list the other Works apps' src/shared/works.ts holds), the spine's app switcher, and the single-instance guard.
// Nothing here draws. The switcher never goes through a shell or cmd, so no console window ever shows. C# 5.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

class WorksApp {
  public string Id, Name, Code, Colour;   // Id is the lowercase name: the --open argument of BaseWorks; Code is the two letters on the switcher button
}

static class Works {
  public const string SelfId = "capworks";
  public const string NoSwitchText = "Install BaseWorks to switch apps";

  // WORKS-IDENTITY.md: the names, codes and colours, in the order the spine shows them.
  public static readonly WorksApp[] Apps = {
    new WorksApp { Id = "baseworks", Name = "BaseWorks", Code = "Ba", Colour = "#F5B400" },
    new WorksApp { Id = "clipworks", Name = "ClipWorks", Code = "Cl", Colour = "#7C4DFF" },
    new WorksApp { Id = "roadworks", Name = "RoadWorks", Code = "Ro", Colour = "#0FA3A0" },
    new WorksApp { Id = "voxworks", Name = "VoxWorks", Code = "Vo", Colour = "#FF6A13" },
    new WorksApp { Id = "capworks", Name = "CapWorks", Code = "Ca", Colour = "#1F7FFF" },
    new WorksApp { Id = "leafworks", Name = "LeafWorks", Code = "Le", Colour = "#23A55A" }
  };

  public static WorksApp Find(string id) { foreach (var a in Apps) if (a.Id == id) return a; return null; }
}

class SwitchPlan { public string Exe, Args; }

// Opens another Works app, or brings its open window forward (a running app's single-instance guard does that):
//   1. the app's exe beside this one's program folder: <dirname(dirname(exe))>\<App>\<App>.exe (BaseWorks installs every app under one folder);
//   2. else BaseWorks (SuitePath in CapWorks.settings.json) with --open <id>, which opens the app or shows its page with Install; for BaseWorks itself, no arguments;
//   3. else nothing can be started (run from source, or BaseWorks isn't installed): the window says so.
static class Switcher {
  // The things the tests replace so that no real program is ever started: where this program is, what exists, what starts a program.
  public static Func<string> ExecPath = delegate { return Application.ExecutablePath; };
  public static Func<string> SuitePath = delegate { return Settings.SuitePath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Settings.FileName)); };
  public static Func<string, bool> Exists = delegate(string p) { return File.Exists(p); };
  public static Func<SwitchPlan, string> Launcher = Launch;   // answers why it couldn't start, or null

  // What starting the app would run, or null when there is no way from here (and for this app itself).
  public static SwitchPlan Plan(string id, string execPath, string suitePath, Func<string, bool> exists) {
    var target = Works.Find(id);
    if (target == null || id == Works.SelfId) return null;
    try {
      string root = Path.GetDirectoryName(Path.GetDirectoryName(execPath));
      if (root != null) {
        string sibling = Path.Combine(root, target.Name, target.Name + ".exe");
        if (exists(sibling)) return new SwitchPlan { Exe = sibling, Args = "" };
      }
    } catch (Exception) { }
    if (suitePath != null && exists(suitePath)) return new SwitchPlan { Exe = suitePath, Args = id == "baseworks" ? "" : "--open " + id };
    return null;
  }

  public static SwitchPlan PlanNow(string id) { return Plan(id, ExecPath(), SuitePath(), Exists); }

  public static bool Can(string id) { return PlanNow(id) != null; }

  // Starts the app. Answers the text to show (why nothing started, or "Install BaseWorks to switch apps"), or null when it started or this is the app itself.
  public static string Open(string id) {
    if (id == Works.SelfId) return null;
    var plan = PlanNow(id);
    if (plan == null) return Works.Find(id) == null ? null : Works.NoSwitchText;
    string err = Launcher(plan);
    return err == null ? null : "Couldn't open " + Works.Find(id).Name + ": " + err;
  }

  static string Launch(SwitchPlan plan) {
    try {
      var psi = new ProcessStartInfo(plan.Exe, plan.Args) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(plan.Exe) };
      using (Process.Start(psi)) { }
      return null;
    } catch (Exception ex) { return ex.Message; }
  }
}

// One CapWorks at a time: the first holds the named mutex Local\CapWorks. A second copy lets the first come forward (AllowSetForegroundWindow),
// posts it the registered window message that makes it restore and come to the front, and exits.
static class SingleInstance {
  public const string MutexName = @"Local\CapWorks";
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
  [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
  [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);

  // The message the first copy listens for (the system gives the same number to every program that registers this text).
  public static readonly uint ShowMessage = RegisterWindowMessage("CapWorks.ShowMainWindow");
  static Mutex held;

  // True when this process now holds the name (it is the first copy); false when another process already does.
  public static bool TryFirst(string name) {
    bool created;
    var m = new Mutex(true, name, out created);
    if (created) { held = m; return true; }
    m.Close();
    return false;
  }

  public static void Release() { var m = held; held = null; if (m != null) { try { m.ReleaseMutex(); } catch (Exception) { } m.Close(); } }

  // From the second copy: let the other CapWorks processes take the foreground and tell their windows to come forward.
  public static void SignalFirst() {
    try {
      var me = Process.GetCurrentProcess();
      foreach (var p in Process.GetProcessesByName(me.ProcessName)) {
        try { if (p.Id != me.Id) AllowSetForegroundWindow(p.Id); } catch (Exception) { } finally { p.Dispose(); }
      }
      PostMessage(new IntPtr(0xFFFF), ShowMessage, IntPtr.Zero, IntPtr.Zero);   // HWND_BROADCAST: only a window that handles this registered message does anything
    } catch (Exception) { }
  }
}
