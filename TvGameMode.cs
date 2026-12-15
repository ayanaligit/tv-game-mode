// TV Game Mode
// While this app is open, the TV is the main display, so games open on it.
// Closing it (tray icon or Task Manager) puts the previous display layout back.
//
// The layout change is never saved to Windows' display database, so it cannot
// become permanent. A second, sleeping copy of the app ("guard") restores the
// layout if the first one is force-closed, and the other way round.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("TV Game Mode")]
[assembly: AssemblyProduct("TV Game Mode")]
[assembly: AssemblyVersion("1.0.0.0")]

public class DisplayLayout
{
    // Sizes and offsets of DISPLAYCONFIG_PATH_INFO and DISPLAYCONFIG_MODE_INFO.
    const int PathSize = 72, ModeSize = 64;
    const int PathSourceModeIndex = 12, PathTargetAdapter = 20, PathTargetId = 28, PathOutputType = 36;
    const int ModeX = 28, ModeY = 32;
    const int Hdmi = 5;

    const uint ActivePathsOnly = 2;
    const uint UseSupplied = 0x20, Apply_ = 0x80, AllowChanges = 0x400;
    const uint TopologyExtend = 0x4, UseSavedLayout = 0xF;

    [DllImport("user32.dll")]
    static extern int GetDisplayConfigBufferSizes(uint flags, out int paths, out int modes);
    [DllImport("user32.dll")]
    static extern int QueryDisplayConfig(uint flags, ref int pathCount, [Out] byte[] paths, ref int modeCount, [Out] byte[] modes, IntPtr topology);
    [DllImport("user32.dll")]
    static extern int SetDisplayConfig(int pathCount, byte[] paths, int modeCount, byte[] modes, uint flags);

    public byte[] Paths;
    public byte[] Modes;

    public int PathCount { get { return Paths.Length / PathSize; } }
    public int ModeCount { get { return Modes.Length / ModeSize; } }

    public static DisplayLayout Current()
    {
        // The layout can change between the two calls, so retry a few times.
        for (int attempt = 0; attempt < 5; attempt++)
        {
            int pathCount, modeCount;
            if (GetDisplayConfigBufferSizes(ActivePathsOnly, out pathCount, out modeCount) == 0)
            {
                byte[] paths = new byte[pathCount * PathSize];
                byte[] modes = new byte[modeCount * ModeSize];
                if (QueryDisplayConfig(ActivePathsOnly, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) == 0)
                {
                    Array.Resize(ref paths, pathCount * PathSize);
                    Array.Resize(ref modes, modeCount * ModeSize);
                    return new DisplayLayout { Paths = paths, Modes = modes };
                }
            }
            Thread.Sleep(200);
        }
        return null;
    }

    public static void Extend()
    {
        SetDisplayConfig(0, null, 0, null, TopologyExtend | Apply_);
    }

    int SourceMode(int path)
    {
        int index = BitConverter.ToInt32(Paths, path * PathSize + PathSourceModeIndex);
        return index >= 0 && index < ModeCount ? index * ModeSize : -1;
    }

    public bool IsPrimary(int path)
    {
        int mode = SourceMode(path);
        return mode >= 0 && BitConverter.ToInt32(Modes, mode + ModeX) == 0 && BitConverter.ToInt32(Modes, mode + ModeY) == 0;
    }

    // Identifies a physical output: graphics adapter + output number.
    public string OutputId(int path)
    {
        int start = path * PathSize;
        return BitConverter.ToInt64(Paths, start + PathTargetAdapter) + ":" + BitConverter.ToInt32(Paths, start + PathTargetId);
    }

    // The TV is the display that is not the main one; HDMI wins if there are several.
    public int FindTv()
    {
        int found = -1;
        for (int i = 0; i < PathCount; i++)
        {
            if (SourceMode(i) < 0 || IsPrimary(i)) continue;
            if (BitConverter.ToInt32(Paths, i * PathSize + PathOutputType) == Hdmi) return i;
            if (found < 0) found = i;
        }
        return found;
    }

    [DllImport("user32.dll")]
    static extern int DisplayConfigGetDeviceInfo(byte[] request);

