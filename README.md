# Input Monitor

A small Windows widget that surfaces **all input**: keyboard, mouse, HID devices
(gamepads, presenters …) as well as devices arriving and being removed. Every input
is shown with all the detail that can be read – meant for debugging, for reverse-
engineering unusual devices in your own software, or simply to see what a button
actually sends.

## Usage

```bash
dotnet run --project InputMonitor.csproj -- --history 10
```

Or run the built EXE with the same arguments.

* The widget appears at the bottom-right, always on top, and is freely **draggable**
  (click anywhere on it and drag).
* The **last input** is shown large, with all its details below, the **source device**,
  and – on mouse movement – a live line with position and delta.
* Below that is the **history** of the last *N* inputs, colored by kind (keyboard,
  mouse, HID, device).
* A **notification-area (system tray) icon**: right-click opens the menu, double-click
  toggles the widget.

## Command-line arguments

| Argument | Effect |
|---|---|
| `--history N`, `-n N` | History length, `N` between 1 and 25 (default 5). Also changeable in the context menu. |
| `--record PATH`, `-r PATH` | Start recording to the file immediately (see below). |
| `--help`, `-?` | Show help |

## Context menu (tray icon)

* **Show / hide widget**
* **History length** – 3 / 5 / 10 / 15 / 20 / 25, changeable at runtime
* **Start / stop recording**
* **Exit**

## Recording (logging)

Recording writes every captured input as a TSV file (tab-separated, opens directly
in Excel/LibreOffice) to a location you choose. Columns: Time, Kind, Input, Technical,
Device, Note. An existing file is **appended to**, never overwritten. Mouse movement
is deliberately not logged (it would flood the file) – keys, mouse buttons, wheel,
HID reports and device changes are.

**Warning, tightly coupled:** while recording, a red, blinking bar reading
"INPUT IS BEING RECORDED" appears at the top of the screen. It is topmost,
click-through and **cannot be hidden or clicked away** – it only disappears when
recording is stopped from the menu or the program exits. Recording input is a
keylogger capability; the unmissable warning is intentional.

## Displayed / logged values

| Field | Meaning |
|---|---|
| Large line | Input in readable form, key combinations merged (`Shift + F5 ↓`) |
| `VK 0x22 VK_NEXT` | Virtual-key code – the value to check for in your own software |
| `Scan 0x51 E0` | Hardware scan code, `E0`/`E1` = extended key |
| `WM_KEYDOWN` | The corresponding window message |
| `char 'A'` | The character the key produces in the current layout |
| `Flags 0x0400 RI_MOUSE_WHEEL` | Raw flags for mouse button/wheel |
| `delta +120 (1 notch)` | Wheel delta |
| `screen x,y · Δ dx,dy` | Cursor position and movement |
| Device line | Product name, VID/PID, kind and technical data of the source device. `Windows (synthetic)` = the input has no source device (e.g. a volume key generated from HID reports) |

## Why Raw Input

Instead of normal input events, the program uses the Win32 Raw Input API:

* With `RIDEV_INPUTSINK`, input still arrives **while another window has focus**.
* It's the only way to see the **source device**. When two devices send the same
  code, this is the only way to tell them apart.
* Special keys, media keys, HID reports and device changes all come through reliably.

## Layout

| File | Contents |
|---|---|
| `App.xaml(.cs)` | Startup, arguments, tray icon with menu, recording control |
| `MainWindow.xaml(.cs)` | The widget: last input, live mouse, history, drag & drop, Raw Input hook |
| `RecordingBanner.xaml(.cs)` | The non-hideable red recording warning bar |
| `RawInputListener.cs` | Raw Input registration and parsing for every input kind |
| `DeviceCatalog.cs` | Resolves product name, VID/PID and technical data per device |
| `InputEvent.cs` | Data model of a single input event |
| `InputLogger.cs` | Writes the TSV recording |
| `Win32.cs` | P/Invoke declarations and structures |
| `VirtualKeys.cs` | VK code → display text / `VK_*` name / `Keys` name |

Requirements: Windows and the .NET 9 SDK.
