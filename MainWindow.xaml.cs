using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using Media = System.Windows.Media;

namespace InputMonitor;

public partial class MainWindow : Window
{
    /// <summary>Don't push mouse movement to the display more often than this.</summary>
    private const long MouseRefreshMs = 40;

    /// <summary>Height of one history row including spacing.</summary>
    private const double HistoryRowHeight = 20;

    /// <summary>Gap to the screen edge.</summary>
    private const double ScreenMargin = 8;

    private readonly RawInputListener _listener = new();
    private readonly ObservableCollection<HistoryEntry> _history = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private int _historyLength;
    private long _lastMouseUpdate;
    private bool _userMoved;

    /// <summary>Raised on every captured input – used for recording.</summary>
    internal event EventHandler<InputEvent>? EventCaptured;

    public MainWindow(int historyLength)
    {
        InitializeComponent();

        HistoryList.ItemsSource = _history;
        ApplyHistoryLength(historyLength);

        _listener.Input += OnInput;
        _listener.MouseMoved += OnMouseMoved;
    }

    /// <summary>Change the history length at runtime (from the tray menu).</summary>
    public void ApplyHistoryLength(int length)
    {
        _historyLength = Math.Clamp(length, App.MinHistory, App.MaxHistory);
        HistoryHeader.Text = $"HISTORY · LAST {_historyLength}";

        // Reserve room for every history row so the window doesn't jump.
        HistoryList.MinHeight = _historyLength * HistoryRowHeight;

        while (_history.Count > _historyLength)
            _history.RemoveAt(_history.Count - 1);

        Reposition();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var source = (HwndSource)PresentationSource.FromVisual(this)!;
        source.AddHook(WndProcHook);

        if (!_listener.Attach(source.Handle))
        {
            LastLabel.Text = "Registration failed";
            LastTechnical.Text = $"RegisterRawInputDevices: Win32 error " +
                                 $"{System.Runtime.InteropServices.Marshal.GetLastWin32Error()}";
        }

        UpdateLayout();   // otherwise ActualHeight is still 0
        Reposition();
    }

    private IntPtr WndProcHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_listener.ProcessMessage(msg, wParam, lParam))
            handled = true;
        return IntPtr.Zero;
    }

    /// <summary>
    /// SizeToContent grows the window downward – so after every size change,
    /// re-anchor it so it doesn't run off the screen.
    /// </summary>
    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        Reposition();
    }

    /// <summary>Dock to the bottom-right; after a manual move, just keep it on screen.</summary>
    private void Reposition()
    {
        var work = SystemParameters.WorkArea;
        if (ActualWidth <= 0 || ActualHeight <= 0) return;

        if (!_userMoved)
        {
            Left = work.Right - ActualWidth - ScreenMargin;
            Top = work.Bottom - ActualHeight - ScreenMargin;
            return;
        }

        Left = Math.Min(Math.Max(work.Left, Left), Math.Max(work.Left, work.Right - ActualWidth));
        Top = Math.Min(Math.Max(work.Top, Top), Math.Max(work.Top, work.Bottom - ActualHeight));
    }

    private void OnCardDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        _userMoved = true;
        DragMove();
    }

    // Raw Input arrives via the hook directly on the UI thread, no dispatcher needed.
    private void OnInput(object? sender, InputEvent e)
    {
        var accent = AccentFor(e.Kind);

        LastLabel.Text = e.Label;
        LastTechnical.Text = e.Technical;

        LastHint.Text = e.Hint;
        LastHint.Foreground = accent;
        LastHint.Visibility = e.Hint.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        string device = e.Device.Line;
        LastDevice.Text = device;
        LastDevice.Visibility = device.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        _history.Insert(0, new HistoryEntry(e.Timestamp.ToString("HH:mm:ss"), e.Label, accent));
        while (_history.Count > _historyLength)
            _history.RemoveAt(_history.Count - 1);

        EmptyHistory.Visibility = Visibility.Collapsed;

        PulseDot.Fill = accent;
        Flash();

        EventCaptured?.Invoke(this, e);
    }

    private void OnMouseMoved(object? sender, MouseMoveInfo e)
    {
        long now = _clock.ElapsedMilliseconds;
        if (now - _lastMouseUpdate < MouseRefreshMs) return;
        _lastMouseUpdate = now;

        MouseRow.Visibility = Visibility.Visible;
        MouseLive.Text = $"Mouse  X {e.ScreenX,-6}Y {e.ScreenY,-6}" +
                         $"Δ {Delta(e.DeltaX)},{Delta(e.DeltaY)}  {(e.Absolute ? "absolute" : "relative")}";

        static string Delta(int value) => value.ToString("+0;-0;0").PadLeft(4);
    }

    private Media.Brush AccentFor(InputKind kind) => (Media.Brush)FindResource(kind switch
    {
        InputKind.Keyboard => "KeyboardBrush",
        InputKind.MouseButton or InputKind.MouseWheel => "MouseBrush",
        InputKind.Hid => "HidBrush",
        _ => "DeviceBrush",
    });

    /// <summary>Brief flash so repeated identical inputs are still visible.</summary>
    private void Flash()
    {
        LastLabel.BeginAnimation(OpacityProperty, new DoubleAnimation(0.35, 1.0, TimeSpan.FromMilliseconds(200)));
        PulseDot.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, 0.22, TimeSpan.FromMilliseconds(600)));
    }

    private sealed record HistoryEntry(string Time, string Label, Media.Brush Accent);
}
