Add-Type -AssemblyName System.Windows.Forms

$source = @"
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public sealed class CtrlVolumeHotkeys : NativeWindow, IDisposable {
    private const int WM_HOTKEY = 0x0312;
    private const int MOD_CONTROL = 0x0002;
    private const int VK_ADD = 0x6B;
    private const int VK_SUBTRACT = 0x6D;
    private const int VK_VOLUME_UP = 0xAF;
    private const int VK_VOLUME_DOWN = 0xAE;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    private const int HOTKEY_VOLUME_UP = 1;
    private const int HOTKEY_VOLUME_DOWN = 2;

    public CtrlVolumeHotkeys() {
        CreateHandle(new CreateParams());
        RegisterHotKey(Handle, HOTKEY_VOLUME_UP, MOD_CONTROL, VK_ADD);
        RegisterHotKey(Handle, HOTKEY_VOLUME_DOWN, MOD_CONTROL, VK_SUBTRACT);
    }

    protected override void WndProc(ref Message m) {
        if (m.Msg == WM_HOTKEY) {
            int id = m.WParam.ToInt32();

            if (id == HOTKEY_VOLUME_UP) {
                SendKey(VK_VOLUME_UP);
                return;
            }

            if (id == HOTKEY_VOLUME_DOWN) {
                SendKey(VK_VOLUME_DOWN);
                return;
            }
        }

        base.WndProc(ref m);
    }

    public void Dispose() {
        UnregisterHotKey(Handle, HOTKEY_VOLUME_UP);
        UnregisterHotKey(Handle, HOTKEY_VOLUME_DOWN);
        DestroyHandle();
    }

    private static void SendKey(byte key) {
        keybd_event(key, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, int fsModifiers, int vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}
"@

Add-Type -TypeDefinition $source -ReferencedAssemblies System.Windows.Forms

$hotkeys = [CtrlVolumeHotkeys]::new()
try {
    [System.Windows.Forms.Application]::Run()
}
finally {
    $hotkeys.Dispose()
}