    // The screen's own name, e.g. "HISENSE" (DISPLAYCONFIG_TARGET_DEVICE_NAME).
    public string ScreenName(int path)
    {
        byte[] request = new byte[420];
        BitConverter.GetBytes(2).CopyTo(request, 0); // 2 = get target name
        BitConverter.GetBytes(request.Length).CopyTo(request, 4);
        Array.Copy(Paths, path * PathSize + PathTargetAdapter, request, 8, 12);
        if (DisplayConfigGetDeviceInfo(request) != 0) return "";
        return System.Text.Encoding.Unicode.GetString(request, 36, 128).Split('\0')[0];
    }

    public int FindOutput(string id)
    {
        for (int i = 0; i < PathCount; i++)
            if (OutputId(i) == id) return i;
        return -1;
    }

    // Windows' main display is the one at position 0,0, so move everything to put it there.
    public DisplayLayout WithPrimary(int path)
    {
        DisplayLayout result = new DisplayLayout { Paths = (byte[])Paths.Clone(), Modes = (byte[])Modes.Clone() };
        int mode = SourceMode(path);
        int dx = BitConverter.ToInt32(Modes, mode + ModeX);
        int dy = BitConverter.ToInt32(Modes, mode + ModeY);
        for (int m = 0; m < Modes.Length; m += ModeSize)
        {
            if (BitConverter.ToInt32(Modes, m) != 1) continue; // 1 = source (desktop) mode
            BitConverter.GetBytes(BitConverter.ToInt32(Modes, m + ModeX) - dx).CopyTo(result.Modes, m + ModeX);
            BitConverter.GetBytes(BitConverter.ToInt32(Modes, m + ModeY) - dy).CopyTo(result.Modes, m + ModeY);
        }
        return result;
    }

    public bool Apply()
    {
        return SetDisplayConfig(PathCount, Paths, ModeCount, Modes, UseSupplied | Apply_ | AllowChanges) == 0;
    }

    public void Restore()
    {
        // If the old layout no longer fits (TV unplugged), use the one Windows has saved.
        if (!Apply()) SetDisplayConfig(0, null, 0, null, UseSavedLayout | Apply_);
    }

    public string Pack()
    {
        return Convert.ToBase64String(Paths) + "|" + Convert.ToBase64String(Modes);
    }

    public static DisplayLayout Unpack(string text)
    {
        string[] parts = text.Split('|');
        return new DisplayLayout { Paths = Convert.FromBase64String(parts[0]), Modes = Convert.FromBase64String(parts[1]) };
    }
}

public class TvGameMode : ApplicationContext
{
    const string Title = "TV Game Mode";

