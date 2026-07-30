using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Windows;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using Win32Dialog = Microsoft.Win32;

namespace InputMonitor;

/// <summary>
/// Owns the widget and the notification-area (system tray) icon.
/// History length and recording are controlled through the context menu.
/// The application is closed only through that menu.
/// </summary>
public partial class App : System.Windows.Application
{
    public const int MinHistory = 1;
    public const int MaxHistory = 25;
    public const int DefaultHistory = 5;

    /// <summary>Preset values in the history-length submenu.</summary>
    private static readonly int[] HistoryChoices = { 3, 5, 10, 15, 20, 25 };

    private const string Usage = """
        Input Monitor – shows keyboard, mouse and HID input with full details.

        Usage:
          InputMonitor.exe [--history N] [--record PATH]

          --history N, -n N   History length, N between {MIN} and {MAX} (default {DEFAULT}).
                              Also changeable at runtime through the context menu.
          --record PATH, -r   Start recording into the given file immediately. The file is
                              appended to, not overwritten. Also available in the context menu.
          --help, -?          This help

        Controls:
          Drag the widget with the mouse. Right-click the notification-area icon for
          history length, recording and exit.

        While recording, a red, non-hideable warning bar appears at the top of the
        screen. It only disappears when recording is stopped.
        """;

    private Forms.NotifyIcon? _tray;
    private Forms.ToolStripMenuItem? _visibilityItem;
    private Forms.ToolStripMenuItem? _recordItem;
    private Forms.ToolStripMenuItem? _historyMenu;
    private MainWindow? _window;

    /// <summary>Becomes true once the application is shutting down normally.</summary>
    internal static bool IsShuttingDown { get; private set; }

    private int _historyLength = DefaultHistory;
    private InputLogger? _logger;
    private RecordingBanner? _banner;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (!TryParseArgs(e.Args, out _historyLength, out string? recordPath, out string? problem))
        {
            ShowUsage(problem);
            Shutdown(problem is null ? 0 : 1);
            return;
        }

        _window = new MainWindow(_historyLength);
        _window.IsVisibleChanged += (_, _) => UpdateMenu();
        _window.Show();

        _tray = CreateTrayIcon();

        if (recordPath is not null)
            StartRecording(recordPath);

        UpdateMenu();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        IsShuttingDown = true;
        StopRecording();   // close the file cleanly

