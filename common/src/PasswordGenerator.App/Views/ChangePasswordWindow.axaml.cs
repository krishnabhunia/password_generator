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

    private readonly ChangePasswordViewModel _vm;
    private readonly WindowSizer _sizer;
    /// <summary>The part of the width the passwords pane gets; null while the divider is where it is by default.</summary>
    private double? _split;

    // The XAML loader needs a constructor without arguments.
    public ChangePasswordWindow() : this(new MainViewModel(AppState.Settings.Options, BuildInfo.DisplayVersion)) { }

    public ChangePasswordWindow(MainViewModel main, IKeyboardTyper? typer = null, ClipboardGuard? clipboard = null)
    {
        InitializeComponent();
        _sizer = new WindowSizer(this, Root);
        _sizer.Use(WindowPlacements.ChangeKey, SmallestWidth);
        Closing += (_, _) =>
        {
            _sizer.Save();
            AppState.Save();
        };
        _split = AppState.Settings.ChangeSplit;
        ApplySplit();
        // The divider reports a finished drag, and the arrow keys move it while it has the focus.
        Divider.DragCompleted += (_, _) => StoreSplit();
        Divider.KeyUp += (_, e) =>
        {
            if (e.Key is Key.Left or Key.Right) StoreSplit();
        };
        Divider.DoubleTapped += (_, _) => ResetSplit();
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

    /// <summary>The share of the width the passwords pane has been given; the default until the divider was dragged.</summary>
    public double SplitShare => PaneSplit.Normalize(_split);

    /// <summary>The passwords pane's width on screen.</summary>
    public double PasswordsPaneWidth => Panes.ColumnDefinitions[0].ActualWidth;

    /// <summary>The typing pane's width on screen.</summary>
    public double TypingPaneWidth => Panes.ColumnDefinitions[1].ActualWidth;

    /// <summary>Puts the divider back where it is by default (a double-click on it does this).</summary>
    public void ResetSplit()
    {
        _split = null;
        ApplySplit();
        AppState.Settings = AppState.Settings with { ChangeSplit = null };
    }

    /// <summary>
    /// Gives the two panes their shares. Both are star-sized, so they grow and shrink with the window, and
    /// their MinWidth keeps either from getting narrower than its content needs.
    /// </summary>
    private void ApplySplit()
    {
        var share = PaneSplit.Normalize(_split);
        Panes.ColumnDefinitions[0].Width = new GridLength(share, GridUnitType.Star);
        Panes.ColumnDefinitions[1].Width = new GridLength(1 - share, GridUnitType.Star);
    }

    /// <summary>
    /// Remembers where the user left the divider. The divider writes the panes' new sizes into the two column
    /// widths at once, so the place is read from those and not from the screen, which follows a moment later.
    /// A click that moved nothing is ignored: in a narrow window the panes are held at their smallest widths,
    /// and that must not replace the share the user chose in a wide one.
    /// </summary>
    private void StoreSplit()
    {
        var total = Panes.Bounds.Width;
        var passwords = Panes.ColumnDefinitions[0].Width;
        var typing = Panes.ColumnDefinitions[1].Width;
        var sum = passwords.Value + typing.Value;
        if (total > 0 && passwords.IsStar && typing.IsStar && sum > 0)
        {
            var width = PaneSplit.PasswordsWidth(passwords.Value / sum, total);
            if (Math.Abs(width - PaneSplit.PasswordsWidth(_split, total)) > 0.5)
            {
                _split = PaneSplit.ShareOf(width, total);
                AppState.Settings = AppState.Settings with { ChangeSplit = _split };
            }
        }
        // Back to shares that add up to one, also when nothing moved.
        ApplySplit();
    }
}
