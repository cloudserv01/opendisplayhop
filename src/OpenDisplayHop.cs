// OpenDisplayHop: a small on-screen switch for one monitor that is shared by two computers.
// The computer that has the monitor stops its picture, and the monitor moves to its other cable by itself.
// The program opens no network connections.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("OpenDisplayHop")]
[assembly: AssemblyProduct("OpenDisplayHop")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct P { public int X, Y; public P(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct Blend { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rt, B; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct Phys { public IntPtr H; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct MonInfo { public int Size; public R Mon, Work; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Dev; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct DispDev { public int Size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text; public int State; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct DevMode { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Dev; public short Spec, Driver, Size, Extra; public int Fields, X, Y, Orient, Fixed; public short Color, Duplex, YRes, Tt, Collate; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form; public short LogPix; public int Bpp, W, H, Flags, Hz, A, B, C, D, E, F, G, I; }
    public delegate bool MonProc(IntPtr m, IntPtr dc, ref R r, IntPtr d);

    [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref P pos, ref P size, IntPtr src, ref P srcPos, int key, ref Blend b, int flags);
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] public static extern int GetDeviceCaps(IntPtr dc, int i);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string s);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr a, IntPtr b, MonProc p, IntPtr d);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr m, ref MonInfo i);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplayDevices(string dev, uint i, ref DispDev d, uint f);
    [DllImport("dxva2.dll")] public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out uint n);
    [DllImport("dxva2.dll")] public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, uint n, [Out] Phys[] a);
    [DllImport("dxva2.dll")] public static extern bool GetCapabilitiesStringLength(IntPtr h, out uint n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplaySettingsEx(string dev, int n, ref DevMode m, uint f);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int ChangeDisplaySettingsEx(string dev, ref DevMode m, IntPtr h, uint f, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int ChangeDisplaySettingsEx(string dev, IntPtr m, IntPtr h, uint f, IntPtr l);
    [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
    [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, IntPtr r);
    [DllImport("dxva2.dll")] public static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte code, out uint type, out uint now, out uint max);
    [DllImport("dxva2.dll")] public static extern bool SetVCPFeature(IntPtr h, byte code, uint v);
    [DllImport("dxva2.dll")] public static extern bool DestroyPhysicalMonitor(IntPtr h);
}

// Finds the shared monitor, and stops or restarts this computer's picture on it.
static class Shared
{
    struct Found { public string Dev, Id, Text; public bool Used, Main; }
    static List<Found> Monitors()
    {
        List<Found> l = new List<Found>(); int size = Marshal.SizeOf(typeof(Native.DispDev));
        for (uint i = 0; ; i++)
        {
            Native.DispDev a = new Native.DispDev(); a.Size = size; if (!Native.EnumDisplayDevices(null, i, ref a, 0)) break;
            for (uint j = 0; ; j++)
            {
                Native.DispDev m = new Native.DispDev(); m.Size = size; if (!Native.EnumDisplayDevices(a.Name, j, ref m, 0)) break; string[] p = (m.Id ?? "").Split('\\');
                Found f = new Found(); f.Dev = a.Name; f.Id = p.Length > 1 ? p[1] : ""; f.Text = m.Text; f.Used = (a.State & 1) != 0 && (m.State & 1) != 0; f.Main = (a.State & 4) != 0; if (f.Id != "") l.Add(f);
            }
        }
        return l;
    }
    // A monitor can report a different ID on each of its ports, so the setting may hold several, separated by commas.
    static bool Same(Found f, string id) { return Has(id, f.Id); }
    public static bool Has(string ids, string one) { foreach (string s in ids.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) if (string.Equals(s.Trim(), one, StringComparison.OrdinalIgnoreCase)) return true; return false; }
    public static string Turn(string ids, string one) { List<string> l = new List<string>(ids.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries)); if (l.RemoveAll(delegate(string s) { return string.Equals(s.Trim(), one, StringComparison.OrdinalIgnoreCase); }) == 0) l.Add(one); return string.Join(",", l.ToArray()); }
    // Connected, whether or not the desktop is shown on it.
    public static bool Here(string id) { if (id == "") return false; foreach (Found f in Monitors()) if (Same(f, id)) return true; return false; }
    static string Used(string id) { foreach (Found f in Monitors()) if (f.Used && Same(f, id)) return f.Dev; return null; }
    // True if this computer has no other screen. Windows cannot switch off the last one, so its signal is paused instead.
    public static bool Only(string id) { foreach (Found f in Monitors()) if (f.Used && !Same(f, id)) return false; return true; }
    public static List<string[]> List() { List<string[]> l = new List<string[]>(); foreach (Found f in Monitors()) { bool dup = false; foreach (string[] q in l) if (q[0] == f.Id) dup = true; if (!dup) l.Add(new string[] { f.Id, f.Text + " (" + f.Id + ")" }); } return l; }

    // First guess at the shared monitor: the only one, or the first that answers on the display cable. Built-in laptop screens do not answer.
    public static string Learn()
    {
        List<string[]> l = List(); if (l.Count == 1) return l[0][0]; string got = "";
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, ref Native.R r, IntPtr d)
        {
            uint n, len; if (got != "" || !Native.GetNumberOfPhysicalMonitorsFromHMONITOR(m, out n) || n == 0) return true; Native.Phys[] a = new Native.Phys[n]; if (!Native.GetPhysicalMonitorsFromHMONITOR(m, n, a)) return true;
            bool ok = false; foreach (Native.Phys p in a) { if (Native.GetCapabilitiesStringLength(p.H, out len) && len > 0) ok = true; Native.DestroyPhysicalMonitor(p.H); } if (!ok) return true;
            Native.MonInfo i = new Native.MonInfo(); i.Size = Marshal.SizeOf(typeof(Native.MonInfo)); if (Native.GetMonitorInfo(m, ref i)) foreach (Found f in Monitors()) if (f.Used && f.Dev == i.Dev) got = f.Id; return true;
        }, IntPtr.Zero);
        return got;
    }

    // Brightness of the shared monitor in percent, over the display cable (DDC/CI code 0x10). Pass -1 to only read it.
    // Returns the value the monitor reports afterwards, or -1 if it does not answer. It can take a moment, so keep it off the window thread.
    static readonly object cable = new object();
    public static int Bright(string id, int set)
    {
        int got = -1; if (id == "") return got; lock (cable) Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, ref Native.R r, IntPtr d)
        {
            Native.MonInfo i = new Native.MonInfo(); i.Size = Marshal.SizeOf(typeof(Native.MonInfo)); if (!Native.GetMonitorInfo(m, ref i)) return true; bool ours = false; foreach (Found f in Monitors()) if (f.Used && f.Dev == i.Dev && Same(f, id)) ours = true; if (!ours) return true;
            uint n; if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(m, out n) || n == 0) return true; Native.Phys[] a = new Native.Phys[n]; if (!Native.GetPhysicalMonitorsFromHMONITOR(m, n, a)) return true;
            foreach (Native.Phys p in a) { if (got < 0) got = Level(p.H, set); Native.DestroyPhysicalMonitor(p.H); } return true;
        }, IntPtr.Zero);
        return got;
    }
    static int Level(IntPtr h, int set)
    {
        uint now, max; if (!Read(h, out now, out max)) return -1;
        if (set >= 0) { if (!Native.SetVCPFeature(h, 0x10, (uint)Math.Round(Math.Min(100, set) * max / 100.0))) return -1; Thread.Sleep(60); if (!Read(h, out now, out max)) return -1; }
        return (int)Math.Round(now * 100.0 / max);
    }
    static bool Read(IntPtr h, out uint now, out uint max) { uint type; now = max = 0; for (int i = 0; i < 3; i++) { if (Native.GetVCPFeatureAndVCPFeatureReply(h, 0x10, out type, out now, out max) && max > 0) return true; Thread.Sleep(60); } return false; }

    static Native.DevMode New() { Native.DevMode m = new Native.DevMode(); m.Size = (short)Marshal.SizeOf(typeof(Native.DevMode)); return m; }
    // "width,height,rate,x,y" of the monitor while it is in use, or null
    public static string Mode(string id) { string dev = Used(id); if (dev == null) return null; Native.DevMode m = New(); return Native.EnumDisplaySettingsEx(dev, -1, ref m, 0) ? string.Join(",", new string[] { m.W.ToString(), m.H.ToString(), m.Hz.ToString(), m.X.ToString(), m.Y.ToString() }) : null; }
    const uint Store = 0x10000001; // write to the registry, apply later
    static int Apply() { return Native.ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero); }
    public static bool Detach(string id)
    {
        string dev = Used(id); if (dev == null) return true; Native.DevMode m = New(); m.Fields = 0x20 | 0x80000 | 0x100000; return Native.ChangeDisplaySettingsEx(dev, ref m, IntPtr.Zero, Store, IntPtr.Zero) == 0 && Apply() == 0;
    }
    public static bool Attach(string id, string mode)
    {
        if (Used(id) != null) return true; int right = 0; string dev = null; foreach (Found f in Monitors()) { if (f.Main && f.Used) { Native.DevMode p = New(); if (Native.EnumDisplaySettingsEx(f.Dev, -1, ref p, 0)) right = p.X + p.W; } if (dev == null && Same(f, id)) dev = f.Dev; } if (dev == null) return false;
        int[] v = new int[5]; string[] s = (mode ?? "").Split(','); bool saved = s.Length == 5; for (int i = 0; saved && i < 5; i++) saved = int.TryParse(s[i], out v[i]);
        Native.DevMode best = New(), t = New(); long area = -1; for (int k = 0; Native.EnumDisplaySettingsEx(dev, k, ref t, 0); k++) { long z = saved && t.W == v[0] && t.H == v[1] ? long.MaxValue / 2 - Math.Abs(t.Hz - v[2]) : (long)t.W * t.H * 1000 + t.Hz; if (z > area) { area = z; best = t; } } if (area < 0) return false;
        best.X = saved ? v[3] : right; best.Y = saved ? v[4] : 0; best.Fields = 0x20 | 0x40000 | 0x80000 | 0x100000 | 0x400000; return Native.ChangeDisplaySettingsEx(dev, ref best, IntPtr.Zero, Store, IntPtr.Zero) == 0 && Apply() == 0;
    }
    static void Power(IntPtr h, int v) { Native.SendMessageTimeout(h, 0x112, new IntPtr(0xF170), new IntPtr(v), 2, 400, IntPtr.Zero); }
    static void Wake(IntPtr h) { Native.mouse_event(1, 2, 0, 0, UIntPtr.Zero); Thread.Sleep(120); Native.mouse_event(1, -2, 0, 0, UIntPtr.Zero); Power(h, -1); }
    // Keeps the screen signal off long enough for the monitor to move to its other cable, then turns it on again.
    // Without the last step the monitor would find a dark computer when it is handed back.
    public static void Pause(IntPtr h) { for (int i = 0; i < 16; i++) { Power(h, 2); Thread.Sleep(500); } Wake(h); }
}
class Theme
{
    public string Id, Name; public Color A, B, Back, Text;
    static Color C(int v) { return Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255); }
    static Theme T(string n, int a, int b, int back, int text) { return new Theme { Id = n.ToLowerInvariant(), Name = n, A = C(a), B = C(b), Back = C(back), Text = C(text) }; }
    public static readonly Theme[] All = {
        T("Dusk", 0x8E44F0, 0xFF7A1A, 0x17141F, 0xF4F0FF), T("Neon", 0x00D5FF, 0xFF2E93, 0x0B0F1A, 0xE8FBFF), T("Lava", 0xE5261F, 0xFFB01F, 0x1C0F0D, 0xFFEDE6), T("Ocean", 0x2563EB, 0x14B8A6, 0x0B1724, 0xE6F4FF),
        T("Toxic", 0x84CC16, 0x9333EA, 0x10160B, 0xF1FFE0), T("Candy", 0xF472B6, 0x34D399, 0xFFF4FA, 0x5B2A45), T("Gold", 0xD4A017, 0x8A8F98, 0x14130F, 0xFFF6DC), T("Ice", 0x38BDF8, 0x818CF8, 0xF3F9FF, 0x1E3A5F),
        T("Sunset", 0xDB2777, 0xFB923C, 0x24101F, 0xFFEAF4), T("Forest", 0x15803D, 0xB45309, 0x0F1A12, 0xEAF7EC), T("Cyber", 0xFACC15, 0x06B6D4, 0x111111, 0xFFFBE0), T("Mono", 0x52525B, 0xA1A1AA, 0xFAFAFA, 0x27272A) };
    public static Theme Find(Settings s)
    {
        if (s.Theme == "custom") { Theme d = All[0]; return new Theme { Id = "custom", Name = "Custom", A = Color.FromArgb(s.ColorA), B = Color.FromArgb(s.ColorB), Back = d.Back, Text = d.Text }; }
        foreach (Theme t in All) if (t.Id == s.Theme) return t; return All[0];
    }
}

