using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Input.Platform;
using PasswordGenerator.App.Services;
using PasswordGenerator.App.ViewModels;
using PasswordGenerator.Core;

namespace PasswordGenerator.App.Views;

public partial class ChangePasswordWindow : Window
{
    /// <summary>The window's smallest (and first) width.</summary>
    public const double SmallestWidth = 980;

    /// <summary>The smallest widths of the two panes; with the 6-pixel divider they make the smallest window.</summary>
    public const double MinPasswordsWidth = 480;
    public const double MinTypingWidth = 494;
    public const double DividerWidth = 6;

    /// <summary>The passwords pane's share when the divider is where it starts.</summary>
    public static double DefaultSplit => MinPasswordsWidth / (MinPasswordsWidth + MinTypingWidth);

    private readonly ChangePasswordViewModel _vm;
    private readonly WindowSizer _sizer;

    // The XAML loader needs a constructor without arguments.
    public ChangePasswordWindow() : this(new MainViewModel(AppState.Settings.Options, BuildInfo.DisplayVersion)) { }

    public ChangePasswordWindow(MainViewModel main, IKeyboardTyper? typer = null, ClipboardGuard? clipboard = null)
    {
        InitializeComponent();
        _sizer = new WindowSizer(this, Root);
        _sizer.Use(WindowPlacements.ChangeKey, SmallestWidth);
        ApplySplit();
        Divider.DragCompleted += (_, _) => RecordSplit();
        Divider.KeyUp += (_, _) => RecordSplit();
        Divider.DoubleTapped += (_, e) =>
        {
            ResetSplit();
            e.Handled = true;
        };
        Closing += (_, _) =>
        {
            _sizer.Save();
            AppState.Save();
        };
        clipboard ??= AppState.CopyGuard ?? new ClipboardGuard(PasswordClipboard.Create(
            () => TryGetPlatformHandle()?.Handle ?? IntPtr.Zero, () => Clipboard));
        _vm = new ChangePasswordViewModel(main, AppState.CurrentPasswordStore(), typer ?? KeyboardTyper.Create(),
            AppState.Settings.TypingOrder, AppState.Settings.Delays(), clipboard);
        DataContext = _vm;
        _vm.ClipboardReader = async () => Clipboard is { } reader ? await reader.TryGetTextAsync() : null;
        _vm.ClearSeconds = () => AppState.Settings.ClipboardClearSeconds;
        // Ctrl+Shift+C copies the new password, also while the current password box has the focus.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.C || e.KeyModifiers != (KeyModifiers.Control | KeyModifiers.Shift)) return;
            _vm.CopyNewCommand.Execute(null);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        _vm.OrderChanged += order =>
        {
            AppState.Settings = AppState.Settings with { TypingOrder = order };
            AppState.Save();
        };
        // Coming back from the website or app: that is now "the window used last".
        Activated += (_, _) => _vm.RefreshTarget();
        _vm.DelaysChanged += delays =>
        {
            AppState.Settings = AppState.Settings with { CharDelayMs = delays.CharMs, TabDelayMs = delays.KeyMs };
            AppState.Save();
        };
        Closed += (_, _) => _vm.Detach();
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            Close();
            e.Handled = true;
        };
    }

    public ChangePasswordViewModel ViewModel => _vm;

    /// <summary>Resizing, the smallest size and the remembered placement of this window.</summary>
    public WindowSizer Sizer => _sizer;

    /// <summary>The passwords pane's share of the two panes now.</summary>
    public double CurrentSplit
    {
        get
        {
            var left = Panes.ColumnDefinitions[0].ActualWidth;
            var right = Panes.ColumnDefinitions[2].ActualWidth;
            return left + right > 0 ? left / (left + right) : DefaultSplit;
        }
    }

    /// <summary>Puts the divider back where it starts (double-click on it).</summary>
    public void ResetSplit()
    {
        _sizer.Split = 0;
        ApplySplit();
    }

    /// <summary>Sizes the panes by the remembered share: both grow with the window in that proportion.</summary>
    private void ApplySplit()
    {
        var share = _sizer.Split > 0 && _sizer.Split < 1 ? _sizer.Split : DefaultSplit;
        Panes.ColumnDefinitions[0].Width = new GridLength(share, GridUnitType.Star);
        Panes.ColumnDefinitions[2].Width = new GridLength(1 - share, GridUnitType.Star);
    }

    /// <summary>After a drag: remembers where the divider is, as a share, so it keeps its place when the window changes size.</summary>
    private void RecordSplit()
    {
        var total = Panes.ColumnDefinitions[0].ActualWidth + Panes.ColumnDefinitions[2].ActualWidth;
        // At the smallest size the divider cannot move: a click there keeps the remembered place.
        if (total <= MinPasswordsWidth + MinTypingWidth + 0.5) return;
        // The splitter has just set the columns' star values; the layout may not have caught up yet,
        // so the share is read from those values, not from the columns' last measured widths.
        var w0 = Panes.ColumnDefinitions[0].Width;
        var w2 = Panes.ColumnDefinitions[2].Width;
        var left = w0.IsStar && w2.IsStar && w0.Value + w2.Value > 0
            ? total * w0.Value / (w0.Value + w2.Value)
            : Panes.ColumnDefinitions[0].ActualWidth;
        var right = total - left;
        var share = WindowPlacements.SplitShare(left, right, MinPasswordsWidth, MinTypingWidth, DefaultSplit);
        _sizer.Split = Math.Abs(share - DefaultSplit) < 0.0005 ? 0 : share;
        ApplySplit();
    }
}
