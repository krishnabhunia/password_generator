using Avalonia.Controls;
using PasswordGenerator.App.Services;
using PasswordGenerator.Core;

namespace PasswordGenerator.App.Views;

/// <summary>
/// A draggable divider between the two panes of a window (design B, 3 Dec 2026): both panes are star columns,
/// so they share any extra width; the <see cref="GridSplitter"/> between them moves within each pane's smallest
/// width; the place is remembered as a share in the window's placement (<see cref="WindowSizer.Split"/>);
/// a double-click puts it back. Used by the Change a password window and the Two-pane designs of the main window.
/// The grid needs three columns: left pane, divider, right pane, and the splitter must be its direct child.
/// </summary>
public sealed class PaneDivider
{
    private readonly Grid _panes;
    private readonly GridSplitter _divider;
    private readonly double _minLeft;
    private readonly double _minRight;
    private WindowSizer? _sizer;

    public PaneDivider(Grid panes, GridSplitter divider, double minLeft, double minRight)
    {
        _panes = panes;
        _divider = divider;
        _minLeft = minLeft;
        _minRight = minRight;
        panes.ColumnDefinitions[0].MinWidth = minLeft;
        panes.ColumnDefinitions[2].MinWidth = minRight;
        divider.DragCompleted += (_, _) => Record();
        divider.KeyUp += (_, _) => Record();
        divider.DoubleTapped += (_, e) =>
        {
            Reset();
            e.Handled = true;
        };
        Apply();
    }

    /// <summary>The left pane's share when the divider is where it starts.</summary>
    public double DefaultSplit => _minLeft / (_minLeft + _minRight);

    /// <summary>The left pane's share of the two panes now.</summary>
    public double CurrentSplit
    {
        get
        {
            var left = _panes.ColumnDefinitions[0].ActualWidth;
            var right = _panes.ColumnDefinitions[2].ActualWidth;
            return left + right > 0 ? left / (left + right) : DefaultSplit;
        }
    }

    /// <summary>Connects the divider to the window's remembered placement and applies the share saved there.</summary>
    public void Attach(WindowSizer sizer)
    {
        if (_sizer is not null) _sizer.PlacementApplied -= Apply;
        _sizer = sizer;
        sizer.PlacementApplied += Apply;
        Apply();
    }

    /// <summary>Stops following the window's placement (the pane is being replaced).</summary>
    public void Detach()
    {
        if (_sizer is not null) _sizer.PlacementApplied -= Apply;
        _sizer = null;
    }

    /// <summary>Puts the divider back where it starts.</summary>
    public void Reset()
    {
        if (_sizer is not null) _sizer.Split = 0;
        Apply();
    }

    /// <summary>Sizes the panes by the remembered share: both grow with the window in that proportion.</summary>
    public void Apply()
    {
        var saved = _sizer?.Split ?? 0;
        var share = saved > 0 && saved < 1 ? saved : DefaultSplit;
        _panes.ColumnDefinitions[0].Width = new GridLength(share, GridUnitType.Star);
        _panes.ColumnDefinitions[2].Width = new GridLength(1 - share, GridUnitType.Star);
    }

    /// <summary>After a drag: remembers where the divider is, as a share, so it keeps its place when the window changes size.</summary>
    private void Record()
    {
        var total = _panes.ColumnDefinitions[0].ActualWidth + _panes.ColumnDefinitions[2].ActualWidth;
        // At the smallest size the divider cannot move: a click there keeps the remembered place.
        if (total <= _minLeft + _minRight + 0.5) return;
        // The splitter has just set the columns' star values; the layout may not have caught up yet,
        // so the share is read from those values, not from the columns' last measured widths.
        var w0 = _panes.ColumnDefinitions[0].Width;
        var w2 = _panes.ColumnDefinitions[2].Width;
        var left = w0.IsStar && w2.IsStar && w0.Value + w2.Value > 0
            ? total * w0.Value / (w0.Value + w2.Value)
            : _panes.ColumnDefinitions[0].ActualWidth;
        var share = WindowPlacements.SplitShare(left, total - left, _minLeft, _minRight, DefaultSplit);
        if (_sizer is not null) _sizer.Split = Math.Abs(share - DefaultSplit) < 0.0005 ? 0 : share;
        Apply();
    }
}
