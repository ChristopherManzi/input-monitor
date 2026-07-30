using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace InputMonitor;

/// <summary>
/// Reads all input through the Win32 Raw Input API – keyboard, mouse, HID/gamepad
/// and device arrival/removal. Works without focus thanks to RIDEV_INPUTSINK.
/// </summary>
internal sealed class RawInputListener
{
    /// <summary>Order also determines how combinations are displayed.</summary>
    private static readonly ushort[] ModifierOrder = { 0x11, 0xA2, 0xA3, 0x12, 0xA4, 0xA5, 0x10, 0xA0, 0xA1, 0x5B, 0x5C };

    private static readonly (ushort Flag, string Name, string Label)[] MouseButtons =
    {
        (Win32.RI_MOUSE_LEFT_BUTTON_DOWN,   "RI_MOUSE_LEFT_BUTTON_DOWN",   "Left button ↓"),
        (Win32.RI_MOUSE_LEFT_BUTTON_UP,     "RI_MOUSE_LEFT_BUTTON_UP",     "Left button ↑"),
        (Win32.RI_MOUSE_RIGHT_BUTTON_DOWN,  "RI_MOUSE_RIGHT_BUTTON_DOWN",  "Right button ↓"),
        (Win32.RI_MOUSE_RIGHT_BUTTON_UP,    "RI_MOUSE_RIGHT_BUTTON_UP",    "Right button ↑"),
        (Win32.RI_MOUSE_MIDDLE_BUTTON_DOWN, "RI_MOUSE_MIDDLE_BUTTON_DOWN", "Middle button ↓"),
        (Win32.RI_MOUSE_MIDDLE_BUTTON_UP,   "RI_MOUSE_MIDDLE_BUTTON_UP",   "Middle button ↑"),
        (Win32.RI_MOUSE_BUTTON_4_DOWN,      "RI_MOUSE_BUTTON_4_DOWN",      "Button 4 ↓"),
        (Win32.RI_MOUSE_BUTTON_4_UP,        "RI_MOUSE_BUTTON_4_UP",        "Button 4 ↑"),
        (Win32.RI_MOUSE_BUTTON_5_DOWN,      "RI_MOUSE_BUTTON_5_DOWN",      "Button 5 ↓"),
        (Win32.RI_MOUSE_BUTTON_5_UP,        "RI_MOUSE_BUTTON_5_UP",        "Button 5 ↑"),
    };

    /// <summary>HID devices (gamepads!) stream constantly – don't report more often than this.</summary>
    private const long HidThrottleMs = 120;

    /// <summary>
    /// On registration Windows reports every already-connected device once as
    /// GIDC_ARRIVAL. Suppress that burst during the startup phase.
    /// </summary>
    private const long StartupGraceMs = 1500;

    private readonly DeviceCatalog _catalog = new();
    private readonly HashSet<ushort> _heldKeys = new();
    private readonly Dictionary<IntPtr, byte[]> _lastHidReport = new();
    private readonly Dictionary<IntPtr, long> _lastHidReportAt = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private long _attachedAt = -1;

    public event EventHandler<InputEvent>? Input;
    public event EventHandler<MouseMoveInfo>? MouseMoved;

    /// <summary>Registers every known input class for the given window.</summary>
    public bool Attach(IntPtr hwnd)
    {
        const uint flags = Win32.RIDEV_INPUTSINK | Win32.RIDEV_DEVNOTIFY;

        // Usage page 0x01 = Generic Desktop, 0x0C = Consumer (media/special keys)
        (ushort Page, ushort Usage)[] usages =
        {
            (0x01, 0x02), // Mouse
            (0x01, 0x06), // Keyboard
            (0x01, 0x07), // Keypad
            (0x01, 0x04), // Joystick
            (0x01, 0x05), // Gamepad
            (0x01, 0x08), // Multi-axis controller
            (0x01, 0x80), // System Control (power/sleep)
            (0x0C, 0x01), // Consumer Control
        };

        var devices = usages
            .Select(u => new Win32.RAWINPUTDEVICE
            {
                usUsagePage = u.Page,
                usUsage = u.Usage,
                dwFlags = flags,
                hwndTarget = hwnd,
            })
            .ToArray();

        _attachedAt = _clock.ElapsedMilliseconds;
        return Win32.RegisterRawInputDevices(devices, (uint)devices.Length,
                                             (uint)Marshal.SizeOf<Win32.RAWINPUTDEVICE>());
    }

