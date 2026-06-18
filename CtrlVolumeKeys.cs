using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class CtrlVolumeKeys
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int VK_CONTROL = 0x11;
    private const int VK_LCONTROL = 0xA2;
    private const int VK_RCONTROL = 0xA3;
    private const int VK_ADD = 0x6B;
    private const int VK_SUBTRACT = 0x6D;
    private const byte VK_VOLUME_UP = 0xAF;
    private const byte VK_VOLUME_DOWN = 0xAE;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    private static readonly string LogPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "CtrlVolumeKeys.log");
    private static readonly LowLevelKeyboardProc Callback = HookCallback;
    private static IntPtr hookId = IntPtr.Zero;
    private static VolumeOverlay overlay;

    [STAThread]
    private static void Main()
    {
        bool createdNew;
        using (var mutex = new Mutex(true, "Local\\CtrlVolumeKeys.WithOverlay", out createdNew))
        {
            if (!createdNew)
                return;

            StopOldVersion();
            Application.EnableVisualStyles();
            overlay = new VolumeOverlay();
            hookId = SetHook(Callback);
            Log(hookId == IntPtr.Zero
                ? "Hook failed: " + Marshal.GetLastWin32Error()
                : "Started with volume overlay");

            if (hookId == IntPtr.Zero)
                return;

            Application.Run();
            UnhookWindowsHookEx(hookId);
        }
    }

    private static void StopOldVersion()
    {
        foreach (Process process in Process.GetProcessesByName("CtrlVolumeKeysApp"))
        {
            try { process.Kill(); }
            catch { }
        }
    }

    private static IntPtr SetHook(LowLevelKeyboardProc proc)
    {
        using (Process process = Process.GetCurrentProcess())
        using (ProcessModule module = process.MainModule)
        {
            return SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(module.ModuleName), 0);
        }
    }

    private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && ((int)wParam == WM_KEYDOWN || (int)wParam == WM_SYSKEYDOWN))
        {
            int key = Marshal.ReadInt32(lParam);
            bool ctrlDown = IsKeyDown(VK_CONTROL) || IsKeyDown(VK_LCONTROL) || IsKeyDown(VK_RCONTROL);

            if (ctrlDown && key == VK_ADD)
            {
                SendKey(VK_VOLUME_UP);
                overlay.ShowChange(true);
                Log("Volume up");
                return (IntPtr)1;
            }

            if (ctrlDown && key == VK_SUBTRACT)
            {
                SendKey(VK_VOLUME_DOWN);
                overlay.ShowChange(false);
                Log("Volume down");
                return (IntPtr)1;
            }
        }

        return CallNextHookEx(hookId, nCode, wParam, lParam);
    }

    private static bool IsKeyDown(int key)
    {
        return (GetAsyncKeyState(key) & 0x8000) != 0;
    }

    private static void SendKey(byte key)
    {
        keybd_event(key, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    private static void Log(string message)
    {
        try
        {
            File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + message + Environment.NewLine);
        }
        catch { }
    }

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint threadId);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string moduleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extraInfo);
}

internal sealed class VolumeOverlay : Form
{
    private readonly System.Windows.Forms.Timer timer;
    private DateTime visibleUntil;
    private int volume = 50;
    private bool increasing = true;

    public VolumeOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(31, 31, 31);
        ClientSize = new Size(250, 72);
        Opacity = 0.94;
        DoubleBuffered = true;

