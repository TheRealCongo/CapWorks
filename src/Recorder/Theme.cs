// SPDX-License-Identifier: GPL-2.0-or-later
// The Works apps' colours: three theme presets (Light, Dark, High contrast) that set every interface colour, and one adjustable "App colour" on top.
// The tokens are the Spine spec's table, token for token as in the other Works apps (VoxWorks's src/shared/theme.ts), and the colour maths is the
// same engine. Pure (no drawing, no windows): the tests check the maths. The Recorder's own icon is never themed. C# 5.
using System;
using System.Collections.Generic;
using System.Globalization;

class ThemeDef {
  public string Id, Name;
  public bool Dark;
  public int Hue;                  // the app colour's hue (0-359): where the hue slider stands when the accent is "theme"
  public double[] Sv;              // saturation and value of a hue accent; null = the defaults for dark or light surfaces
  public double[] Soft;            // alpha of the text colour for soft rules, frames and outlines; null = 0.06, 0.07, 0.14
  public string Bg, Surface, Card, Field, Rule, Fg, Muted, Dim, Faint, On, Off, Call;   // the twelve tokens, as #rrggbb
  public string Warn;              // the amber of "Falling behind" (the spec has no warning token)
}

// The accent: "theme" (the app colour, CapWorks blue), a hue "0" to "359", "white" or "black". Kept as text so it saves and compares simply.
static class Theming {
  public const string DefaultThemeId = "light";
  public const string AppColourHex = "#1F7FFF";   // CapWorks's Works colour (WORKS-IDENTITY.md): what the accent "theme" means
  public static readonly object[] AccentSwatches = { 32, 0, 120, 190, 225, 280, "white", "black" };   // the swatches that stay beside the app colour

  public static readonly ThemeDef[] Themes = {
    new ThemeDef { Id = "light", Name = "Light", Dark = false, Hue = 214,
      Bg = "#F4F6F8", Surface = "#FFFFFF", Card = "#F4F6F8", Field = "#FFFFFF", Rule = "#DADFE4", Fg = "#14171B", Muted = "#555D66", Dim = "#666E77", Faint = "#A3AAB1", On = "#24764A", Off = "#C9362B", Call = "#2F6AA3", Warn = "#B45309" },
    new ThemeDef { Id = "dark", Name = "Dark", Dark = true, Hue = 214,
      Bg = "#16181B", Surface = "#1C1E21", Card = "#24272B", Field = "#1C1E21", Rule = "#383C41", Fg = "#E5E7E9", Muted = "#A8AFB5", Dim = "#8A929A", Faint = "#5A6168", On = "#4CC27A", Off = "#F0645A", Call = "#7FB2E5", Warn = "#E9A23B" },
    new ThemeDef { Id = "high-contrast", Name = "High contrast", Dark = true, Hue = 214, Sv = new[] { 1.0, 1.0 }, Soft = new[] { 0.35, 0.6, 0.8 },
      Bg = "#000000", Surface = "#000000", Card = "#0D0D0D", Field = "#000000", Rule = "#FFFFFF", Fg = "#FFFFFF", Muted = "#E6E6E6", Dim = "#CCCCCC", Faint = "#9A9A9A", On = "#55FF88", Off = "#FF5555", Call = "#7AD0FF", Warn = "#FFB000" }
  };

  // A saved theme id as one of the three: the old Console, Midnight and OD green are Dark, Paper is Light; null when it isn't a theme at all.
  public static string MapId(string id) {
    if (id == null) return null;
    id = id.Trim().ToLowerInvariant();
    if (id == "light" || id == "paper") return "light";
    if (id == "dark" || id == "console" || id == "midnight" || id == "od-green") return "dark";
    if (id == "high-contrast") return "high-contrast";
    return null;
  }

  // The theme with this id (an old id too), or Light.
  public static ThemeDef Find(string id) {
    string m = MapId(id);
    foreach (var t in Themes) if (t.Id == m) return t;
    return Themes[0];
  }