class Settings
{
    public string Theme = "dusk", Side = "a", NameA = "Laptop", NameB = "Desktop", Monitor = "", Helper = "", Send = "", Mode = ""; public int Size = 100, X = int.MinValue, Y = 0, ColorA = unchecked((int)0xFF8E44F0), ColorB = unchecked((int)0xFFFF7A1A); public bool Docked = true, Top, Away;
    static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenDisplayHop"); } }
    static string File_ { get { return Path.Combine(Dir, "settings.ini"); } }
    static int Num(string v, int d) { int n; return v.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? (int.TryParse(v.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n) ? n : d) : (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : d); }
    public bool Put(string k, string v)
    {
        switch (k.ToLowerInvariant())
        {
            case "theme": Theme = v.ToLowerInvariant(); break; case "side": Side = v.ToLowerInvariant() == "b" ? "b" : "a"; break; case "namea": NameA = v; break; case "nameb": NameB = v; break;
            case "monitor": Monitor = v; break; case "helper": Helper = v; break; case "send": Send = v; break; case "mode": Mode = v; break;
            case "size": Size = Math.Max(70, Math.Min(200, Num(v, 100))); break; case "x": X = Num(v, X); break; case "y": Y = Num(v, Y); break; case "colora": ColorA = Num(v, ColorA); break; case "colorb": ColorB = Num(v, ColorB); break;
            case "docked": Docked = v == "1"; break; case "top": Top = v == "1"; break; case "away": Away = v == "1"; break; default: return false;
        }
        return true;
    }
    public static Settings Load()
    {
        Settings s = new Settings(); try { foreach (string l in File.ReadAllLines(File_)) { int i = l.IndexOf('='); if (i > 0) s.Put(l.Substring(0, i).Trim(), l.Substring(i + 1).Trim()); } } catch (IOException) { } catch (UnauthorizedAccessException) { } return s;
    }
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir); File.WriteAllLines(File_, new string[] { "theme=" + Theme, "side=" + Side, "namea=" + NameA, "nameb=" + NameB, "monitor=" + Monitor, "helper=" + Helper, "send=" + Send, "mode=" + Mode,
                "size=" + Size, "x=" + X.ToString(CultureInfo.InvariantCulture), "y=" + Y.ToString(CultureInfo.InvariantCulture), "colora=" + ColorA.ToString(CultureInfo.InvariantCulture), "colorb=" + ColorB.ToString(CultureInfo.InvariantCulture), "docked=" + (Docked ? 1 : 0), "top=" + (Top ? 1 : 0), "away=" + (Away ? 1 : 0) });
        }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