        if (_tray is not null)
        {
            _tray.Visible = false;   // otherwise a ghost icon lingers
            _tray.Icon?.Dispose();
            _tray.Dispose();
        }
        base.OnExit(e);
    }

    // ------------------------------------------------------------ Arguments

    /// <summary>
    /// Parses the command-line arguments.
    /// false = don't start; a null <paramref name="problem"/> means "help was requested".
    /// </summary>
    private static bool TryParseArgs(string[] args, out int length, out string? recordPath, out string? problem)
    {
        length = DefaultHistory;
        recordPath = null;
        problem = null;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];

            if (arg is "--help" or "-?" or "/?" or "-h")
                return false;

            if (arg is "--history" or "-n" || arg.StartsWith("--history=", StringComparison.Ordinal))
            {
                string? value = arg.StartsWith("--history=", StringComparison.Ordinal)
                    ? arg["--history=".Length..]
                    : NextValue(args, ref i, arg, out problem);
                if (problem is not null) return false;

                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                {
                    problem = $"\"{value}\" is not an integer.";
                    return false;
                }
                if (parsed < MinHistory || parsed > MaxHistory)
                {
                    problem = $"History length must be between {MinHistory} and {MaxHistory} ({parsed} given).";
                    return false;
                }
                length = parsed;
            }
            else if (arg is "--record" or "-r" || arg.StartsWith("--record=", StringComparison.Ordinal))
            {
                recordPath = arg.StartsWith("--record=", StringComparison.Ordinal)
                    ? arg["--record=".Length..]
                    : NextValue(args, ref i, arg, out problem);
                if (problem is not null) return false;

                if (string.IsNullOrWhiteSpace(recordPath))
                {
                    problem = $"{arg} is missing the path.";
                    return false;
                }
            }
            else
            {
                problem = $"Unknown argument: {arg}";
                return false;
            }
        }

        return true;

        static string? NextValue(string[] args, ref int i, string arg, out string? problem)
        {
            problem = null;
            if (i + 1 >= args.Length)
            {
                problem = $"{arg} is missing its value.";
                return null;
            }
            return args[++i];
        }
    }

    private static void ShowUsage(string? problem)
    {
        string text = Usage
            .Replace("{MIN}", MinHistory.ToString(CultureInfo.InvariantCulture))
            .Replace("{MAX}", MaxHistory.ToString(CultureInfo.InvariantCulture))
            .Replace("{DEFAULT}", DefaultHistory.ToString(CultureInfo.InvariantCulture));

        if (problem is not null)
            text = problem + Environment.NewLine + Environment.NewLine + text;

        System.Windows.MessageBox.Show(text, "Input Monitor", MessageBoxButton.OK,
                        problem is null ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    // --------------------------------------------------------- System tray

    private Forms.NotifyIcon CreateTrayIcon()
    {
        _visibilityItem = new Forms.ToolStripMenuItem("Hide widget", null, (_, _) => ToggleWidget());

        _historyMenu = new Forms.ToolStripMenuItem("History length");
        foreach (int choice in HistoryChoices)
        {
            int value = choice;
            var item = new Forms.ToolStripMenuItem(value.ToString(CultureInfo.InvariantCulture), null,
                                                   (_, _) => SetHistoryLength(value))
            {
                CheckOnClick = false,
            };
            _historyMenu.DropDownItems.Add(item);
        }

        _recordItem = new Forms.ToolStripMenuItem("Start recording…", null, (_, _) => ToggleRecording());

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(_visibilityItem);
        menu.Items.Add(_historyMenu);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(_recordItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Exit", null, (_, _) => Shutdown()));

        var icon = new Forms.NotifyIcon
        {
            Icon = CreateIcon(),
            Text = "Input Monitor",
            Visible = true,
            ContextMenuStrip = menu,
        };
        icon.DoubleClick += (_, _) => ToggleWidget();
        return icon;
    }

    private void ToggleWidget()
    {
        if (_window is null) return;

        if (_window.IsVisible) _window.Hide();
        else { _window.Show(); _window.Activate(); }
    }

    private void SetHistoryLength(int length)
    {
        _historyLength = Math.Clamp(length, MinHistory, MaxHistory);
        _window?.ApplyHistoryLength(_historyLength);
        UpdateMenu();
    }

    private void UpdateMenu()
    {
        if (_visibilityItem is not null && _window is not null)
            _visibilityItem.Text = _window.IsVisible ? "Hide widget" : "Show widget";

        if (_historyMenu is not null)
            foreach (Forms.ToolStripMenuItem item in _historyMenu.DropDownItems)
                item.Checked = item.Text == _historyLength.ToString(CultureInfo.InvariantCulture);

        if (_recordItem is not null)
        {
            bool recording = _logger is not null;
            _recordItem.Text = recording ? "Stop recording" : "Start recording…";
            _recordItem.ForeColor = recording ? Drawing.Color.Firebrick : Drawing.SystemColors.ControlText;
        }

        if (_tray is not null)
            _tray.Text = _logger is not null
                ? $"Input Monitor · recording ({_logger.Count})"
                : $"Input Monitor · history {_historyLength}";
    }

    // --------------------------------------------------------- Recording

    private void ToggleRecording()
    {
        if (_logger is not null) StopRecording();
        else StartRecording();
        UpdateMenu();
    }

    /// <summary>From the menu: ask for a destination, then record.</summary>
    private void StartRecording()
    {
        if (_window is null || _logger is not null) return;

        var dialog = new Win32Dialog.SaveFileDialog
        {
            Title = "Save input recording as",
            FileName = $"input-log_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.tsv",
            DefaultExt = ".tsv",
            Filter = "Tab-separated log (*.tsv)|*.tsv|Text file (*.txt)|*.txt|All files (*.*)|*.*",
            AddExtension = true,
            OverwritePrompt = false,   // the logger appends instead of overwriting
        };

        if (dialog.ShowDialog(_window) == true)
            StartRecording(dialog.FileName);
    }

    /// <summary>Start recording into the given file (menu or --record).</summary>
    private void StartRecording(string path)
    {
        if (_window is null || _logger is not null) return;

        try
        {
            _logger = new InputLogger(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            System.Windows.MessageBox.Show(
                $"The file could not be opened:\n{ex.Message}",
                "Recording", MessageBoxButton.OK, MessageBoxImage.Error);
            _logger = null;
            return;
        }

        _window.EventCaptured += OnEventCaptured;

        // Non-hideable warning, tied to the running recording.
        _banner = new RecordingBanner(_logger.Path);
        _banner.Show();

        UpdateMenu();
    }

    private void StopRecording()
    {
        if (_window is not null)
            _window.EventCaptured -= OnEventCaptured;

        _banner?.ForceClose();
        _banner = null;

        _logger?.Dispose();
        _logger = null;
    }

    private void OnEventCaptured(object? sender, InputEvent e)
    {
        _logger?.Write(e);

        // Keep the count in the tooltip up to date (cheap, text only).
        if (_tray is not null && _logger is not null)
            _tray.Text = $"Input Monitor · recording ({_logger.Count})";
    }

    // --------------------------------------------------------------- Icon

    /// <summary>Draws the tray icon at runtime – so no .ico file has to ship.</summary>
    private static Drawing.Icon CreateIcon()
    {
        using var bitmap = new Drawing.Bitmap(32, 32);
        using (var g = Drawing.Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var bounds = new Drawing.Rectangle(2, 2, 27, 27);
            using var path = RoundedRect(bounds, 8);
            using var fill = new Drawing.SolidBrush(Drawing.Color.FromArgb(139, 124, 255));
            g.FillPath(fill, path);
            g.FillEllipse(Drawing.Brushes.White, 11, 11, 10, 10);
        }

        IntPtr handle = bitmap.GetHicon();
        try
        {
            using var temp = Drawing.Icon.FromHandle(handle);
            return (Drawing.Icon)temp.Clone();
        }
        finally
        {
            Win32.DestroyIcon(handle);
        }
    }

    private static GraphicsPath RoundedRect(Drawing.Rectangle r, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