  public static bool Known(string id) { return MapId(id) != null; }

  // JavaScript's Math.round (halves go up), which C#'s Math.Round (halves to even) is not.
  static int Round(double x) { return (int)Math.Floor(x + 0.5); }

  // Studio's hsvToRgb.
  public static int[] HsvToRgb(double h, double s, double v) {
    Func<double, int> f = delegate(double n) {
      double k = (n + h / 60.0) % 6.0;
      return Round((v - v * s * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1))) * 255);
    };
    return new[] { f(5), f(3), f(1) };
  }

  public static int[] HexToRgb(string hex) {
    return new[] { Convert.ToInt32(hex.Substring(1, 2), 16), Convert.ToInt32(hex.Substring(3, 2), 16), Convert.ToInt32(hex.Substring(5, 2), 16) };
  }

  // normalizeAccent for a saved value: "theme" | "white" | "black" | a hue (a number, or digits) wrapped into 0-359; anything else is "theme".
  public static string NormalizeAccent(object raw) {
    string s = raw as string;
    if (s != null) {
      s = s.Trim().ToLowerInvariant();
      if (s == "theme" || s == "white" || s == "black") return s;
      double d;
      if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return HueText(d);
      return "theme";
    }
    if (raw is int || raw is long || raw is double || raw is decimal || raw is float) {
      try { return HueText(Convert.ToDouble(raw, CultureInfo.InvariantCulture)); } catch (Exception) { }
    }
    return "theme";
  }

  static string HueText(double d) {
    if (double.IsNaN(d) || double.IsInfinity(d)) return "theme";
    int h = ((Round(d) % 360) + 360) % 360;
    return h.ToString(CultureInfo.InvariantCulture);
  }

  // The accent as red, green, blue: "theme" is the app colour exactly; a hue is turned into a colour that suits this theme's surfaces.
  public static int[] AccentRgb(ThemeDef theme, string accent) {
    if (accent == "theme") return HexToRgb(AppColourHex);
    if (accent == "white") return new[] { 220, 226, 232 };
    if (accent == "black") return new[] { 120, 128, 138 };
    double s = theme.Sv != null ? theme.Sv[0] : theme.Dark ? 0.8 : 0.85, v = theme.Sv != null ? theme.Sv[1] : theme.Dark ? 0.85 : 0.72;
    int hue = theme.Hue;
    int parsed;
    if (int.TryParse(accent, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) hue = parsed;
    return HsvToRgb(hue, s, v);
  }

  static double Luminance(int[] rgb) {
    Func<int, double> c = delegate(int x) { double v = x / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); };
    return 0.2126 * c(rgb[0]) + 0.7152 * c(rgb[1]) + 0.0722 * c(rgb[2]);
  }

  // WCAG contrast ratio, 1 to 21.
  public static double Contrast(int[] a, int[] b) {
    double la = Luminance(a), lb = Luminance(b);
    return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
  }

  public const string DarkText = "#14171B", LightText = "#FFFFFF";

  // The text colour on an app-coloured fill: dark or white, whichever reads better (--on-app).
  public static string OnAccent(int[] accentRgb) {
    return Contrast(accentRgb, HexToRgb(DarkText)) >= Contrast(accentRgb, HexToRgb(LightText)) ? DarkText : LightText;
  }

  // --lift: toward white on dark themes (hover text), toward black on light ones.
  public static int[] Lift(ThemeDef theme, int[] rgb) {
    var r = new int[3];
    for (int i = 0; i < 3; i++) r[i] = Round(theme.Dark ? rgb[i] + (255 - rgb[i]) * 0.45 : rgb[i] * 0.62);
    return r;
  }

  // Alphas of the text colour for soft rules, frames and outlines (--rule-soft, --frame, --outline).
  public static double[] SoftAlphas(ThemeDef theme) { return theme.Soft ?? new[] { 0.06, 0.07, 0.14 }; }
}