    /// <summary>Call from the WndProc hook. Returns true when the message was handled.</summary>
    public bool ProcessMessage(int msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case Win32.WM_INPUT:
                ReadInput(lParam);
                return true;

            case Win32.WM_INPUT_DEVICE_CHANGE:
                ReportDeviceChange((int)wParam, lParam);
                return true;

            default:
                return false;
        }
    }

    // ----------------------------------------------------------------- Read

    private void ReadInput(IntPtr hRawInput)
    {
        uint headerSize = (uint)Marshal.SizeOf<Win32.RAWINPUTHEADER>();
        uint size = 0;
        if (Win32.GetRawInputData(hRawInput, Win32.RID_INPUT, IntPtr.Zero, ref size, headerSize) != 0 || size == 0)
            return;

        IntPtr buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (Win32.GetRawInputData(hRawInput, Win32.RID_INPUT, buffer, ref size, headerSize) != size)
                return;

            var header = Marshal.PtrToStructure<Win32.RAWINPUTHEADER>(buffer);
            IntPtr payload = buffer + (int)headerSize;

            switch (header.dwType)
            {
                case Win32.RIM_TYPEKEYBOARD:
                    ReportKeyboard(Marshal.PtrToStructure<Win32.RAWKEYBOARD>(payload), header.hDevice);
                    break;
                case Win32.RIM_TYPEMOUSE:
                    ReportMouse(Marshal.PtrToStructure<Win32.RAWMOUSE>(payload), header.hDevice);
                    break;
                case Win32.RIM_TYPEHID:
                    ReportHid(payload, header.hDevice);
                    break;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    // -------------------------------------------------------------- Keyboard

    private void ReportKeyboard(Win32.RAWKEYBOARD kb, IntPtr hDevice)
    {
        // 0xFF = "fake" key that some HID keyboards send in addition.
        if (kb.VKey == 0xFF) return;

        ushort vk = kb.VKey;
        bool isUp = (kb.Flags & Win32.RI_KEY_BREAK) != 0;
        bool e0 = (kb.Flags & Win32.RI_KEY_E0) != 0;
        bool e1 = (kb.Flags & Win32.RI_KEY_E1) != 0;

        if (isUp)
        {
            _heldKeys.Remove(vk);
        }
        else if (!_heldKeys.Add(vk))
        {
            return;   // auto-repeat of a held key
        }

        var mods = ModifierOrder.Where(m => m != vk && _heldKeys.Contains(m))
                                .Select(VirtualKeys.Display)
                                .Distinct()
                                .ToList();

        string label = (mods.Count > 0 && !isUp ? string.Join(" + ", mods) + " + " : "")
                     + VirtualKeys.Display(vk) + (isUp ? " ↑" : " ↓");

        string keyName = KeyNameFromScanCode(kb.MakeCode, e0);
        char character = CharacterFor(vk);

        var technical = new StringBuilder();
        technical.Append($"VK 0x{vk:X2} {VirtualKeys.Name(vk)}");
        technical.Append($"  ·  Scan 0x{kb.MakeCode:X2}{(e0 ? " E0" : "")}{(e1 ? " E1" : "")}");
        technical.Append($"  ·  {MessageName(kb.Message)}");
        if (keyName.Length > 0) technical.Append($"  ·  \"{keyName}\"");
        if (character > ' ') technical.Append($"  ·  char '{character}'");
        if (mods.Count > 0) technical.Append($"  ·  held: {string.Join("+", mods)}");
        if (kb.ExtraInformation != 0) technical.Append($"  ·  Extra 0x{kb.ExtraInformation:X}");

        Raise(InputKind.Keyboard, label, technical.ToString(), hDevice, VirtualKeys.Hint(vk));
    }

    /// <summary>Character the key produces in the current layout – without dead-key side effects.</summary>
    private static char CharacterFor(ushort vk)
    {
        uint mapped = Win32.MapVirtualKeyW(vk, Win32.MAPVK_VK_TO_CHAR) & 0x7FFF;
        return mapped == 0 ? '\0' : (char)mapped;
    }

    private static string MessageName(uint message) => message switch
    {
        0x0100 => "WM_KEYDOWN",
        0x0101 => "WM_KEYUP",
        0x0104 => "WM_SYSKEYDOWN",
        0x0105 => "WM_SYSKEYUP",
        _ => $"WM 0x{message:X4}",
    };

    // ------------------------------------------------------------------ Mouse

    private void ReportMouse(Win32.RAWMOUSE mouse, IntPtr hDevice)
    {
        bool absolute = (mouse.usFlags & Win32.MOUSE_MOVE_ABSOLUTE) != 0;
        Win32.GetCursorPos(out Win32.POINT cursor);

        if (mouse.lLastX != 0 || mouse.lLastY != 0)
            MouseMoved?.Invoke(this, new MouseMoveInfo(cursor.X, cursor.Y, mouse.lLastX, mouse.lLastY, absolute));

        string common = $"screen {cursor.X},{cursor.Y}" +
                        $"  ·  Δ {mouse.lLastX:+0;-0;0},{mouse.lLastY:+0;-0;0} ({(absolute ? "absolute" : "relative")})" +
                        (mouse.ulExtraInformation != 0 ? $"  ·  Extra 0x{mouse.ulExtraInformation:X}" : "");

        foreach (var (flag, name, label) in MouseButtons)
        {
            if ((mouse.usButtonFlags & flag) == 0) continue;
            Raise(InputKind.MouseButton, label,
                  $"Flags 0x{flag:X4} {name}  ·  {common}", hDevice);
        }

        if ((mouse.usButtonFlags & Win32.RI_MOUSE_WHEEL) != 0)
        {
            short delta = unchecked((short)mouse.usButtonData);
            Raise(InputKind.MouseWheel,
                  $"Wheel {(delta > 0 ? "▲" : "▼")} {delta:+0;-0}",
                  $"Flags 0x{Win32.RI_MOUSE_WHEEL:X4} RI_MOUSE_WHEEL  ·  delta {delta:+0;-0} " +
                  $"({Math.Abs(delta) / 120.0:0.##} notch{(Math.Abs(delta) == 120 ? "" : "es")})  ·  {common}",
                  hDevice);
        }

        if ((mouse.usButtonFlags & Win32.RI_MOUSE_HWHEEL) != 0)
        {
            short delta = unchecked((short)mouse.usButtonData);
            Raise(InputKind.MouseWheel,
                  $"Wheel {(delta > 0 ? "▶" : "◀")} {delta:+0;-0}",
                  $"Flags 0x{Win32.RI_MOUSE_HWHEEL:X4} RI_MOUSE_HWHEEL  ·  delta {delta:+0;-0}  ·  {common}",
                  hDevice);
        }

        if ((mouse.usFlags & Win32.MOUSE_ATTRIBUTES_CHANGED) != 0)
            Raise(InputKind.Device, "Mouse attributes changed",
                  $"usFlags 0x{mouse.usFlags:X2} MOUSE_ATTRIBUTES_CHANGED  ·  {common}", hDevice);
    }

    // ------------------------------------------------------------------- HID

    private void ReportHid(IntPtr payload, IntPtr hDevice)
    {
        var hid = Marshal.PtrToStructure<Win32.RAWHID>(payload);
        int total = (int)(hid.dwSizeHid * hid.dwCount);
        if (total <= 0 || total > 4096) return;

        byte[] data = new byte[total];
        Marshal.Copy(payload + Marshal.SizeOf<Win32.RAWHID>(), data, 0, total);

        // An all-zero report means "everything released", and identical follow-ups are noise.
        if (Array.TrueForAll(data, b => b == 0)) return;
        if (_lastHidReport.TryGetValue(hDevice, out byte[]? previous) && previous.AsSpan().SequenceEqual(data))
            return;
        _lastHidReport[hDevice] = data;

        // Gamepads stream continuously – rate-limit them.
        long now = _clock.ElapsedMilliseconds;
        if (_lastHidReportAt.TryGetValue(hDevice, out long last) && now - last < HidThrottleMs) return;
        _lastHidReportAt[hDevice] = now;

        string hex = Convert.ToHexString(data);
        Raise(InputKind.Hid, $"HID report {Shorten(hex)}",
              $"{hid.dwCount}×{hid.dwSizeHid} byte  ·  {hex}", hDevice);

        static string Shorten(string hex) => hex.Length <= 16 ? hex : hex[..16] + "…";
    }

    // -------------------------------------------------------- Device change

    private void ReportDeviceChange(int change, IntPtr hDevice)
    {
        bool arrived = change == Win32.GIDC_ARRIVAL;

        // At startup Windows reports every existing device as "connected" – don't show those.
        if (arrived && _attachedAt >= 0 && _clock.ElapsedMilliseconds - _attachedAt < StartupGraceMs)
            return;

        // Raise describes the device; on removal that relies on the cached entry.
        Raise(InputKind.Device,
              arrived ? "Device connected" : "Device removed",
              arrived ? "WM_INPUT_DEVICE_CHANGE · GIDC_ARRIVAL" : "WM_INPUT_DEVICE_CHANGE · GIDC_REMOVAL",
              hDevice);

        if (!arrived) _catalog.Forget(hDevice);
    }

    // ---------------------------------------------------------------- Helpers

    private void Raise(InputKind kind, string label, string technical, IntPtr hDevice, string hint = "")
    {
        Input?.Invoke(this, new InputEvent
        {
            Kind = kind,
            Label = label,
            Technical = technical,
            Device = _catalog.Describe(hDevice),
            Hint = hint,
        });
    }

    /// <summary>Localized key name from the scan code, e.g. "PAGE DOWN".</summary>
    public static string KeyNameFromScanCode(ushort scanCode, bool extended)
    {
        if (scanCode == 0) return "";
        int lParam = scanCode << 16;
        if (extended) lParam |= 1 << 24;
        var sb = new StringBuilder(64);
        return Win32.GetKeyNameTextW(lParam, sb, sb.Capacity) > 0 ? sb.ToString() : "";
    }
}
