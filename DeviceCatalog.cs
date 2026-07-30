using System.Runtime.InteropServices;
using System.Text;

namespace InputMonitor;

/// <summary>Describes an input device. Resolved once per device handle.</summary>
internal sealed record DeviceDescription(
    string FriendlyName,   // "Logitech USB Receiver", or "" if it can't be read
    string HardwareId,     // "VID_046D PID_C534", or the remaining path
    string Kind,           // "Mouse", "Keyboard", "HID"
    string Details,        // "5 buttons · 125 Hz · H-wheel"
    string Path)           // full device path
{
    /// <summary>One-liner for the UI.</summary>
    public string Line =>
        string.Join("  ·  ", new[] { FriendlyName, HardwareId, Kind, Details }.Where(s => s.Length > 0));

    public static readonly DeviceDescription System =
        new("Windows (synthetic)", "", "no device", "e.g. a key generated from HID reports", "");
}

/// <summary>Cache of device info from RIDI_DEVICEINFO / RIDI_DEVICENAME / HID.</summary>
internal sealed class DeviceCatalog
{
    private readonly Dictionary<IntPtr, DeviceDescription> _cache = new();

    public void Forget(IntPtr hDevice) => _cache.Remove(hDevice);

    public DeviceDescription Describe(IntPtr hDevice)
    {
        if (hDevice == IntPtr.Zero) return DeviceDescription.System;
        if (_cache.TryGetValue(hDevice, out var cached)) return cached;

        string path = QueryName(hDevice);
        var description = Build(hDevice, path);
        _cache[hDevice] = description;
        return description;
    }

    private static DeviceDescription Build(IntPtr hDevice, string path)
    {
        string kind = "unknown";
        string details = "";
        string hardwareId = HardwareIdFrom(path);

        if (TryQueryInfo(hDevice, out Win32.RID_DEVICE_INFO info))
        {
            switch (info.dwType)
            {
                case Win32.RIM_TYPEMOUSE:
                    kind = "Mouse";
                    details = $"{info.mouse.dwNumberOfButtons} buttons" +
                              (info.mouse.dwSampleRate > 0 ? $" · {info.mouse.dwSampleRate} Hz" : "") +
                              (info.mouse.fHasHorizontalWheel != 0 ? " · H-wheel" : "");
                    break;

                case Win32.RIM_TYPEKEYBOARD:
                    kind = "Keyboard";
                    details = $"type {info.keyboard.dwType}/{info.keyboard.dwSubType}" +
                              $" · {info.keyboard.dwNumberOfKeysTotal} keys" +
                              $" · {info.keyboard.dwNumberOfFunctionKeys} F-keys";
                    break;

                case Win32.RIM_TYPEHID:
                    kind = "HID";
                    details = $"usage {info.hid.usUsagePage:X2}/{info.hid.usUsage:X2}" +
                              $" · v{info.hid.dwVersionNumber >> 8}.{info.hid.dwVersionNumber & 0xFF}";
                    if (hardwareId.Length == 0 && (info.hid.dwVendorId != 0 || info.hid.dwProductId != 0))
                        hardwareId = $"VID_{info.hid.dwVendorId:X4} PID_{info.hid.dwProductId:X4}";
                    break;
            }
        }

        return new DeviceDescription(ProductName(path), hardwareId, kind, details, path);
    }

    private static string QueryName(IntPtr hDevice)
    {
        uint size = 0;
        Win32.GetRawInputDeviceInfoW(hDevice, Win32.RIDI_DEVICENAME, IntPtr.Zero, ref size);
        if (size == 0) return "";

        IntPtr buffer = Marshal.AllocHGlobal((int)(size * 2));
        try
        {
            return Win32.GetRawInputDeviceInfoW(hDevice, Win32.RIDI_DEVICENAME, buffer, ref size) > 0
                ? Marshal.PtrToStringUni(buffer) ?? ""
                : "";
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static bool TryQueryInfo(IntPtr hDevice, out Win32.RID_DEVICE_INFO info)
    {
        info = new Win32.RID_DEVICE_INFO { cbSize = (uint)Marshal.SizeOf<Win32.RID_DEVICE_INFO>() };
        uint size = info.cbSize;

        IntPtr buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            Marshal.StructureToPtr(info, buffer, false);
            if (Win32.GetRawInputDeviceInfoW(hDevice, Win32.RIDI_DEVICEINFO, buffer, ref size) <= 0)
                return false;
            info = Marshal.PtrToStructure<Win32.RID_DEVICE_INFO>(buffer);
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>Asks the device directly for its product name. Only works for HID devices.</summary>
    private static string ProductName(string path)
    {
        if (!path.StartsWith(@"\\?\HID", StringComparison.OrdinalIgnoreCase)) return "";

        IntPtr handle = Win32.CreateFileW(path, Win32.GENERIC_NONE, Win32.FILE_SHARE_READ_WRITE,
                                          IntPtr.Zero, Win32.OPEN_EXISTING, 0, IntPtr.Zero);
        if (handle == IntPtr.Zero || handle == new IntPtr(-1)) return "";

        try
        {
            string product = ReadString(handle, Win32.HidD_GetProductString);
            string vendor = ReadString(handle, Win32.HidD_GetManufacturerString);

            if (product.Length == 0) return vendor;
            if (vendor.Length == 0 || product.StartsWith(vendor, StringComparison.OrdinalIgnoreCase)) return product;
            return $"{vendor} {product}";
        }
        finally
        {
            Win32.CloseHandle(handle);
        }

        static string ReadString(IntPtr handle, Func<IntPtr, byte[], uint, bool> read)
        {
            byte[] buffer = new byte[254];
            if (!read(handle, buffer, (uint)buffer.Length)) return "";
            return Encoding.Unicode.GetString(buffer).TrimEnd('\0').Trim();
        }
    }

    /// <summary>Turns \\?\HID#VID_046D&amp;PID_C534... into "VID_046D PID_C534".</summary>
    private static string HardwareIdFrom(string path)
    {
        string vid = Extract(path, "VID_");
        string pid = Extract(path, "PID_");
        return vid.Length > 0 && pid.Length > 0 ? $"VID_{vid} PID_{pid}" : "";

        static string Extract(string s, string key)
        {
            int i = s.IndexOf(key, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return "";
            i += key.Length;
            int j = i;
            while (j < s.Length && Uri.IsHexDigit(s[j])) j++;
            return s[i..j];
        }
    }
}
