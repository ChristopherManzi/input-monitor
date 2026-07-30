using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace InputMonitor;

/// <summary>
/// Impossible-to-miss red warning bar at the top of the screen, showing that input
/// is being recorded. Tied to the recording: click-through, non-focusable, and only
/// closable via <see cref="ForceClose"/> – the user cannot click it away or hide it
/// while logging is active.
/// </summary>
public partial class RecordingBanner : Window
{
    private readonly DispatcherTimer _keepOnTop;
    private bool _allowClose;

    public RecordingBanner(string logPath)
    {
        InitializeComponent();

        TargetText.Text = "→ " + CompactPath(logPath);

        // Blinking record dot.
        var blink = new DoubleAnimation(1.0, 0.15, TimeSpan.FromMilliseconds(650))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
        };
        RecDot.BeginAnimation(OpacityProperty, blink);

        // Keep pulling it back to the very top – even above other topmost windows.
        _keepOnTop = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromMilliseconds(700),
        };
        _keepOnTop.Tick += (_, _) => ForceToFront();
        _keepOnTop.Start();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var handle = new WindowInteropHelper(this).Handle;
        int ex = Win32.GetWindowLong(handle, Win32.GWL_EXSTYLE);
        ex |= Win32.WS_EX_TRANSPARENT | Win32.WS_EX_LAYERED
            | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE;
        Win32.SetWindowLong(handle, Win32.GWL_EXSTYLE, ex);

        CenterTop();
    }

    private void CenterTop()
    {
        UpdateLayout();
        var work = SystemParameters.WorkArea;
        Left = work.Left + (work.Width - ActualWidth) / 2;
        Top = work.Top;
    }

    private void ForceToFront()
    {
        // Re-assert Topmost so the bar stays in front of everything.
        Topmost = false;
        Topmost = true;
        if (Visibility != Visibility.Visible) Show();
    }

    /// <summary>The only way to close the bar – when recording ends.</summary>
    public void ForceClose()
    {
        _allowClose = true;
        _keepOnTop.Stop();
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Reject close attempts (e.g. Alt+F4) while recording hasn't been stopped
        // properly. But never block the application shutdown.
        if (!_allowClose && !App.IsShuttingDown)
        {
            e.Cancel = true;
            ForceToFront();
            return;
        }
        base.OnClosing(e);
    }

    private static string CompactPath(string path)
    {
        string name = System.IO.Path.GetFileName(path);
        string? dir = System.IO.Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(dir)) return name;

        string folder = new DirectoryInfo(dir).Name;
        return $"…\\{folder}\\{name}";
    }
}
