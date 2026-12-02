namespace PasswordGenerator.Core;

/// <summary>
/// How the Change a password window shares its width between the passwords pane (left) and the typing pane
/// (right). The share is the part of the width the passwords pane gets; both panes grow with the window, and
/// neither gets narrower than it was before the divider could be dragged.
/// </summary>
public static class PaneSplit
{
    /// <summary>The narrowest the passwords pane may be.</summary>
    public const double PasswordsMin = 480;
    /// <summary>The narrowest the typing pane may be.</summary>
    public const double TypingMin = 500;
    /// <summary>The share before the user drags the divider: the proportion of the two smallest widths.</summary>
    public const double Default = PasswordsMin / (PasswordsMin + TypingMin);

    private const double Smallest = 0.05;
    private const double Largest = 0.95;

    /// <summary>A usable share; nothing saved or a damaged value gives the default.</summary>
    public static double Normalize(double? share) =>
        share is { } s && double.IsFinite(s) && s > 0 && s < 1 ? Math.Clamp(s, Smallest, Largest) : Default;

    /// <summary>The width of the passwords pane in a window of this width: its share, kept inside both panes' smallest widths.</summary>
    public static double PasswordsWidth(double? share, double total)
    {
        if (!double.IsFinite(total) || total <= 0) return PasswordsMin;
        var most = Math.Max(PasswordsMin, total - TypingMin);
        return Math.Clamp(Normalize(share) * total, PasswordsMin, most);
    }

    /// <summary>The share a pane width stands for, as it is saved after the divider was dragged.</summary>
    public static double ShareOf(double passwordsWidth, double total) =>
        double.IsFinite(total) && total > 0 ? Normalize(passwordsWidth / total) : Default;
}