    readonly DisplayLayout original;
    readonly string tvId;
    readonly string tvName;
    readonly List<string> otherScreens = new List<string>();
    readonly string[] pcAudio;
    readonly System.Windows.Forms.Timer audioWait = new System.Windows.Forms.Timer();
    int audioTries;
    readonly Process guard;
    readonly Control ui = new Control();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly System.Windows.Forms.Timer recheck = new System.Windows.Forms.Timer();
    bool closing;

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length == 4 && args[0] == "--guard")
        {
            Guard(int.Parse(args[1]), DisplayLayout.Unpack(args[2]), args[3].Split('|'));
            return;
        }

        bool first;
        using (Mutex single = new Mutex(true, "TvGameMode.SingleInstance", out first))
        {
            Application.EnableVisualStyles();
            if (!first)
            {
                Say("TV Game Mode is already on.\n\nTo turn it off, right-click its icon near the clock.");
                return;
            }

            DisplayLayout original = DisplayLayout.Current();
            DisplayLayout layout = original;
            if (layout != null && layout.FindTv() < 0)
            {
                // The TV may be plugged in but set to "PC screen only" or "Duplicate".
                DisplayLayout.Extend();
                for (int i = 0; i < 10 && (layout == null || layout.FindTv() < 0); i++)
                {
                    Thread.Sleep(500);
                    layout = DisplayLayout.Current();
                }
            }
            if (layout == null || layout.FindTv() < 0)
            {
                Say("No TV found.\n\nConnect the HDMI cable, turn the TV on, then open TV Game Mode again.");
                return;
            }

            Application.Run(new TvGameMode(original, layout));
        }
    }

    static void Say(string text)
    {
        MessageBox.Show(text, Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // Sleeps until the main copy ends without cleaning up, then restores the layout.
    static void Guard(int mainPid, DisplayLayout original, string[] pcAudio)
    {
        try
        {
            using (Process main = Process.GetProcessById(mainPid)) main.WaitForExit();
        }
        catch (ArgumentException) { } // already gone
        original.Restore();
        TvAudio.Use(pcAudio);
    }

    TvGameMode(DisplayLayout original, DisplayLayout layout)
    {
        this.original = original;
        int tv = layout.FindTv();
        tvId = layout.OutputId(tv);
        tvName = layout.ScreenName(tv);
        for (int i = 0; i < layout.PathCount; i++)
            if (i != tv) otherScreens.Add(layout.ScreenName(i));
        pcAudio = TvAudio.PcDefaults(TvAudio.FindTv(tvName, otherScreens),
            System.IO.Path.Combine(Application.StartupPath, "pc-audio.txt"));
        IntPtr handle = ui.Handle; // creates the window used to get back onto this thread

        ProcessStartInfo start = new ProcessStartInfo(Application.ExecutablePath,
            "--guard " + Process.GetCurrentProcess().Id + " \"" + original.Pack() + "\" \"" + string.Join("|", pcAudio) + "\"");
        start.UseShellExecute = false;
        guard = new Process { StartInfo = start, EnableRaisingEvents = true, SynchronizingObject = ui };
        guard.Exited += delegate { Close(); };
        guard.Start();

        tray.Icon = DrawIcon();
        tray.Text = "TV Game Mode is on";
        tray.ContextMenuStrip = new ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("Turn off and go back to PC monitor", null, delegate { Close(); });
        tray.Visible = true;

        recheck.Interval = 3000;
        recheck.Tick += delegate { Recheck(); };
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;

        audioWait.Interval = 1000;
        audioWait.Tick += delegate { SwitchAudio(); };

        if (layout.WithPrimary(tv).Apply())
        {
            audioWait.Start();
        }
        else
        {
            Say("Windows refused to switch to the TV. Nothing has been changed.");
            ui.BeginInvoke((MethodInvoker)Close);
        }
    }

    // The TV's sound output can take a few seconds to appear, so look once a
    // second for up to 20 seconds, then stop.
    void SwitchAudio()
    {
        string tvAudio = TvAudio.FindTv(tvName, otherScreens);
        if (tvAudio != null)
        {
            audioWait.Stop();
            TvAudio.Use(new string[] { tvAudio, tvAudio, tvAudio });
        }
        else if (++audioTries >= 20)
        {
            audioWait.Stop();
            tray.Text = "TV Game Mode is on (TV sound not found)";
        }
    }

    void OnDisplayChanged(object sender, EventArgs e)
    {
        if (closing) return;
        ui.BeginInvoke((MethodInvoker)delegate { if (!closing) { recheck.Stop(); recheck.Start(); } });
    }

    // Runs once, 3 seconds after a display change: closes if the TV is gone, and
    // puts the TV back as main if a fullscreen game reset the layout on exit.
    void Recheck()
    {
        recheck.Stop();
        DisplayLayout now = DisplayLayout.Current();
        if (now == null) return;
        int tv = now.FindOutput(tvId);
        if (tv < 0) Close();
        else if (!now.IsPrimary(tv)) now.WithPrimary(tv).Apply();
    }

    void Close()
    {
        if (closing) return;
        closing = true;
        recheck.Stop();
        audioWait.Stop();
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        tray.Visible = false;
        original.Restore();
        TvAudio.Use(pcAudio);
        try { guard.Kill(); } catch (Exception) { } // already ended
        ExitThread();
    }

    static Icon DrawIcon()
    {
        using (Bitmap picture = new Bitmap(32, 32))
        using (Graphics g = Graphics.FromImage(picture))
        {
            g.FillRectangle(Brushes.White, 1, 4, 30, 20);
            g.FillRectangle(Brushes.DodgerBlue, 4, 7, 24, 14);
            g.FillRectangle(Brushes.White, 9, 26, 14, 3);
            return Icon.FromHandle(picture.GetHicon());
        }
    }
}