static class Art
{
    public static GraphicsPath Round(RectangleF r, float d) { GraphicsPath p = new GraphicsPath(); d = Math.Min(d, Math.Min(r.Width, r.Height)); p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p; }
    public static Color Mix(Color a, Color b, double t) { t = Math.Max(0, Math.Min(1, t)); return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }
    static Color Ink(Color c) { return c.R * 0.299 + c.G * 0.587 + c.B * 0.114 > 165 ? Color.FromArgb(255, 24, 24, 27) : Color.White; }
    public static void Screen(Graphics g, RectangleF r, Color c)
    {
        float w = Math.Max(1.4f, r.Width * 0.11f); using (Pen p = new Pen(c, w)) using (SolidBrush b = new SolidBrush(c)) using (GraphicsPath q = Round(new RectangleF(r.X + w / 2, r.Y + w / 2, r.Width - w, r.Height * 0.70f - w), r.Width * 0.22f))
        { g.DrawPath(p, q); g.FillRectangle(b, r.X + r.Width / 2 - w / 2, r.Y + r.Height * 0.68f, w, r.Height * 0.20f); g.FillRectangle(b, r.X + r.Width * 0.27f, r.Y + r.Height * 0.86f, r.Width * 0.46f, w); }
    }
    static void Label(Graphics g, string s, RectangleF r, float px, Color c)
    {
        using (StringFormat f = new StringFormat(StringFormat.GenericTypographic)) using (SolidBrush b = new SolidBrush(c))
        {
            f.Alignment = StringAlignment.Center; f.LineAlignment = StringAlignment.Center; f.FormatFlags = StringFormatFlags.NoWrap; f.Trimming = StringTrimming.EllipsisCharacter;
            for (; ; px *= 0.94f) using (Font t = new Font("Segoe UI Semibold", px, GraphicsUnit.Pixel)) { if (px > 7 && g.MeasureString(s, t, 9999, f).Width > r.Width) continue; g.DrawString(s, t, b, r, f); return; }
        }
    }
    public const int W = 158, H = 40, Pad = 7, Note = 26, Bar = 28, TrackX = 28, TrackW = 86;
    // pos: 0 = first computer, 1 = second. busy: 0..1 sweep, or -1. light: brightness 0..100, -1 = not answering, -2 = no slider.
    public static Bitmap Switch(Theme t, Settings s, double pos, double hot, double busy, string note, float k, int light)
    {
        int w = (int)Math.Ceiling((W + 2 * Pad) * k), h = (int)Math.Ceiling((H + 2 * Pad + Note + Bar) * k); Bitmap m = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(m))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = TextRenderingHint.AntiAlias; g.ScaleTransform(k, k); g.TranslateTransform(Pad, Pad + Note);
            for (int i = 5; i > 0; i--) using (SolidBrush b = new SolidBrush(Color.FromArgb(13, 0, 0, 0))) using (GraphicsPath q = Round(new RectangleF(-i, -i + 2, W + 2 * i, H + 2 * i), 99)) g.FillPath(b, q);
            RectangleF all = new RectangleF(0, 0, W, H); Color act = Mix(t.A, t.B, pos);
            using (GraphicsPath q = Round(all, 99))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(0, -1, W, H + 2), Mix(t.Back, Color.White, 0.10), t.Back, 90f)) g.FillPath(b, q);
                using (Pen p = new Pen(Color.FromArgb((int)(90 + 110 * hot), Mix(act, t.Text, 0.15)), 1.2f)) g.DrawPath(p, q);
            }
            float kw = W / 2f - 3, x = 3 + (float)pos * (W / 2f - 3); RectangleF knob = new RectangleF(x, 3, kw, H - 6);
            using (GraphicsPath q = Round(knob, 99))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(knob.X, knob.Y - 1, knob.Width, knob.Height + 2), Mix(act, Color.White, 0.22 + 0.10 * hot), Mix(act, Color.Black, 0.12), 90f)) g.FillPath(b, q);
                if (busy >= 0) { GraphicsState z = g.Save(); g.SetClip(q); float sx = knob.X - 30 + (float)busy * (knob.Width + 30); using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(sx - 1, 0, 32, H), Color.Transparent, Color.Transparent, 0f)) { ColorBlend cb = new ColorBlend(); cb.Colors = new Color[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(130, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) }; cb.Positions = new float[] { 0, 0.5f, 1 }; b.InterpolationColors = cb; g.FillRectangle(b, sx, 0, 30, H); } g.Restore(z); }
                using (Pen p = new Pen(Color.FromArgb(70, 255, 255, 255), 1f)) g.DrawPath(p, q);
            }
            for (int i = 0; i < 2; i++)
            {
                double on = i == 0 ? 1 - pos : pos; Color c = Mix(Color.FromArgb(150, t.Text), Ink(act), on); float bx = 3 + i * (W / 2f - 3);
                Screen(g, new RectangleF(bx + 9, H / 2f - 6.5f, 14, 14), c); Label(g, i == 0 ? s.NameA : s.NameB, new RectangleF(bx + 26, 0, kw - 34, H - 1), 12.5f, c);
            }
            if (light > -2)
            {
                RectangleF r = new RectangleF(0, H + 7, W, Bar - 6); float cy = r.Y + r.Height / 2; Color dim = Color.FromArgb(70, t.Text);
                using (GraphicsPath q = Round(r, 99)) using (SolidBrush b = new SolidBrush(t.Back)) using (Pen p = new Pen(Color.FromArgb(110, Mix(act, t.Text, 0.15)), 1f)) { g.FillPath(b, q); g.DrawPath(p, q); }
                if (light < 0) Label(g, "Waiting for the monitor", new RectangleF(10, r.Y, W - 20, r.Height - 1), 10.5f, Color.FromArgb(170, t.Text));
                else
                {
                    using (SolidBrush b = new SolidBrush(t.Text)) using (Pen p = new Pen(t.Text, 1.2f)) { g.FillEllipse(b, 11.5f, cy - 2.5f, 5, 5); for (int i = 0; i < 8; i++) { double z = i * Math.PI / 4; float cx = (float)Math.Cos(z), sy = (float)Math.Sin(z); g.DrawLine(p, 14 + cx * 4.2f, cy + sy * 4.2f, 14 + cx * 6f, cy + sy * 6f); } }
                    float x2 = TrackX + TrackW * light / 100f; using (Pen a = new Pen(dim, 4)) using (Pen b = new Pen(act, 4)) { a.StartCap = a.EndCap = b.StartCap = b.EndCap = LineCap.Round; g.DrawLine(a, TrackX, cy, TrackX + TrackW, cy); if (light > 0) g.DrawLine(b, TrackX, cy, x2, cy); }
                    using (SolidBrush b = new SolidBrush(t.Text)) g.FillEllipse(b, x2 - 5, cy - 5, 10, 10); Label(g, light + "%", new RectangleF(TrackX + TrackW + 7, r.Y, W - TrackX - TrackW - 12, r.Height - 1), 10.5f, t.Text);
                }
            }
            if (!string.IsNullOrEmpty(note))
            {
                RectangleF r = new RectangleF(-2, -Note, W + 4, Note - 5); using (GraphicsPath q = Round(r, 12)) using (SolidBrush b = new SolidBrush(Color.FromArgb(238, t.Back))) using (Pen p = new Pen(Color.FromArgb(120, act), 1f)) { g.FillPath(b, q); g.DrawPath(p, q); }
                Label(g, note, new RectangleF(r.X + 6, r.Y, r.Width - 12, r.Height - 1), 11f, t.Text);
            }
        }
        return m;
    }
    public static Bitmap IconArt(Color c, int z)
    {
        Bitmap m = new Bitmap(z, z, PixelFormat.Format32bppArgb); using (Graphics g = Graphics.FromImage(m))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; float u = z / 32f; RectangleF r = new RectangleF(u, u, z - 2 * u, z - 2 * u);
            using (GraphicsPath q = Round(r, 14 * u)) using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(0, -1, z, z + 2), Mix(c, Color.White, 0.25), Mix(c, Color.Black, 0.12), 90f)) g.FillPath(b, q);
            Screen(g, new RectangleF(7 * u, 8 * u, 18 * u, 18 * u), Ink(c));
        }
        return m;
    }
    public static Bitmap Pair(Theme t, int z) { Bitmap m = new Bitmap(z, z, PixelFormat.Format32bppArgb); using (Graphics g = Graphics.FromImage(m)) using (SolidBrush a = new SolidBrush(t.A)) using (SolidBrush b = new SolidBrush(t.B)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.FillPie(a, 1, 1, z - 3, z - 3, 90, 180); g.FillPie(b, 1, 1, z - 3, z - 3, 270, 180); } return m; }
}

