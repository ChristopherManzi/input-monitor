namespace InputMonitor;

/// <summary>Names and display text for virtual-key codes.</summary>
internal static class VirtualKeys
{
    // (technical VK name, WinForms Keys name, short display text)
    private static readonly Dictionary<ushort, (string Vk, string WinForms, string Display)> Map = new()
    {
        [0x08] = ("VK_BACK", "Back", "Backspace"),
        [0x09] = ("VK_TAB", "Tab", "Tab"),
        [0x0D] = ("VK_RETURN", "Return", "Enter"),
        [0x10] = ("VK_SHIFT", "ShiftKey", "Shift"),
        [0x11] = ("VK_CONTROL", "ControlKey", "Ctrl"),
        [0x12] = ("VK_MENU", "Menu", "Alt"),
        [0x13] = ("VK_PAUSE", "Pause", "Pause"),
        [0x14] = ("VK_CAPITAL", "CapsLock", "Caps Lock"),
        [0x1B] = ("VK_ESCAPE", "Escape", "Esc"),
        [0x20] = ("VK_SPACE", "Space", "Space"),
        [0x21] = ("VK_PRIOR", "PageUp", "Page Up"),
        [0x22] = ("VK_NEXT", "PageDown", "Page Down"),
        [0x23] = ("VK_END", "End", "End"),
        [0x24] = ("VK_HOME", "Home", "Home"),
        [0x25] = ("VK_LEFT", "Left", "Left"),
        [0x26] = ("VK_UP", "Up", "Up"),
        [0x27] = ("VK_RIGHT", "Right", "Right"),
        [0x28] = ("VK_DOWN", "Down", "Down"),
        [0x2C] = ("VK_SNAPSHOT", "PrintScreen", "Print Screen"),
        [0x2D] = ("VK_INSERT", "Insert", "Insert"),
        [0x2E] = ("VK_DELETE", "Delete", "Delete"),
        [0x5B] = ("VK_LWIN", "LWin", "Win"),
        [0x5C] = ("VK_RWIN", "RWin", "Right Win"),
        [0x6A] = ("VK_MULTIPLY", "Multiply", "Numpad *"),
        [0x6B] = ("VK_ADD", "Add", "Numpad +"),
        [0x6C] = ("VK_SEPARATOR", "Separator", "Numpad Sep"),
        [0x6D] = ("VK_SUBTRACT", "Subtract", "Numpad -"),
        [0x6E] = ("VK_DECIMAL", "Decimal", "Numpad ."),
        [0x6F] = ("VK_DIVIDE", "Divide", "Numpad /"),
        [0x90] = ("VK_NUMLOCK", "NumLock", "Num Lock"),
        [0x91] = ("VK_SCROLL", "Scroll", "Scroll Lock"),
        [0xA0] = ("VK_LSHIFT", "LShiftKey", "Shift"),
        [0xA1] = ("VK_RSHIFT", "RShiftKey", "Right Shift"),
        [0xA2] = ("VK_LCONTROL", "LControlKey", "Ctrl"),
        [0xA3] = ("VK_RCONTROL", "RControlKey", "Right Ctrl"),
        [0xA4] = ("VK_LMENU", "LMenu", "Alt"),
        [0xA5] = ("VK_RMENU", "RMenu", "Alt Gr"),
        [0xA6] = ("VK_BROWSER_BACK", "BrowserBack", "Browser Back"),
        [0xA7] = ("VK_BROWSER_FORWARD", "BrowserForward", "Browser Forward"),
        [0xAD] = ("VK_VOLUME_MUTE", "VolumeMute", "Mute"),
        [0xAE] = ("VK_VOLUME_DOWN", "VolumeDown", "Volume −"),
        [0xAF] = ("VK_VOLUME_UP", "VolumeUp", "Volume +"),
        [0xB0] = ("VK_MEDIA_NEXT_TRACK", "MediaNextTrack", "Next Track"),
        [0xB1] = ("VK_MEDIA_PREV_TRACK", "MediaPreviousTrack", "Prev Track"),
        [0xB2] = ("VK_MEDIA_STOP", "MediaStop", "Stop"),
        [0xB3] = ("VK_MEDIA_PLAY_PAUSE", "MediaPlayPause", "Play/Pause"),
        [0xBA] = ("VK_OEM_1", "Oem1", "OEM_1"),
        [0xBB] = ("VK_OEM_PLUS", "Oemplus", "+"),
        [0xBC] = ("VK_OEM_COMMA", "Oemcomma", ","),
        [0xBD] = ("VK_OEM_MINUS", "OemMinus", "-"),
        [0xBE] = ("VK_OEM_PERIOD", "OemPeriod", "."),
        [0xBF] = ("VK_OEM_2", "Oem2", "OEM_2"),
        [0xC0] = ("VK_OEM_3", "Oem3", "OEM_3"),
        [0xDB] = ("VK_OEM_4", "Oem4", "OEM_4"),
        [0xDC] = ("VK_OEM_5", "Oem5", "OEM_5"),
        [0xDD] = ("VK_OEM_6", "Oem6", "OEM_6"),
        [0xDE] = ("VK_OEM_7", "Oem7", "OEM_7"),
        [0xE2] = ("VK_OEM_102", "OemBackslash", "OEM_102"),
    };

    /// <summary>Technical VK name, e.g. "VK_NEXT".</summary>
    public static string Name(ushort vk)
    {
        if (Map.TryGetValue(vk, out var e)) return e.Vk;
        if (vk >= 0x30 && vk <= 0x39) return $"VK_{(char)vk}";
        if (vk >= 0x41 && vk <= 0x5A) return $"VK_{(char)vk}";
        if (vk >= 0x60 && vk <= 0x69) return $"VK_NUMPAD{vk - 0x60}";
        if (vk >= 0x70 && vk <= 0x87) return $"VK_F{vk - 0x6F}";
        return $"VK_0x{vk:X2}";
    }

    /// <summary>Short display text for the UI, e.g. "Page Down".</summary>
    public static string Display(ushort vk)
    {
        if (Map.TryGetValue(vk, out var e)) return e.Display;
        if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
        if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
        if (vk >= 0x60 && vk <= 0x69) return $"Numpad {vk - 0x60}";
        if (vk >= 0x70 && vk <= 0x87) return $"F{vk - 0x6F}";
        return $"0x{vk:X2}";
    }

    /// <summary>Key name in System.Windows.Forms.Keys.</summary>
    public static string WinFormsName(ushort vk)
    {
        if (Map.TryGetValue(vk, out var e)) return e.WinForms;
        if (vk >= 0x30 && vk <= 0x39) return $"D{(char)vk}";
        if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
        if (vk >= 0x60 && vk <= 0x69) return $"NumPad{vk - 0x60}";
        if (vk >= 0x70 && vk <= 0x87) return $"F{vk - 0x6F}";
        return $"(Keys)0x{vk:X2}";
    }

    /// <summary>Known side effect of a key on the system, otherwise empty.</summary>
    public static string Hint(ushort vk) => vk switch
    {
        0xAE or 0xAF => "Note: also changes system volume",
        0xAD => "Note: mutes system audio",
        _ => "",
    };
}
