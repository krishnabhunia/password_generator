using Avalonia.Controls;
using PasswordGenerator.App.Services;

namespace PasswordGenerator.App.Views;

public partial class TwoPaneView : UserControl
{
    /// <summary>The password's font size at the pane's smallest width; it grows with the password pane.</summary>
    public const double PasswordFontSize = 28;

    /// <summary>The smallest widths of the two panes; with the 6-pixel divider they make the design's smallest width.</summary>
    public const double MinChoicesWidth = 440;
    public const double MinPasswordWidth = 534;
    public const double DividerWidth = 6;

    public TwoPaneView()
    {
        InitializeComponent();
        Divider = new PaneDivider(Panes, DividerSplitter, MinChoicesWidth, MinPasswordWidth);
        PasswordText.Follow(PwdPane, PwdList, PasswordFontSize, SmallestPasswordPaneWidth);
    }

    /// <summary>The password pane's content width at its smallest (its margins taken off).</summary>
    public double SmallestPasswordPaneWidth => MinPasswordWidth - PwdPane.Margin.Left - PwdPane.Margin.Right;

    /// <summary>The draggable divider between the choices and the password.</summary>
    public PaneDivider Divider { get; }
}