class Inbox : NativeWindow
{
    public const string Name = "OpenDisplayHop.Inbox"; readonly uint msg; readonly Action<int> go;
    public Inbox(uint m, Action<int> a) { msg = m; go = a; CreateParams c = new CreateParams(); c.Caption = Name; CreateHandle(c); }
    protected override void WndProc(ref Message m) { if (msg != 0 && m.Msg == (int)msg) go((int)m.WParam); else base.WndProc(ref m); }
}

class Widget : Form
{
    Settings cfg; Theme theme; readonly NotifyIcon tray = new NotifyIcon(); readonly ContextMenuStrip menu = new ContextMenuStrip(); readonly System.Windows.Forms.Timer frame = new System.Windows.Forms.Timer(), poll = new System.Windows.Forms.Timer(), away = new System.Windows.Forms.Timer(); readonly Inbox inbox;
    bool here, busy, hover, down, moved; double pos, hot; string note = ""; DateTime noteEnd, last = DateTime.UtcNow, sweep; Point grab; float k; Icon icon;

    public Widget(Settings s, uint msg)
    {
        cfg = s; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Text = "OpenDisplayHop"; theme = Theme.Find(s);
        IntPtr dc = Native.GetDC(IntPtr.Zero); dpi = Native.GetDeviceCaps(dc, 88) / 96f; Native.ReleaseDC(IntPtr.Zero, dc); k = dpi * s.Size / 100f;
        inbox = new Inbox(msg, Command); menu.Opening += delegate { BuildMenu(); Light(-1); }; tray.ContextMenuStrip = menu; tray.MouseClick += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { if (cfg.Docked) Pop(); else Dock(true); } };
        menu.BackColor = Color.FromArgb(28, 26, 34); menu.ForeColor = Color.White; menu.Renderer = new Dark(); menu.ShowImageMargin = true;
        away.Interval = 100; away.Tick += delegate { Away(); }; frame.Interval = 16; frame.Tick += delegate { Step(); }; poll.Interval = 1500; poll.Tick += delegate { Check(); if (here && !busy && bright < 0 && tries > 0) { tries--; Light(-1); } }; SystemEvents.DisplaySettingsChanged += Changed;
        here = Shared.Here(cfg.Monitor); pos = Target(); SetTray(); tray.Visible = true; poll.Start(); if (cfg.Monitor == "") Learn();
    }
    readonly float dpi;
    protected override CreateParams CreateParams { get { CreateParams c = base.CreateParams; c.ExStyle |= 0x80000 | 0x80 | 0x08000000; return c; } }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override void OnShown(EventArgs e) { base.OnShown(e); Place(); Draw(); Layer(); }

    // Which side of the switch is lit: the computer that has the monitor now.
    bool OnB { get { return here == (cfg.Side == "b"); } }
    double Target() { return OnB ? 1 : 0; }
    string Other { get { return cfg.Side == "b" ? cfg.NameA : cfg.NameB; } }
    string Mine { get { return cfg.Side == "b" ? cfg.NameB : cfg.NameA; } }

    void Changed(object o, EventArgs e) { if (IsHandleCreated) BeginInvoke((MethodInvoker)delegate { Check(); Place(); Draw(); if (cfg.Monitor == "") Learn(); }); }
    void Check() { bool h = Shared.Here(cfg.Monitor); if (h && !busy) { string m = Shared.Mode(cfg.Monitor); if (m != null && (m != cfg.Mode || cfg.Away)) { cfg.Mode = m; cfg.Away = false; cfg.Save(); } else if (m == null && (!here || cfg.Away)) Shared.Attach(cfg.Monitor, cfg.Mode); } if (h == here) { if (Visible) Layer(); return; } here = h; bright = -1; tries = 8; Light(-1); SetTray(); if (!busy) Say("On " + (OnB ? cfg.NameB : cfg.NameA), 3); Run(); }
    void Learn()
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            string id = Shared.Learn(); if (id == "") return; try { BeginInvoke((MethodInvoker)delegate { cfg.Monitor = id; cfg.Save(); Check(); }); } catch (InvalidOperationException) { }
        });
    }
    void SetTray()
    {
        using (Bitmap b = Art.IconArt(OnB ? theme.B : theme.A, 32)) { Icon n = Icon.FromHandle(b.GetHicon()); tray.Icon = n; if (icon != null) { Native.DestroyIcon(icon.Handle); icon.Dispose(); } icon = n; }
        string t = "OpenDisplayHop: monitor is on " + (OnB ? cfg.NameB : cfg.NameA); tray.Text = t.Length > 63 ? t.Substring(0, 63) : t;
    }

    // ---- switching ----
    public void Hop()
    {
        if (busy) return; busy = true; sweep = DateTime.UtcNow; bool had = here; IntPtr win = Handle; string id = cfg.Monitor, helper = cfg.Helper, send = cfg.Send, other = Other, mine = Mine, mode = Shared.Mode(id) ?? cfg.Mode; cfg.Mode = mode; if (had) { cfg.Away = true; cfg.Save(); } Say(had ? "Switching to " + other : "Asking " + other, 60); Run();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string end;
            if (id == "") end = "No switchable monitor found";
            else if (had)
            {
                if (send != "") end = RunCommand(send) ? "On " + other : "The send command failed";
                else if (Shared.Only(id)) { Shared.Pause(win); end = "Sent to " + other; }
                else if (!Shared.Detach(id)) end = "Windows refused, try Win+P";
                else { end = null; for (int i = 0; i < 60 && end == null; i++) { Thread.Sleep(250); if (!Shared.Here(id)) end = "On " + other; } if (end == null) { Shared.Attach(id, mode); end = "Is " + other + " awake?"; } }
            }
            else if (helper == "") end = "Press the switch on " + other;
            else
            {
                end = other + " did not answer"; RunCommand(helper);
                for (int i = 0; i < 160; i++) { if (Shared.Here(id)) { Thread.Sleep(700); Shared.Attach(id, mode); end = "On " + mine; break; } Thread.Sleep(250); }
            }
            try { BeginInvoke((MethodInvoker)delegate { busy = false; here = Shared.Here(cfg.Monitor); bright = -1; tries = 8; Light(-1); SetTray(); Say(end, 5); Run(); }); } catch (InvalidOperationException) { }
        });
    }
    // Optional commands from settings.ini, for displays that do not accept input commands or that need the other computer's help.
    static bool RunCommand(string s)
    {
        try { ProcessStartInfo p = new ProcessStartInfo("cmd.exe", "/d /s /c \"" + s + "\""); p.CreateNoWindow = true; p.UseShellExecute = false; using (Process r = Process.Start(p)) return r.WaitForExit(60000) && r.ExitCode == 0; } catch (System.ComponentModel.Win32Exception) { return false; }
    }

    // ---- brightness ----
    int bright = -1, want = -1, tries = 8; bool lighting, sliding; // right after a switch the monitor needs a moment, so reading is retried
    // Sets the brightness, or only reads it with -1. Fast changes are combined, so the wheel stays smooth.
    public void Light(int p)
    {
        if (busy || !here) return; if (p >= 0) { want = Math.Min(100, p); bright = want; Say("Brightness " + want + "%", 2); } if (lighting) return;
        lighting = true; int set = want; want = -1; string id = cfg.Monitor;
        ThreadPool.QueueUserWorkItem(delegate
        {
            int got = Shared.Bright(id, set);
            try { BeginInvoke((MethodInvoker)delegate { lighting = false; if (want >= 0) { int w = want; Light(w); return; } bright = got; Run(); if (set >= 0 && got < 0) Say("The monitor did not answer", 4); }); } catch (InvalidOperationException) { }
        });
    }
    int Lit { get { return !here || busy || (bright < 0 && tries == 0) ? -2 : bright; } } // no slider if the monitor never answers
    bool OnBar(Point p) { return Lit > -2 && p.Y >= (Art.Pad + Art.Note + Art.H + 5) * k; }
    void Slide(Point p) { int v = (int)Math.Round(((p.X / k - Art.Pad - Art.TrackX) / Art.TrackW) * 100); v = Math.Max(0, Math.Min(100, v)); if (bright >= 0 && v != bright) Light(v); }
    protected override void OnMouseWheel(MouseEventArgs e) { if (e.Delta == 0) return; if (bright < 0) Light(-1); else Light(Math.Max(0, bright + (e.Delta > 0 ? 5 : -5))); }

    void Command(int c) { if (c == 1) Quit(); else if (c == 2) Dock(false); else if (c == 3) Dock(true); else if (c == 4) Hop(); else if (c == 5) { Settings s = Settings.Load(); cfg = s; Restyle(); if (cfg.Monitor == "") Learn(); } else if (c == 6) Light(-1); }
    void Restyle() { theme = Theme.Find(cfg); k = dpi * cfg.Size / 100f; here = Shared.Here(cfg.Monitor); SetTray(); Place(); Dock(cfg.Docked); Layer(); Run(); }
    void Quit() { cfg.Save(); poll.Stop(); frame.Stop(); tray.Visible = false; SystemEvents.DisplaySettingsChanged -= Changed; Application.Exit(); }
    public new void Dock(bool on) { cfg.Docked = on; cfg.Save(); popup = false; away.Stop(); if (on) Hide(); else { if (!Visible) Show(); Place(); Draw(); Layer(); } }

    // ---- pop-up: in the tray the switch is hidden until the icon is clicked, and it leaves by itself ----
    bool popup; int popX, popY; DateTime popEnd, closed;
    int Ax { get { return popup ? popX : cfg.X; } } int Ay { get { return popup ? popY : cfg.Y; } }
    void Pop()
    {
        if (popup) { Unpop(); return; } if ((DateTime.UtcNow - closed).TotalMilliseconds < 350) return;
        Point p = Cursor.Position; Rectangle a = Screen.FromPoint(p).WorkingArea; popup = true; popX = Math.Max(a.Left, Math.Min(a.Right - Wd, p.X - Wd / 2)); popY = Math.Max(a.Top, Math.Min(a.Bottom - Ht, p.Y - Ht)); popEnd = DateTime.UtcNow.AddSeconds(5); tries = 8; Light(-1);
        Check(); pos = Target(); if (!Visible) Show(); Draw(); Layer(); away.Start();
    }
    void Unpop() { popup = false; away.Stop(); closed = DateTime.UtcNow; note = busy ? note : ""; if (cfg.Docked) Hide(); }
    void Away()
    {
        DateTime n = DateTime.UtcNow; if (!popup) { away.Stop(); return; } bool over = Bounds2.Contains(Cursor.Position); if (menu.Visible || busy || over || sliding || note != "") { if (popEnd < n.AddSeconds(1.5)) popEnd = n.AddSeconds(1.5); }
        if (n > popEnd || (!over && !sliding && !menu.Visible && Control.MouseButtons != MouseButtons.None)) Unpop();
    }

    // ---- window ----
    int Wd { get { return (int)Math.Ceiling((Art.W + 2 * Art.Pad) * k); } } int Ht { get { return (int)Math.Ceiling((Art.H + 2 * Art.Pad + Art.Note + Art.Bar) * k); } }
    void Place()
    {
        Rectangle r = Screen.PrimaryScreen.WorkingArea; if (cfg.X == int.MinValue) { cfg.X = r.Right - Wd - (int)(12 * k); cfg.Y = r.Bottom - Ht - (int)(6 * k); }
        Rectangle w = new Rectangle(cfg.X, cfg.Y, Wd, Ht); Rectangle a = Screen.FromRectangle(w).WorkingArea; if (!a.IntersectsWith(w)) a = r; cfg.X = Math.Max(a.Left, Math.Min(a.Right - Wd, cfg.X)); cfg.Y = Math.Max(a.Top, Math.Min(a.Bottom - Ht, cfg.Y));
    }
    // It stays on the desktop, behind open windows, unless "Keep on top" is chosen.
    void Layer() { if (!IsHandleCreated || menu.Visible) return; if (cfg.Top || popup) Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); else { Native.SetWindowPos(Handle, new IntPtr(-2), 0, 0, 0, 0, 0x13); Native.SetWindowPos(Handle, new IntPtr(1), 0, 0, 0, 0, 0x13); } }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }
        if (m.Msg == 0x46 && cfg != null && !cfg.Top && !popup) { int f = Marshal.ReadInt32(m.LParam, IntPtr.Size * 2 + 16); if ((f & 4) == 0 && Marshal.ReadIntPtr(m.LParam, IntPtr.Size) != new IntPtr(-2)) Marshal.WriteIntPtr(m.LParam, IntPtr.Size, new IntPtr(1)); }
        base.WndProc(ref m);
    }
    void Say(string s, double sec) { note = s; noteEnd = DateTime.UtcNow.AddSeconds(sec); Run(); }
    void Run() { if (!frame.Enabled) { last = DateTime.UtcNow; frame.Start(); } }
    void Step()
    {
        DateTime n = DateTime.UtcNow; double dt = Math.Min(0.05, (n - last).TotalSeconds); last = n; double t = Target(), h = hover ? 1 : 0; pos += (t - pos) * Math.Min(1, dt * 11); if (Math.Abs(t - pos) < 0.004) pos = t; hot += (h - hot) * Math.Min(1, dt * 14); if (Math.Abs(h - hot) < 0.02) hot = h;
        if (note != "" && n > noteEnd) note = ""; if (hover && !down && !Bounds2.Contains(Cursor.Position)) hover = false; if (Visible) Draw(); if (!busy && note == "" && pos == t && hot == h && !hover) frame.Stop();
    }
    Rectangle Bounds2 { get { return new Rectangle(Ax + (int)(Art.Pad * k), Ay + (int)((Art.Pad + Art.Note) * k), (int)(Art.W * k), (int)((Art.H + (Lit > -2 ? Art.Bar : 0)) * k)); } }
    void Draw()
    {
        if (!IsHandleCreated) return; double sw = busy ? ((DateTime.UtcNow - sweep).TotalSeconds % 1.1) / 1.1 : -1;
        using (Bitmap b = Art.Switch(theme, cfg, pos, hot, sw, note, k, Lit))
        {
            IntPtr scr = Native.GetDC(IntPtr.Zero), dc = Native.CreateCompatibleDC(scr), bmp = b.GetHbitmap(Color.FromArgb(0)), old = Native.SelectObject(dc, bmp);
            try { Native.P at = new Native.P(Ax, Ay), size = new Native.P(b.Width, b.Height), z = new Native.P(0, 0); Native.Blend f = new Native.Blend(); f.Alpha = 255; f.Format = 1; Native.UpdateLayeredWindow(Handle, scr, ref at, ref size, dc, ref z, 0, ref f, 2); }
            finally { Native.SelectObject(dc, old); Native.DeleteObject(bmp); Native.DeleteDC(dc); Native.ReleaseDC(IntPtr.Zero, scr); }
        }
    }

    // ---- mouse: click to switch, drag to move, drop on the taskbar to dock ----
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { if (OnBar(e.Location)) { sliding = true; Capture = true; Slide(e.Location); return; } down = true; moved = false; Point p = Cursor.Position; grab = new Point(p.X - cfg.X, p.Y - cfg.Y); Capture = true; } }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        Point p = Cursor.Position; if (!hover) { hover = true; Run(); } if (sliding) { Slide(e.Location); return; } if (!down || popup) return; int x = p.X - grab.X, y = p.Y - grab.Y; if (!moved && Math.Abs(x - cfg.X) + Math.Abs(y - cfg.Y) < 5) return; moved = true; cfg.X = x; cfg.Y = y; Draw();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right) { Native.SetForegroundWindow(inbox.Handle); menu.Show(Cursor.Position); return; } if (sliding) { sliding = false; Capture = false; return; } if (!down) return; down = false; Capture = false; Point p = Cursor.Position;
        if (!moved) { Hop(); return; } if (!Screen.FromPoint(p).WorkingArea.Contains(p)) { Place(); Dock(true); return; } Place(); cfg.Save(); Draw(); Layer();
    }

    // ---- menu ----
    ToolStripMenuItem Item(string t, bool on, EventHandler h) { ToolStripMenuItem i = new ToolStripMenuItem(t); i.ForeColor = Color.White; i.Checked = on; if (h != null) i.Click += h; return i; }
    void BuildMenu()
    {
        for (int i = menu.Items.Count - 1; i >= 0; i--) menu.Items[i].Dispose(); menu.Items.Clear();
        ToolStripMenuItem go = Item("Switch to " + (OnB ? cfg.NameA : cfg.NameB), false, delegate { Hop(); }); go.Font = new Font(menu.Font, FontStyle.Bold); go.Enabled = !busy; menu.Items.Add(go); menu.Items.Add(new ToolStripSeparator());
        ToolStripMenuItem br = Item(!here ? "Brightness (monitor is on " + Other + ")" : bright < 0 ? "Brightness (no answer from monitor)" : "Brightness: " + bright + "%", false, null); br.Enabled = here && !busy && bright >= 0;
        if (br.Enabled) foreach (int q in new int[] { 100, 75, 50, 30, 15, 0 }) { int v0 = q; br.DropDownItems.Add(Item(q + "%", bright == q, delegate { Light(v0); })); } menu.Items.Add(br);
        ToolStripMenuItem th = Item("Themes", false, null); foreach (Theme t in Theme.All) { string id = t.Id; ToolStripMenuItem i = Item(t.Name, cfg.Theme == id, delegate { cfg.Theme = id; Save(); }); if (!i.Checked) i.Image = Art.Pair(t, 16); th.DropDownItems.Add(i); }
        th.DropDownItems.Add(new ToolStripSeparator()); th.DropDownItems.Add(Item("Pick color for " + cfg.NameA + "...", false, delegate { Pick(true); })); th.DropDownItems.Add(Item("Pick color for " + cfg.NameB + "...", false, delegate { Pick(false); })); menu.Items.Add(th);
        ToolStripMenuItem sz = Item("Size", false, null); string[] n = { "Small", "Medium", "Large" }; int[] v = { 80, 100, 130 }; for (int j = 0; j < 3; j++) { int q = v[j]; sz.DropDownItems.Add(Item(n[j], cfg.Size == q, delegate { cfg.Size = q; Save(); })); } menu.Items.Add(sz);
        ToolStripMenuItem me = Item("This computer is", false, null); me.DropDownItems.Add(Item(cfg.NameA, cfg.Side != "b", delegate { cfg.Side = "a"; Save(); })); me.DropDownItems.Add(Item(cfg.NameB, cfg.Side == "b", delegate { cfg.Side = "b"; Save(); })); menu.Items.Add(me);
        ToolStripMenuItem mo = Item("Shared monitor", false, null); foreach (string[] q in Shared.List()) { string id = q[0]; mo.DropDownItems.Add(Item(q[1], Shared.Has(cfg.Monitor, id), delegate { cfg.Monitor = Shared.Turn(cfg.Monitor, id); Save(); })); } menu.Items.Add(mo);
        foreach (ToolStripMenuItem d in new ToolStripMenuItem[] { br, th, sz, me, mo }) { ((ToolStripDropDownMenu)d.DropDown).BackColor = menu.BackColor; d.DropDown.Renderer = menu.Renderer; }
        menu.Items.Add(Item("Keep on top", cfg.Top, delegate { cfg.Top = !cfg.Top; Save(); })); menu.Items.Add(Item("Start with Windows", Program.GetAuto(), delegate { Program.SetAuto(!Program.GetAuto()); })); menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item(cfg.Docked ? "Keep on desktop" : "Dock to tray", false, delegate { Dock(!cfg.Docked); })); menu.Items.Add(Item("Exit", false, delegate { Quit(); }));
    }
    void Save() { cfg.Save(); Restyle(); }
    void Pick(bool a) { using (ColorDialog d = new ColorDialog()) { d.FullOpen = true; d.Color = a ? theme.A : theme.B; if (d.ShowDialog() != DialogResult.OK) return; if (cfg.Theme != "custom") { cfg.ColorA = theme.A.ToArgb(); cfg.ColorB = theme.B.ToArgb(); } if (a) cfg.ColorA = d.Color.ToArgb(); else cfg.ColorB = d.Color.ToArgb(); cfg.Theme = "custom"; Save(); } }

    class Dark : ToolStripProfessionalRenderer
    {
        class Table : ProfessionalColorTable
        {
            static readonly Color B = Color.FromArgb(28, 26, 34), S = Color.FromArgb(66, 58, 88);
            public override Color MenuItemSelected { get { return S; } } public override Color MenuItemSelectedGradientBegin { get { return S; } } public override Color MenuItemSelectedGradientEnd { get { return S; } } public override Color MenuItemBorder { get { return S; } } public override Color MenuBorder { get { return S; } }
            public override Color ToolStripDropDownBackground { get { return B; } } public override Color ImageMarginGradientBegin { get { return B; } } public override Color ImageMarginGradientMiddle { get { return B; } } public override Color ImageMarginGradientEnd { get { return B; } } public override Color SeparatorDark { get { return S; } } public override Color SeparatorLight { get { return B; } }
        }
        public Dark() : base(new Table()) { RoundedEdges = false; }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Color.White; base.OnRenderArrow(e); }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { using (Font f = new Font("Segoe UI Symbol", 10f)) TextRenderer.DrawText(e.Graphics, "\u2713", f, e.ImageRectangle, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); }
    }
}

