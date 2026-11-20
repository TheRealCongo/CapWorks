// SPDX-License-Identifier: GPL-2.0-or-later
// CapWorks: records one window (a game or a program) with libobs, OBS Studio's engine, whose files are beside it (Obs.cs).
// CapWorks.settings.json beside the program (written by BaseWorks) holds DataFolder; recordings go to
// <DataFolder>\Recordings, or to %USERPROFILE%\Videos\CapWorks without it. Only one CapWorks runs: a second copy brings the first forward and exits.
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Program {
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

  [STAThread]
  static int Main(string[] args) {
    try { SetProcessDPIAware(); } catch (Exception) { }
    if (!SingleInstance.TryFirst(SingleInstance.MutexName)) { SingleInstance.SignalFirst(); return 0; }
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    Application.Run(new MainForm());
    return 0;
  }
}