        timer = new System.Windows.Forms.Timer { Interval = 40 };
        timer.Tick += OnTimer;
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            const int WS_EX_TOOLWINDOW = 0x80;
            const int WS_EX_NOACTIVATE = 0x08000000;
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return parameters;
        }
    }

    public void ShowChange(bool isIncreasing)
    {
        increasing = isIncreasing;
        int actualVolume;
        if (AudioLevel.TryGet(out actualVolume))
            volume = actualVolume;
        else
            volume = Math.Max(0, Math.Min(100, volume + (isIncreasing ? 2 : -2)));

        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(area.Right - Width - 24, area.Bottom - Height - 24);
        visibleUntil = DateTime.Now.AddMilliseconds(1100);
        Opacity = 0.94;
        Invalidate();

        if (!Visible)
            Show();

        timer.Start();
    }

    private void OnTimer(object sender, EventArgs e)
    {
        double remaining = (visibleUntil - DateTime.Now).TotalMilliseconds;
        if (remaining <= 0)
        {
            timer.Stop();
            Hide();
            return;
        }

        if (remaining < 220)
            Opacity = Math.Max(0.05, remaining / 220.0 * 0.94);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var speakerBrush = new SolidBrush(Color.White))
        using (var wavePen = new Pen(Color.White, 2.4f))
        using (var trackBrush = new SolidBrush(Color.FromArgb(78, 78, 78)))
        using (var fillBrush = new SolidBrush(Color.FromArgb(76, 194, 255)))
        using (var directionBrush = new SolidBrush(increasing ? Color.FromArgb(111, 221, 139) : Color.FromArgb(255, 184, 108)))
        using (var textBrush = new SolidBrush(Color.White))
        using (var font = new Font("Segoe UI", 10f, FontStyle.Bold))
        using (var directionFont = new Font("Segoe UI", 11f, FontStyle.Bold))
        {
            g.FillRectangle(speakerBrush, 22, 29, 10, 14);
            g.FillPolygon(speakerBrush, new[]
            {
                new Point(31, 29), new Point(43, 20), new Point(43, 52), new Point(31, 43)
            });
            g.DrawArc(wavePen, 38, 25, 18, 22, -55, 110);
            g.DrawArc(wavePen, 38, 19, 30, 34, -55, 110);

            g.DrawString(increasing ? "+" : "-", directionFont, directionBrush, 62, 24);

            const int trackX = 88;
            const int trackY = 29;
            const int trackWidth = 112;
            const int trackHeight = 12;
            g.FillRectangle(trackBrush, trackX, trackY, trackWidth, trackHeight);
            g.FillRectangle(fillBrush, trackX, trackY, (int)(trackWidth * volume / 100.0), trackHeight);
            g.DrawString(volume + "%", font, textBrush, 205, 24);
        }
    }
}

internal static class AudioLevel
{
    public static bool TryGet(out int percent)
    {
        percent = 0;
        try
        {
            IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDevice device;
            Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(0, 1, out device));
            Guid endpointVolumeId = typeof(IAudioEndpointVolume).GUID;
            object endpoint;
            Marshal.ThrowExceptionForHR(device.Activate(ref endpointVolumeId, 23, IntPtr.Zero, out endpoint));
            float level;
            Marshal.ThrowExceptionForHR(((IAudioEndpointVolume)endpoint).GetMasterVolumeLevelScalar(out level));
            percent = Math.Max(0, Math.Min(100, (int)Math.Round(level * 100)));
            Marshal.ReleaseComObject(endpoint);
            Marshal.ReleaseComObject(device);
            Marshal.ReleaseComObject(enumerator);
            return true;
        }
        catch
        {
            return false;
        }
    }
}

[ComImport]
[Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
internal class MMDeviceEnumerator { }

[ComImport]
[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
    int NotImpl1();
    int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
}

[ComImport]
[Guid("D666063F-1587-4E43-81F1-B948E807363F")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
    int Activate(ref Guid interfaceId, int classContext, IntPtr activationParameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
}

[ComImport]
[Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioEndpointVolume
{
    int RegisterControlChangeNotify(IntPtr notify);
    int UnregisterControlChangeNotify(IntPtr notify);
    int GetChannelCount(out uint channelCount);
    int SetMasterVolumeLevel(float levelDb, Guid eventContext);
    int SetMasterVolumeLevelScalar(float level, Guid eventContext);
    int GetMasterVolumeLevel(out float levelDb);
    int GetMasterVolumeLevelScalar(out float level);
}