static class Program
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool GetAuto() { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("OpenDisplayHop") != null; }
    public static void SetAuto(bool on) { using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey)) { if (on) k.SetValue("OpenDisplayHop", "\"" + Application.ExecutablePath + "\""); else k.DeleteValue("OpenDisplayHop", false); } }

    [STAThread]
    static int Main(string[] args)
    {
        string a = args.Length > 0 ? args[0].ToLowerInvariant().TrimStart('-', '/') : "";
        if (a == "render") { Render(args.Length > 1 ? args[1] : "."); return 0; }
        if (a == "autostart") { SetAuto(args.Length < 2 || args[1] != "off"); return 0; }
        uint msg = Native.RegisterWindowMessage("OpenDisplayHop.Command.1");
        // "brightness" prints the current percent, "brightness 40" sets it. Exit code 1: the monitor is not here or did not answer.
        if (a == "brightness")
        {
            int v = -1; if (args.Length > 1 && (!int.TryParse(args[1].TrimEnd('%'), NumberStyles.None, CultureInfo.InvariantCulture, out v) || v > 100)) return 2;
            string id = Settings.Load().Monitor; if (id == "") id = Shared.Learn(); int got = Shared.Bright(id, v); if (got < 0) return 1; Console.WriteLine(got); IntPtr w = Native.FindWindow(null, Inbox.Name); if (w != IntPtr.Zero) Native.PostMessage(w, msg, new IntPtr(6), IntPtr.Zero); return 0;
        }
        int c = Array.IndexOf(new string[] { "stop", "show", "dock", "switch", "set" }, a) + 1;
        if (c == 5) { Settings s = Settings.Load(); for (int i = 1; i < args.Length; i++) { int e = args[i].IndexOf('='); if (e < 1 || !s.Put(args[i].Substring(0, e), args[i].Substring(e + 1))) return 2; } s.Save(); }
        bool first; using (Mutex m = new Mutex(true, "Local\\OpenDisplayHop.One", out first))
        {
            if (!first) { Native.PostMessage(Native.FindWindow(null, Inbox.Name), msg, new IntPtr(c == 0 ? 2 : c), IntPtr.Zero); return 0; }
            if (c == 1 || c == 3 || c == 5) return 0;
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException); Application.ThreadException += delegate(object o, ThreadExceptionEventArgs e) { try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "opendisplayhop-errors.txt"), DateTime.Now.ToString("s") + " " + e.Exception + "\r\n"); } catch (IOException) { } };
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Settings cfg = Settings.Load();
            using (Widget w = new Widget(cfg, msg)) { IntPtr h = w.Handle; w.Light(-1); if (!cfg.Docked) w.Show(); if (c == 4) w.Hop(); Application.Run(); GC.KeepAlive(h); }
        }
        return 0;
    }

    // Draws the README pictures and the program icon. It never shows a real desktop.
    static void Render(string dir)
    {
        Directory.CreateDirectory(dir); Settings s = new Settings(); int n = Theme.All.Length, cw = 380, ch = 146; float k = 2f;
        using (Bitmap m = new Bitmap(cw * 3, ch * ((n + 2) / 3)))
        {
            using (Graphics g = Graphics.FromImage(m)) using (Font f = new Font("Segoe UI Semibold", 17, GraphicsUnit.Pixel))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAlias; g.Clear(Color.FromArgb(38, 36, 46)); for (int i = 0; i < n; i++) using (Bitmap b = Art.Switch(Theme.All[i], s, i % 2, 0, -1, "", k, -2)) { int x = i % 3 * cw + (cw - b.Width) / 2, y = i / 3 * ch; g.DrawImage(b, x, y - 38, b.Width, b.Height); g.DrawString(Theme.All[i].Name, f, Brushes.Gainsboro, x + 16, y + 112); }
            }
            m.Save(Path.Combine(dir, "themes.png"), ImageFormat.Png);
        }
        using (Bitmap m = new Bitmap(760, 226)) { using (Graphics g = Graphics.FromImage(m)) { g.Clear(Color.FromArgb(38, 36, 46)); using (Bitmap a = Art.Switch(Theme.All[0], s, 0, 0, -1, "", k, 40)) using (Bitmap b = Art.Switch(Theme.All[0], s, 1, 1, -1, "On Desktop", k, 75)) { g.DrawImage(a, 18, 10, a.Width, a.Height); g.DrawImage(b, 398, 10, b.Width, b.Height); } } m.Save(Path.Combine(dir, "switch.png"), ImageFormat.Png); }
        int[] z = { 16, 24, 32, 48, 256 }; using (FileStream o = File.Create(Path.Combine(dir, "app.ico"))) using (BinaryWriter w = new BinaryWriter(o))
        {
            List<byte[]> l = new List<byte[]>(); foreach (int q in z) using (Bitmap b = Art.IconArt(Theme.All[0].A, q)) using (MemoryStream t = new MemoryStream()) { b.Save(t, ImageFormat.Png); l.Add(t.ToArray()); }
            w.Write((short)0); w.Write((short)1); w.Write((short)z.Length); int at = 6 + 16 * z.Length; for (int i = 0; i < z.Length; i++) { w.Write((byte)(z[i] & 255)); w.Write((byte)(z[i] & 255)); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(l[i].Length); w.Write(at); at += l[i].Length; } foreach (byte[] b in l) w.Write(b);
        }
    }
}
