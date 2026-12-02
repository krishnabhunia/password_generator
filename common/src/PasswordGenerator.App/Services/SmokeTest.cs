using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Input;
using Avalonia.Interactivity;
using PasswordGenerator.Core;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using PasswordGenerator.App.ViewModels;
using PasswordGenerator.App.Views;

namespace PasswordGenerator.App.Services;

/// <summary>
/// Self-test used by the pipeline: opens every design and window, checks that nothing is cut off,
/// and saves a picture of each. Start the app with --smoke-test &lt;folder&gt;.
/// </summary>
/// <summary>
/// A fixed, repeatable sequence for the self-test. It is NOT random and must never be used for a real password:
/// the pictures the self-test saves and publishes show only these sample passwords.
/// </summary>
public sealed class SampleRandomSource : PasswordGenerator.Core.IRandomSource
{
    private uint _state = 20261110;

    public int Next(int exclusiveMax)
    {
        _state = _state * 1664525 + 1013904223;
        return (int)((_state >> 8) % (uint)exclusiveMax);
    }
}

/// <summary>Self-test stand-in for the typer: names a sample window and never types anything.</summary>
public sealed class SampleTyper : IKeyboardTyper
{
    public bool Available => true;
    public TargetWindow? Target { get; set; } = new(new IntPtr(1), "Change your password – Sample window");
    public int TimesTyped { get; private set; }
    public IntPtr LastHandle { get; private set; }
    public IReadOnlyList<TypingAction> LastPlan { get; private set; } = Array.Empty<TypingAction>();
    public TypingDelays? LastDelays { get; private set; }

    public TargetWindow? FindTarget() => Target;

    public Task<TypeResult> TypeAsync(IntPtr target, IReadOnlyList<TypingAction> plan, TypingDelays delays, CancellationToken ct = default)
    {
        TimesTyped++;
        LastHandle = target;
        LastPlan = plan;
        LastDelays = delays;
        return Task.FromResult(new TypeResult(true, ""));
    }
}

/// <summary>Self-test stand-in for the clipboard: holds text in memory and never touches the real clipboard.</summary>
public sealed class SampleClipboard : IPasswordClipboard
{
    public string? Text { get; set; }
    public int Clears { get; private set; }
    public bool KeepsOutOfHistory => true;
    public Task SetAsync(string text) { Text = text; return Task.CompletedTask; }
    public Task<string?> GetAsync() => Task.FromResult(Text);
    public Task ClearAsync() { Text = null; Clears++; return Task.CompletedTask; }
}

/// <summary>A window with three boxes that the self-test types into, to prove the typing really arrives.</summary>
public sealed class TypingProbeWindow : Window
{
    public TextBox First { get; } = new();
    public TextBox Second { get; } = new();
    public TextBox Third { get; } = new();
    public bool EnterPressed { get; private set; }

    public TypingProbeWindow()
    {
        Title = "Password Generator typing probe";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        Content = new StackPanel { Margin = new Thickness(16), Spacing = 8, Children = { First, Second, Third } };
        AddHandler(KeyDownEvent, (_, e) => { if (e.Key == Key.Enter) EnterPressed = true; }, RoutingStrategies.Tunnel);
    }
}

public static class SmokeTest
{
    // Every window must fit a 768-pixel-high screen with the taskbar and title bar (about 749 usable).
    // A taller window is silently cut off there, which is how the build machine caught one.
    private const double MaxHeight = 740;

    public static async Task<int> RunAsync(MainWindow window, MainViewModel vm, string dir)
    {
        var log = new StringBuilder();
        var failures = new List<string>();
        try
        {
            Directory.CreateDirectory(dir);
            if (string.Equals(Path.GetFullPath(AppState.DataDir), Path.GetFullPath(AppState.DefaultDataDir), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The self-test must not run on the user's real data folder.");
            foreach (var design in DesignInfo.All)
            {
                window.ApplyDesign(design.Id);
                Reset(vm);
                await Settle();
                var normal = Check(window, design.Id, failures);
                log.AppendLine($"{design.Id}: {window.ClientSize.Width:0}x{normal:0}");
                Save(window, Path.Combine(dir, design.Id + ".png"));

                // Longest password with the highest minimums: the window must not change height.
                vm.Length = 64;
                foreach (var e in vm.AllElements) e.Min = 9;
                await Settle();
                var longest = Check(window, design.Id + " (64 characters)", failures);
                if (Math.Abs(longest - normal) > 0.5) failures.Add($"{design.Id}: height changes from {normal:0} to {longest:0} with a 64-character password");
                if (vm.Password.Length != 64) failures.Add($"{design.Id}: expected 64 characters, got {vm.Password.Length}");
                Save(window, Path.Combine(dir, design.Id + "-64.png"));

                // Nothing switched on: the hint is shown instead of a password.
                foreach (var e in vm.AllElements) e.IsOn = false;
                await Settle();
                Check(window, design.Id + " (nothing on)", failures);
                if (!vm.IsEmpty) failures.Add($"{design.Id}: a password was made with every element off");
                Save(window, Path.Combine(dir, design.Id + "-empty.png"));

                // A few special characters only, to show chips in both states.
                Reset(vm);
                vm.ClearSymbolsCommand.Execute(null);
                foreach (var s in vm.Symbols.Take(5)) s.ToggleCommand.Execute(null);
                vm.Digits.IsOn = false;
                await Settle();
                Check(window, design.Id + " (some chips)", failures);
                if (vm.Password.Any(char.IsDigit)) failures.Add($"{design.Id}: digits appear although they are off");
                Save(window, Path.Combine(dir, design.Id + "-chips.png"));
            }

            // The update button at the top right.
            window.ApplyDesign(DesignInfo.All[0].Id);
            Reset(vm);
            vm.UpdateText = "Update to v9.9.9";
            await Settle();
            Check(window, "update button", failures);
            Save(window, Path.Combine(dir, "update-button.png"));
            vm.UpdateText = null;

            foreach (var design in new[] { DesignInfo.All[0], DesignInfo.All[1] })
            {
                window.ApplyDesign(design.Id);
                await Settle();
                var settings = new SettingsWindow(window);
                settings.Show();
                await Settle();
                Check(settings, "Settings " + design.Id, failures);
                Save(settings, Path.Combine(dir, $"settings-{design.Id}.png"));
                settings.Close();

                var info = new InfoWindow();
                info.Show();
                for (var tab = 0; tab < info.TabCount; tab++)
                {
                    info.SelectTab(tab);
                    await Settle();
                    Save(info, Path.Combine(dir, $"info-{design.Id}-{tab + 1}.png"));
                }
                if (info.TabCount != 4) failures.Add("The Info window should have 4 tabs, it has " + info.TabCount);
                info.Close();
            }
            // The Change a password window, in a light and a dark design.
            const string sampleCurrent = "Old-Sample-1!";
            foreach (var design in new[] { DesignInfo.All[0], DesignInfo.All[1] })
            {
                window.ApplyDesign(design.Id);
                Reset(vm);
                await Settle();
                var sampleClipboard = new SampleClipboard();
                var change = window.ShowChangePassword(new SampleTyper(), new ClipboardGuard(sampleClipboard));
                var cvm = change.ViewModel;
                cvm.Current = "";
                await Settle();
                Check(change, "Change a password (nothing pasted) " + design.Id, failures);
                if (cvm.CanType) failures.Add("Typing is offered although no current password was pasted");
                Save(change, Path.Combine(dir, $"change-{design.Id}-empty.png"));

                cvm.Current = sampleCurrent;
                await Settle();
                var height = Check(change, "Change a password " + design.Id, failures);
                if (!cvm.CanType) failures.Add("Typing is not offered although everything is filled in: " + cvm.Problem);
                Save(change, Path.Combine(dir, $"change-{design.Id}.png"));

                // Copy: the button reads "Copied" and a note says when the clipboard is cleared.
                cvm.CopyNewCommand.Execute(null);
                if (cvm.LastCopy is { } copying) await copying;
                await Settle();
                var copiedHeight = Check(change, "Change a password (copied) " + design.Id, failures);
                if (Math.Abs(copiedHeight - height) > 0.5) failures.Add($"Change a password {design.Id}: height changes from {height:0} to {copiedHeight:0} after Copy");
                if (sampleClipboard.Text != vm.Password || !cvm.NewCopied) failures.Add("Copy did not put the new password on the clipboard");
                Save(change, Path.Combine(dir, $"change-{design.Id}-copied.png"));

                // Everything shown and the longest order, to see the chips wrap.
                cvm.ShowCurrent = true;
                cvm.ShowNew = true;
                while (cvm.Steps.Count < TypingOrder.MaxSteps) cvm.Adders[cvm.Steps.Count % cvm.Adders.Count].Command.Execute(null);
                await Settle();
                // The window grows with a long order; Check makes sure it still fits the screen and nothing is cut off.
                var tallest = Check(change, "Change a password (12 steps) " + design.Id, failures);
                Save(change, Path.Combine(dir, $"change-{design.Id}-shown.png"));
                cvm.ResetCommand.Execute(null);

                // After typing: one line of feedback, and nothing else changes.
                cvm.TypeCommand.Execute(null);
                await Settle();
                Check(change, "Change a password (after typing) " + design.Id, failures);
                if (!cvm.IsIdle || !cvm.ShowLastTyped) failures.Add("After typing the window should be ready again and say what was typed");
                Save(change, Path.Combine(dir, $"change-{design.Id}-typed.png"));
                log.AppendLine($"Change a password {design.Id}: {change.ClientSize.Width:0}x{height:0} ({tallest:0} high with 12 steps)");

                // Closing and opening again stands in for a restart: the current password must come back (Windows only).
                cvm.Current = sampleCurrent;
                change.Close();
                await Settle();
                var again = window.ShowChangePassword(new SampleTyper());
                var expected = OperatingSystem.IsWindows() ? sampleCurrent : "";
                if (again.ViewModel.Current != expected) failures.Add("The current password did not come back after reopening the window");
                again.ViewModel.Current = "";
                again.Close();
                await Settle();
            }
            await ChangeRules(window, vm, failures, log);
            if (File.Exists(AppState.CurrentPasswordPath)) failures.Add("Forgetting the current password left its file behind");
            log.AppendLine(OperatingSystem.IsWindows() ? "Encrypted store: saved, read back and removed" : "Encrypted store: not available on this system, nothing written");

            await TypingCheck(failures, log);
            await ClipboardCheck(window, failures, log);
            await ResizeRules(window, vm, dir, failures, log);
            window.ApplyDesign(DesignInfo.All[0].Id);
        }
        catch (Exception e)
        {
            failures.Add("Exception: " + e);
        }

        var result = (failures.Count == 0 ? "PASSED" : "FAILED") + Environment.NewLine + log + string.Join(Environment.NewLine, failures);
        File.WriteAllText(Path.Combine(dir, "smoke-result.txt"), result);
        return failures.Count == 0 ? 0 : 1;
    }

    /// <summary>The rules of the Change a password window.</summary>
    private static async Task ChangeRules(MainWindow window, MainViewModel vm, List<string> failures, StringBuilder log)
    {
        const string sampleCurrent = "Old-Sample-1!";
        var typer = new SampleTyper();
        var clipboard = new SampleClipboard();
        var guard = new ClipboardGuard(clipboard);
        var change = window.ShowChangePassword(typer, guard);
        var cvm = change.ViewModel;
        cvm.Current = sampleCurrent;
        await Settle();

        // 1. A different window is in front than the one named on screen: nothing may be typed.
        typer.Target = new TargetWindow(new IntPtr(2), "Some other window");
        cvm.TypeCommand.Execute(null);
        await Settle();
        if (typer.TimesTyped != 0) failures.Add("Change rules: typed into a window other than the one that was shown");
        if (!cvm.Problem.Contains("changed") || !cvm.TargetTitle.Contains("Some other window"))
            failures.Add("Change rules: a changed target window was not reported: " + cvm.Problem);

        // 2. The delays chosen in the window are the ones the typer gets, and they are remembered.
        cvm.CharDelayMs = 35;
        cvm.TabDelayMs = 250;
        cvm.CharDelayUpCommand.Execute(null);   // 40
        cvm.TabDelayDownCommand.Execute(null);  // 200
        var typed = vm.Password;
        cvm.TypeCommand.Execute(null);
        await Settle();
        if (typer.TimesTyped != 1 || typer.LastHandle != new IntPtr(2)) failures.Add("Change rules: typing did not run once into the shown window");
        if (typer.LastPlan.OfType<TypingAction.Text>().Count(t => t.Value == typed) != 2) failures.Add("Change rules: the typed plan does not carry the new password twice");
        if (typer.LastDelays != new TypingDelays(40, 200)) failures.Add($"Change rules: the typer got delays {typer.LastDelays}, expected 40 ms and 200 ms");
        if (AppState.Settings.Delays() != new TypingDelays(40, 200)) failures.Add("Change rules: the delays were not saved in the settings");
        cvm.CharDelayMs = 99999;
        cvm.TabDelayMs = -5;
        if (cvm.CharDelayMs != TypingDelays.MaxCharMs || cvm.TabDelayMs != 0) failures.Add("Change rules: the delays are not kept inside their limits");

        // 3. Typing changes nothing: the current password and the new password are both as they were.
        if (cvm.Current != sampleCurrent) failures.Add("Change rules: the current password changed without the user changing it");
        if (vm.Password != typed || cvm.NewPassword != typed) failures.Add("Change rules: the new password was replaced after typing");
        if (!cvm.IsIdle || !cvm.LastTyped.Contains("was not changed")) failures.Add("Change rules: after typing the window is not ready again: " + cvm.LastTyped);

        // 4. Only the user changes the current password; New changes only the new one.
        cvm.NewCommand.Execute(null);
        if (vm.Password == typed) failures.Add("Change rules: New did not make another new password");
        if (cvm.Current != sampleCurrent) failures.Add("Change rules: New changed the current password");

        // 5. Copy: the whole new password, also while hidden; Ctrl+Shift+C does the same; the Settings time is used.
        await CopyRules(change, cvm, vm, clipboard, guard, sampleCurrent, failures);

        // 6. The window closes whenever the user wants, and the current password is still there afterwards.
        change.Close();
        await Settle();
        if (change.IsVisible) failures.Add("Change rules: the window did not close");
        var again = window.ShowChangePassword(new SampleTyper());
        var kept = OperatingSystem.IsWindows() ? sampleCurrent : "";
        if (again.ViewModel.Current != kept) failures.Add("Change rules: the current password was not kept after closing the window");
        if (again.ViewModel.Delays != new TypingDelays(TypingDelays.MaxCharMs, 0)) failures.Add("Change rules: the delays did not come back after reopening the window");
        again.ViewModel.CharDelayMs = TypingDelays.DefaultCharMs;
        again.ViewModel.TabDelayMs = TypingDelays.DefaultKeyMs;
        again.ViewModel.Current = "";
        again.Close();
        await Settle();
        log.AppendLine("Change rules: shown window only, delays passed on and saved, nothing changes after typing");
    }

    /// <summary>
    /// Resizable windows (design A): never smaller than today's size, the right side takes the extra width,
    /// the password's text grows, and the size is remembered.
    /// </summary>
    private static async Task ResizeRules(MainWindow window, MainViewModel vm, string dir, List<string> failures, StringBuilder log)
    {
        var sizes = new List<string>();
        foreach (var design in DesignInfo.All)
        {
            var name = "Resize " + design.Id;
            window.ApplyDesign(design.Id);
            window.Sizer.Reset();
            Reset(vm);
            await Settle();
            var smallest = window.ClientSize;
            if (!window.CanResize) failures.Add($"{name}: the window cannot be resized");
            if (Math.Abs(window.MinWidth - design.Width) > 0.5 || Math.Abs(window.MinHeight - smallest.Height) > 1)
                failures.Add($"{name}: the smallest size is {window.MinWidth:0}x{window.MinHeight:0}, expected today's size {design.Width:0}x{smallest.Height:0}");
            if (window.GetVisualDescendants().OfType<ItemsControl>().FirstOrDefault(c => c.Name == "PwdList") is not { } list)
            {
                failures.Add($"{name}: the password's characters were not found");
                continue;
            }
            var baseFont = list.FontSize;
            var listWidth = list.Bounds.Width;

            // Smaller than today's size is refused.
            window.Sizer.Resize(design.Width - 200, smallest.Height - 200);
            await Settle();
            if (Math.Abs(window.ClientSize.Width - smallest.Width) > 1 || Math.Abs(window.ClientSize.Height - smallest.Height) > 1)
                failures.Add($"{name}: the window became {window.ClientSize.Width:0}x{window.ClientSize.Height:0}, smaller than today's {smallest.Width:0}x{smallest.Height:0}");

            // Larger: the screen may limit how much, so the rules are checked against the size the window really got.
            var wanted = OnScreen(window, design.Width + 320, smallest.Height + 90);
            window.Sizer.Resize(wanted.Width, wanted.Height);
            await Settle();
            var big = window.ClientSize;
            var wider = big.Width - smallest.Width;
            if (wider < -0.5 || big.Height < smallest.Height - 0.5) failures.Add($"{name}: resizing made the window smaller ({big.Width:0}x{big.Height:0})");
            if (wider < 20 && design.Width < 900) failures.Add($"{name}: the window did not get wider ({big.Width:0})");
            Check(window, name, failures, limitHeight: false);
            // Design A: the password takes the extra width, and its text grows with the window up to 1.5 times.
            if (Math.Abs(list.Bounds.Width - listWidth - wider) > 2)
                failures.Add($"{name}: the window is {wider:0} wider but the password got {list.Bounds.Width - listWidth:0} more");
            var font = WindowPlacements.TextSize(baseFont, big.Width, design.Width);
            if (Math.Abs(list.FontSize - font) > 0.01) failures.Add($"{name}: the password's text is {list.FontSize} at width {big.Width:0}, expected {font}");
            if (list.FontSize > baseFont * WindowPlacements.MaxTextScale + 0.01) failures.Add($"{name}: the password's text grew past 1.5 times");
            Save(window, Path.Combine(dir, $"resized-{design.Id}.png"));

            vm.Length = 64;
            foreach (var e in vm.AllElements) e.Min = 9;
            await Settle();
            Check(window, name + " (64 characters)", failures, limitHeight: false);
            Reset(vm);
            await Settle();

            // Another design and back: every design remembers its own size.
            var other = DesignInfo.All.First(d => d.Width != design.Width);
            window.ApplyDesign(other.Id);
            await Settle();
            if (Math.Abs(window.MinWidth - other.Width) > 0.5) failures.Add($"{name}: after switching to {other.Id} the smallest width is {window.MinWidth:0}");
            window.ApplyDesign(design.Id);
            await Settle();
            if (Math.Abs(window.ClientSize.Width - big.Width) > 1 || Math.Abs(window.ClientSize.Height - big.Height) > 1)
                failures.Add($"{name}: the size {big.Width:0}x{big.Height:0} was not remembered, the window is {window.ClientSize.Width:0}x{window.ClientSize.Height:0}");
            sizes.Add($"{design.Id} {smallest.Width:0}x{smallest.Height:0} to {big.Width:0}x{big.Height:0} (text {baseFont} to {list.FontSize})");

            // Back to today's size, with the height following the content again.
            window.Sizer.Reset();
            await Settle();
            if (Math.Abs(window.ClientSize.Width - smallest.Width) > 1 || Math.Abs(window.ClientSize.Height - smallest.Height) > 1)
                failures.Add($"{name}: after a reset the window is {window.ClientSize.Width:0}x{window.ClientSize.Height:0}, expected {smallest.Width:0}x{smallest.Height:0}");
            if (!window.Sizer.FollowsContent) failures.Add($"{name}: after a reset the height does not follow the content");
        }
        log.AppendLine("Resize: " + string.Join("; ", sizes));

        // Maximize and restore.
        window.ApplyDesign(DesignInfo.All[0].Id);
        Reset(vm);
        await Settle();
        var before = window.ClientSize;
        window.WindowState = WindowState.Maximized;
        await Settle();
        await Settle();
        var maximized = window.ClientSize;
        if (window.WindowState == WindowState.Maximized && (maximized.Width > before.Width + 1 || maximized.Height > before.Height + 1))
        {
            Check(window, "Maximized", failures, limitHeight: false);
            Save(window, Path.Combine(dir, "maximized.png"));
            window.Sizer.Save();
            var saved = AppState.Settings.Windows?.GetValueOrDefault(WindowPlacements.MainKey(DesignInfo.All[0].Id));
            if (saved is not { Maximized: true }) failures.Add("Maximized: the maximized state was not remembered");
            else if (Math.Abs(saved.Width - before.Width) > 1 || saved.Height != 0)
                failures.Add($"Maximized: the size to restore to was saved as {saved.Width:0}x{saved.Height:0}, expected {before.Width:0} wide with the height following the content");
            window.WindowState = WindowState.Normal;
            await Settle();
            await Settle();
            if (Math.Abs(window.ClientSize.Width - before.Width) > 1 || Math.Abs(window.ClientSize.Height - before.Height) > 1)
                failures.Add($"Maximized: restoring gave {window.ClientSize.Width:0}x{window.ClientSize.Height:0}, expected {before.Width:0}x{before.Height:0}");
            // The height still follows the content after maximize and restore.
            vm.UpdateText = "Update to v9.9.9";
            await Settle();
            if (window.ClientSize.Height < before.Height + 10) failures.Add("Maximized: after restoring, the window no longer grows with its content");
            vm.UpdateText = null;
            await Settle();
            if (Math.Abs(window.ClientSize.Height - before.Height) > 1) failures.Add("Maximized: after restoring, the window no longer shrinks with its content");

            // A design chosen while the window is maximized keeps its own size: nothing of the design before it is saved under its name.
            var compact = DesignInfo.All.First(d => d.Id == "Compact");
            window.WindowState = WindowState.Maximized;
            await Settle();
            await Settle();
            window.ApplyDesign(compact.Id);
            await Settle();
            if (window.WindowState != WindowState.Maximized) failures.Add("Maximized: choosing another design ended the maximized state");
            Check(window, "Maximized Compact", failures, limitHeight: false);
            window.Sizer.Save();
            var savedCompact = AppState.Settings.Windows?.GetValueOrDefault(WindowPlacements.MainKey(compact.Id));
            if (savedCompact is not { Maximized: true } || Math.Abs(savedCompact.Width - compact.Width) > 1 || savedCompact.Height != 0)
                failures.Add($"Maximized: Compact, chosen while maximized, was saved as {savedCompact?.Width:0}x{savedCompact?.Height:0}, expected {compact.Width:0} wide with the height following the content");
            window.WindowState = WindowState.Normal;
            await Settle();
            await Settle();
            if (Math.Abs(window.ClientSize.Width - compact.Width) > 1 || Math.Abs(window.ClientSize.Height - window.Sizer.SmallestHeight) > 1 || !window.Sizer.FollowsContent)
                failures.Add($"Maximized: restoring in Compact gave {window.ClientSize.Width:0}x{window.ClientSize.Height:0}, expected {compact.Width:0}x{window.Sizer.SmallestHeight:0} following the content");
            var compactSize = window.ClientSize;
            window.Sizer.Reset();
            window.ApplyDesign(DesignInfo.All[0].Id);
            await Settle();
            log.AppendLine($"Maximize: {before.Width:0}x{before.Height:0} to {maximized.Width:0}x{maximized.Height:0} and back; Compact chosen while maximized restores to {compactSize.Width:0}x{compactSize.Height:0}");
        }
        else if (OperatingSystem.IsWindows())
        {
            failures.Add($"Maximized: the window did not maximize (state {window.WindowState}, {maximized.Width:0}x{maximized.Height:0})");
        }
        else
        {
            window.WindowState = WindowState.Normal;
            await Settle();
            log.AppendLine("Maximize: skipped (no window manager on this system)");
        }
        window.Sizer.Reset();
        await Settle();

        // The Change a password window: both panes share the extra width, the divider can be dragged, and size and divider come back after closing.
        var change = window.ShowChangePassword(new SampleTyper(), new ClipboardGuard(new SampleClipboard()));
        change.Sizer.Reset();
        change.ViewModel.Current = "Old-Sample-1!";
        await Settle();
        var small = change.ClientSize;
        var target = change.FindControl<TextBlock>("TargetText");
        var current = change.FindControl<TextBox>("CurrentBox");
        var targetWidth = target?.Bounds.Width ?? 0;
        var currentWidth = current?.Bounds.Width ?? 0;
        if (!change.CanResize) failures.Add("Resize Change a password: the window cannot be resized");
        if (Math.Abs(change.MinWidth - ChangePasswordWindow.SmallestWidth) > 0.5 || Math.Abs(change.MinHeight - small.Height) > 1)
            failures.Add($"Resize Change a password: the smallest size is {change.MinWidth:0}x{change.MinHeight:0}, expected {small.Width:0}x{small.Height:0}");
        var wantedChange = OnScreen(change, small.Width + 240, small.Height + 80);
        change.Sizer.Resize(wantedChange.Width, wantedChange.Height);
        await Settle();
        var large = change.ClientSize;
        Check(change, "Resize Change a password", failures, limitHeight: false);
        var extra = large.Width - small.Width;
        var smallLeft = PaneSplit.PasswordsMin * small.Width / ChangePasswordWindow.SmallestWidth;
        if (target is null || current is null) failures.Add("Resize Change a password: the panes were not found");
        else
        {
            // Design B: both panes grow, in the proportion of their smallest widths (480 : 500).
            var left = PaneSplit.PasswordsWidth(null, large.Width);
            if (Math.Abs(change.PasswordsPaneWidth - left) > 1 || Math.Abs(change.TypingPaneWidth - (large.Width - left)) > 1)
                failures.Add($"Resize Change a password: at {large.Width:0} wide the panes are {change.PasswordsPaneWidth:0} and {change.TypingPaneWidth:0}, expected {left:0} and {large.Width - left:0}");
            var grew = left - smallLeft;
            if (Math.Abs(current.Bounds.Width - currentWidth - grew) > 2) failures.Add($"Resize Change a password: the passwords pane is {grew:0} wider but its box got {current.Bounds.Width - currentWidth:0} more");
            if (Math.Abs(target.Bounds.Width - targetWidth - (extra - grew)) > 2) failures.Add($"Resize Change a password: the typing pane is {extra - grew:0} wider but its content got {target.Bounds.Width - targetWidth:0} more");
        }
        var dividerAt = await DividerRules(change, large, failures, log);
        // With the longest typing order the window must still hold everything.
        while (change.ViewModel.Steps.Count < TypingOrder.MaxSteps) change.ViewModel.Adders[change.ViewModel.Steps.Count % change.ViewModel.Adders.Count].Command.Execute(null);
        await Settle();
        Check(change, "Resize Change a password (12 steps)", failures, limitHeight: false);
        change.ViewModel.ResetCommand.Execute(null);
        await Settle();
        Save(change, Path.Combine(dir, "resized-change.png"));
        change.Close();
        await Settle();
        var onDisk = SettingsStore.Load(AppState.SettingsPath).Windows?.GetValueOrDefault(WindowPlacements.ChangeKey);
        if (onDisk is null || Math.Abs(onDisk.Width - large.Width) > 1 || Math.Abs(onDisk.Height - large.Height) > 1)
            failures.Add($"Resize Change a password: the settings file holds {onDisk?.Width:0}x{onDisk?.Height:0}, expected {large.Width:0}x{large.Height:0}");
        var reopened = window.ShowChangePassword(new SampleTyper(), new ClipboardGuard(new SampleClipboard()));
        await Settle();
        if (Math.Abs(reopened.ClientSize.Width - large.Width) > 1 || Math.Abs(reopened.ClientSize.Height - large.Height) > 1)
            failures.Add($"Resize Change a password: reopened at {reopened.ClientSize.Width:0}x{reopened.ClientSize.Height:0}, expected {large.Width:0}x{large.Height:0}");
        await DividerRemembered(reopened, vm, dividerAt, large, dir, failures);
        reopened.Sizer.Reset();
        reopened.ViewModel.Current = "";
        await Settle();
        if (Math.Abs(reopened.ClientSize.Height - (small.Height)) > 40) failures.Add($"Resize Change a password: after a reset the window is {reopened.ClientSize.Height:0} high");
        reopened.Close();
        await Settle();
        log.AppendLine($"Resize Change a password: {small.Width:0}x{small.Height:0} to {large.Width:0}x{large.Height:0}, remembered after closing");

        // The Info window is resizable too; Settings stays fixed.
        var info = new InfoWindow();
        info.Show();
        info.Sizer.Reset();
        await Settle();
        if (!info.CanResize || Math.Abs(info.MinWidth - InfoWindow.SmallestWidth) > 0.5 || Math.Abs(info.MinHeight - InfoWindow.SmallestHeight) > 0.5)
            failures.Add($"Resize Info: resizable {info.CanResize}, smallest size {info.MinWidth:0}x{info.MinHeight:0}");
        if (Math.Abs(info.ClientSize.Width - InfoWindow.SmallestWidth) > 1 || Math.Abs(info.ClientSize.Height - InfoWindow.SmallestHeight) > 1)
            failures.Add($"Resize Info: opens at {info.ClientSize.Width:0}x{info.ClientSize.Height:0}");
        info.Sizer.Resize(InfoWindow.SmallestWidth + 180, InfoWindow.SmallestHeight + 100);
        info.SelectTab(1);
        await Settle();
        var infoSize = info.ClientSize;
        Save(info, Path.Combine(dir, "resized-info.png"));
        info.Close();
        await Settle();
        var infoAgain = new InfoWindow();
        infoAgain.Show();
        await Settle();
        if (Math.Abs(infoAgain.ClientSize.Width - infoSize.Width) > 1 || Math.Abs(infoAgain.ClientSize.Height - infoSize.Height) > 1)
            failures.Add($"Resize Info: reopened at {infoAgain.ClientSize.Width:0}x{infoAgain.ClientSize.Height:0}, expected {infoSize.Width:0}x{infoSize.Height:0}");
        infoAgain.Sizer.Reset();
        infoAgain.Close();
        var settings = new SettingsWindow(window);
        settings.Show();
        await Settle();
        if (settings.CanResize) failures.Add("Resize: the Settings window should keep its fixed size");
        settings.Close();
        await Settle();
        log.AppendLine($"Resize Info: {InfoWindow.SmallestWidth:0}x{InfoWindow.SmallestHeight:0} to {infoSize.Width:0}x{infoSize.Height:0}, remembered after closing");
    }

    private static void Drag(GridSplitter divider, double by)
    {
        // The same events a real drag with the mouse raises on the divider.
        divider.RaiseEvent(new VectorEventArgs { RoutedEvent = Thumb.DragStartedEvent });
        divider.RaiseEvent(new VectorEventArgs { RoutedEvent = Thumb.DragDeltaEvent, Vector = new Vector(by, 0) });
        divider.RaiseEvent(new VectorEventArgs { RoutedEvent = Thumb.DragCompletedEvent, Vector = new Vector(by, 0) });
    }

    /// <summary>
    /// The divider of the Change a password window: it can be dragged and moved with the arrow keys, neither
    /// pane gets narrower than its smallest width, and the place is saved as a share of the width.
    /// Returns the passwords pane's width the divider was left at (0 when it could not be moved).
    /// </summary>
    private static async Task<double> DividerRules(ChangePasswordWindow change, Size large, List<string> failures, StringBuilder log)
    {
        const string name = "Divider";
        if (change.FindControl<GridSplitter>("Divider") is not { } divider)
        {
            failures.Add($"{name}: not found");
            return 0;
        }
        if (Math.Abs(change.SplitShare - PaneSplit.Default) > 0.0001 || AppState.Settings.ChangeSplit is not null)
            failures.Add($"{name}: the share is {change.SplitShare:0.000} before the first drag, expected the default");
        var start = change.PasswordsPaneWidth;
        var room = large.Width - PaneSplit.TypingMin - start;
        var step = Math.Floor(Math.Min(120, room / 2));
        if (step < 4)
        {
            log.AppendLine($"Divider: no room to move at {large.Width:0} wide");
            return 0;
        }

        Drag(divider, step);
        await Settle();
        if (Math.Abs(change.PasswordsPaneWidth - (start + step)) > 1.5)
            failures.Add($"{name}: dragged {step:0} to the right, the passwords pane went from {start:0} to {change.PasswordsPaneWidth:0}");
        if (AppState.Settings.ChangeSplit is not { } saved || Math.Abs(saved - change.PasswordsPaneWidth / large.Width) > 0.002)
            failures.Add($"{name}: the place was saved as {AppState.Settings.ChangeSplit:0.000}, expected {change.PasswordsPaneWidth / large.Width:0.000}");
        Check(change, name + " (dragged)", failures, limitHeight: false);

        // Neither pane gets narrower than its smallest width, however far the divider is dragged.
        Drag(divider, 5000);
        await Settle();
        if (Math.Abs(change.TypingPaneWidth - PaneSplit.TypingMin) > 1) failures.Add($"{name}: dragged far right, the typing pane is {change.TypingPaneWidth:0}, expected {PaneSplit.TypingMin:0}");
        Check(change, name + " (far right)", failures, limitHeight: false);
        Drag(divider, -5000);
        await Settle();
        if (Math.Abs(change.PasswordsPaneWidth - PaneSplit.PasswordsMin) > 1) failures.Add($"{name}: dragged far left, the passwords pane is {change.PasswordsPaneWidth:0}, expected {PaneSplit.PasswordsMin:0}");
        Check(change, name + " (far left)", failures, limitHeight: false);

        // The arrow keys move it while it has the focus.
        var keys = Math.Min(20, room);
        divider.Focus();
        divider.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Right });
        divider.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = Key.Right });
        await Settle();
        if (Math.Abs(change.PasswordsPaneWidth - (PaneSplit.PasswordsMin + keys)) > 1.5)
            failures.Add($"{name}: the right arrow key moved the passwords pane to {change.PasswordsPaneWidth:0}, expected {PaneSplit.PasswordsMin + keys:0}");

        // A double-click goes back to the default place.
        change.ResetSplit();
        await Settle();
        if (Math.Abs(change.PasswordsPaneWidth - start) > 1 || AppState.Settings.ChangeSplit is not null)
            failures.Add($"{name}: after going back the passwords pane is {change.PasswordsPaneWidth:0}, expected {start:0}");

        // Left where the first drag put it, for the check after closing.
        Drag(divider, step);
        await Settle();
        log.AppendLine($"Divider: dragged from {start:0} to {change.PasswordsPaneWidth:0} of {large.Width:0}, kept inside {PaneSplit.PasswordsMin:0} and {large.Width - PaneSplit.TypingMin:0}, arrow keys and going back work");
        return change.PasswordsPaneWidth;
    }

    /// <summary>After closing and opening again the divider is where it was; a long new password wraps instead of being cut off.</summary>
    private static async Task DividerRemembered(ChangePasswordWindow reopened, MainViewModel vm, double dividerAt, Size large, string dir, List<string> failures)
    {
        const string name = "Divider";
        if (dividerAt > 0)
        {
            if (Math.Abs(reopened.PasswordsPaneWidth - dividerAt) > 1)
                failures.Add($"{name}: reopened with the passwords pane {reopened.PasswordsPaneWidth:0} wide, expected {dividerAt:0}");
            var onDisk = SettingsStore.Load(AppState.SettingsPath).ChangeSplit;
            if (onDisk is null || Math.Abs(onDisk.Value - dividerAt / large.Width) > 0.002)
                failures.Add($"{name}: the settings file holds {onDisk:0.000}, expected {dividerAt / large.Width:0.000}");
            Save(reopened, Path.Combine(dir, "divider-change.png"));

            // In the smallest window both panes are at their smallest widths, and a click on the divider must not lose the share.
            var share = reopened.SplitShare;
            var size = reopened.ClientSize;
            reopened.Sizer.Resize(ChangePasswordWindow.SmallestWidth, size.Height);
            await Settle();
            if (Math.Abs(reopened.ClientSize.Width - ChangePasswordWindow.SmallestWidth) <= 1)
            {
                if (Math.Abs(reopened.PasswordsPaneWidth - PaneSplit.PasswordsMin) > 1 || Math.Abs(reopened.TypingPaneWidth - PaneSplit.TypingMin) > 1)
                    failures.Add($"{name}: in the smallest window the panes are {reopened.PasswordsPaneWidth:0} and {reopened.TypingPaneWidth:0}");
                if (reopened.FindControl<GridSplitter>("Divider") is { } divider) Drag(divider, 0);
                await Settle();
                if (Math.Abs(reopened.SplitShare - share) > 0.0001) failures.Add($"{name}: a click in the smallest window changed the share from {share:0.000} to {reopened.SplitShare:0.000}");
            }
            reopened.Sizer.Resize(size.Width, size.Height);
            await Settle();
            if (Math.Abs(reopened.PasswordsPaneWidth - dividerAt) > 1)
                failures.Add($"{name}: back at {size.Width:0} wide the passwords pane is {reopened.PasswordsPaneWidth:0}, expected {dividerAt:0}");
        }
        reopened.ResetSplit();
        await Settle();

        // A new password longer than its box wraps onto more lines; nothing ends in "…".
        if (reopened.FindControl<TextBlock>("NewText") is not { } text)
        {
            failures.Add($"{name}: the new password's text was not found");
            return;
        }
        var oneLine = text.Bounds.Height;
        reopened.Sizer.Resize(ChangePasswordWindow.SmallestWidth, reopened.ClientSize.Height);
        vm.Length = 64;
        reopened.ViewModel.ShowNew = true;
        await Settle();
        if (text.TextWrapping != TextWrapping.Wrap || text.TextTrimming != TextTrimming.None) failures.Add($"{name}: the new password does not wrap");
        if (text.Bounds.Height < oneLine * 2 - 1) failures.Add($"{name}: 64 characters are {text.Bounds.Height:0} high, expected more than one line of {oneLine:0}");
        if (text.Text != vm.Password) failures.Add($"{name}: the wrapped text is not the whole new password");
        Check(reopened, name + " (64 characters shown)", failures, limitHeight: false);
        Save(reopened, Path.Combine(dir, "change-long-password.png"));
        reopened.ViewModel.ShowNew = false;
        await Settle();
        Check(reopened, name + " (64 characters hidden)", failures, limitHeight: false);
        Reset(vm);
        await Settle();
        if (Math.Abs(text.Bounds.Height - oneLine) > 1) failures.Add($"{name}: back at 16 characters the text is {text.Bounds.Height:0} high, expected {oneLine:0}");
    }

    /// <summary>The wanted size, made to fit the screen the window is on: a remembered size never opens larger than its screen.</summary>
    private static Size OnScreen(Window window, double width, double height)
    {
        if (window.Screens.ScreenFromWindow(window) is not { } screen) return new Size(width, height);
        var scale = screen.Scaling > 0 ? screen.Scaling : 1;
        return new Size(Math.Min(width, screen.WorkingArea.Width / scale), Math.Min(height, screen.WorkingArea.Height / scale - 40));
    }

    /// <summary>The Copy button of the Change a password window.</summary>
    private static async Task CopyRules(ChangePasswordWindow window, ChangePasswordViewModel cvm, MainViewModel vm,
        SampleClipboard clipboard, ClipboardGuard guard, string sampleCurrent, List<string> failures)
    {
        var saved = AppState.Settings;
        cvm.ShowNew = false;
        cvm.CopyNewCommand.Execute(null);
        if (cvm.LastCopy is { } first) await first;
        if (clipboard.Text != vm.Password) failures.Add("Copy rules: the hidden new password was not copied in full");
        if (cvm.CopyNewLabel != "Copied" || !cvm.CopyNote.Contains("30 s") || !cvm.CopyNote.Contains("Win + V"))
            failures.Add($"Copy rules: after Copy the button reads \"{cvm.CopyNewLabel}\" and the note \"{cvm.CopyNote}\"");
        if (guard.PendingClear is null) failures.Add("Copy rules: no clearing was planned after Copy");

        // Ctrl+Shift+C, with the focus in the current password box.
        clipboard.Text = "something else";
        window.FindControl<TextBox>("CurrentBox")?.Focus();
        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.C, KeyModifiers = KeyModifiers.Control | KeyModifiers.Shift });
        if (cvm.LastCopy is { } second) await second;
        if (clipboard.Text != vm.Password) failures.Add("Copy rules: Ctrl+Shift+C did not copy the new password");

        // "Off" in Settings: copied, and nothing is planned.
        AppState.Settings = saved with { ClipboardClearSeconds = 0 };
        cvm.CopyNewCommand.Execute(null);
        if (cvm.LastCopy is { } third) await third;
        if (guard.PendingClear is not null || cvm.CopyNote.Contains(" s ")) failures.Add("Copy rules: Off still plans a clearing: " + cvm.CopyNote);
        AppState.Settings = saved;

        // Copying changes neither password.
        if (cvm.Current != sampleCurrent) failures.Add("Copy rules: Copy changed the current password");
        if (cvm.NewPassword != vm.Password || clipboard.Text != vm.Password) failures.Add("Copy rules: Copy changed the new password");

        // Clearing: the guard clears only what it copied.
        await guard.ClearNowIfPendingAsync();
        await guard.CopyAsync(vm.Password, TimeSpan.FromMinutes(1));
        await guard.ClearNowIfPendingAsync();
        await Settle();
        if (clipboard.Text is not null || cvm.CopyNote != ClipboardClear.ClearedNote) failures.Add("Copy rules: the copied password was not cleared, or the note did not say so: " + cvm.CopyNote);
        guard.Cancel();
    }

    /// <summary>Windows only: the real clipboard holds the copied text with the formats that keep it out of Win + V history.</summary>
    private static async Task ClipboardCheck(Window owner, List<string> failures, StringBuilder log)
    {
        if (!OperatingSystem.IsWindows())
        {
            log.AppendLine("Clipboard check: skipped (the history opt-outs are Windows only)");
            return;
        }
        const string sample = "Copy-Sample-3#";
        var handle = owner.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        var clipboard = new WindowsPasswordClipboard(() => handle);
        try
        {
            var guard = new ClipboardGuard(clipboard);
            await guard.CopyAsync(sample, TimeSpan.FromMilliseconds(400));
            if (await clipboard.GetAsync() != sample) failures.Add("Clipboard check: the copied text did not read back");
            var missing = new List<string>();
            foreach (var format in WindowsPasswordClipboard.PrivacyFormats)
                if (!WindowsPasswordClipboard.HasFormat(format)) missing.Add(format);
            if (missing.Count > 0) failures.Add("Clipboard check: missing formats " + string.Join(", ", missing));
            await Task.Delay(1200);
            if (await clipboard.GetAsync() is not null) failures.Add("Clipboard check: the copied text was not cleared after 400 ms");
            else log.AppendLine("Clipboard check: copied with " + string.Join(", ", WindowsPasswordClipboard.PrivacyFormats) + ", cleared after 400 ms");

            // Something copied afterwards is never cleared.
            await guard.CopyAsync(sample, TimeSpan.FromMilliseconds(400));
            await clipboard.SetAsync("Something-else");
            await Task.Delay(1200);
            if (await clipboard.GetAsync() != "Something-else") failures.Add("Clipboard check: text copied afterwards was cleared");
            await clipboard.ClearAsync();
        }
        catch (IOException e)
        {
            failures.Add("Clipboard check: " + e.Message);
        }
    }

    /// <summary>Windows only: really types a sample sequence into a window of our own and checks what arrived.</summary>
    private static async Task TypingCheck(List<string> failures, StringBuilder log)
    {
        if (!OperatingSystem.IsWindows())
        {
            log.AppendLine("Typing check: skipped (typing into windows works on Windows only)");
            return;
        }
        const string current = "Old-Sample-1!{}";
        const string fresh = "New-Sample-2?~é";
        var probe = new TypingProbeWindow();
        probe.Show();
        probe.Activate();
        await Settle();
        probe.First.Focus();
        await Settle();
        var handle = probe.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        var typer = new WindowsTyper();
        var plan = TypingOrder.Plan(TypingOrder.Default, current, fresh);
        var delays = new TypingDelays(20, 200);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var result = await typer.TypeAsync(handle, plan, delays);
        clock.Stop();
        await Settle();
        // 45 characters × 20 ms + 3 keys × 200 ms: the typing cannot be faster than the delays allow.
        var least = delays.MinimumDuration(plan);
        if (result.Ok && clock.ElapsedMilliseconds < least)
            failures.Add($"Typing check: took {clock.ElapsedMilliseconds} ms, but the delays alone need {least} ms");
        log.AppendLine($"Typing delays: 20 ms per character and 200 ms per tab took {clock.ElapsedMilliseconds} ms (at least {least} ms expected)");
        if (!result.Ok) failures.Add("Typing check: " + result.Message);
        else if (probe.First.Text != current || probe.Second.Text != fresh || probe.Third.Text != fresh || !probe.EnterPressed)
            failures.Add($"Typing check: boxes hold \"{probe.First.Text}\", \"{probe.Second.Text}\", \"{probe.Third.Text}\", Enter pressed: {probe.EnterPressed}");
        else log.AppendLine("Typing check: Current, Tab, New, Tab, New, Enter arrived exactly in a test window");
        log.AppendLine("Window used last: " + (typer.FindTarget() is null ? "none found on this machine" : "found"));
        probe.Close();
    }

    private static void Reset(MainViewModel vm)
    {
        foreach (var e in vm.AllElements) { e.IsOn = true; e.Min = 1; }
        vm.SelectAllSymbolsCommand.Execute(null);
        vm.Length = 16;
    }

    private static Task Settle() => Task.Delay(350);

    /// <summary>Fails when a control sticks out of the window or got less room than it needs. Returns the window height.</summary>
    private static double Check(Window window, string name, List<string> failures, bool limitHeight = true)
    {
        var size = window.ClientSize;
        // The limit is for the size a window opens with; a window the user made larger may be higher.
        if (limitHeight && size.Height > MaxHeight) failures.Add($"{name}: the window is {size.Height:0} high, more than {MaxHeight:0}");
        foreach (var control in window.GetVisualDescendants().OfType<Control>())
        {
            if (control is not (TextBlock or Button or ToggleSwitch or Slider or ProgressBar or CheckBox or RadioButton)) continue;
            if (!control.IsEffectivelyVisible || control.Bounds.Width <= 0) continue;
            if (control.FindAncestorOfType<ScrollViewer>() is not null) continue; // scrolls, so it may be off screen
            var origin = control.TranslatePoint(new Point(0, 0), window);
            if (origin is not { } p) continue;
            var what = $"{name}: {control.GetType().Name} \"{Describe(control)}\"";
            if (p.X < -0.5 || p.Y < -0.5 || p.X + control.Bounds.Width > size.Width + 0.5 || p.Y + control.Bounds.Height > size.Height + 0.5)
                failures.Add($"{what} is outside the window");
            if (control is TextBlock && Overflows(control) is { } holder)
                failures.Add($"{what} runs past the edge of its {holder}");
            var needed = control.DesiredSize.Width - control.Margin.Left - control.Margin.Right;
            if (control is TextBlock { TextWrapping: Avalonia.Media.TextWrapping.NoWrap } tb && tb.TextTrimming == Avalonia.Media.TextTrimming.None && needed > control.Bounds.Width + 1)
                failures.Add($"{what} is cut off (needs {needed:0}, has {control.Bounds.Width:0})");
        }
        return size.Height;
    }

    /// <summary>The first container whose edge the control crosses by more than a few pixels, or null.</summary>
    private static string? Overflows(Control control)
    {
        const double tolerance = 4; // chip rows use a small negative margin on purpose
        foreach (var ancestor in control.GetVisualAncestors().OfType<Control>())
        {
            if (ancestor is Window) break;
            if (control.TranslatePoint(new Point(0, 0), ancestor) is not { } p) continue;
            if (p.X < -tolerance || p.Y < -tolerance
                || p.X + control.Bounds.Width > ancestor.Bounds.Width + tolerance
                || p.Y + control.Bounds.Height > ancestor.Bounds.Height + tolerance)
                return ancestor.GetType().Name;
        }
        return null;
    }

    private static string Describe(Control control) => control switch
    {
        TextBlock t => t.Text ?? "",
        ContentControl { Content: string s } => s,
        _ => control.Name ?? "",
    };

    private static void Save(Window window, string path)
    {
        var size = window.ClientSize;
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)(size.Width * 2), (int)(size.Height * 2)), new Vector(192, 192));
        bitmap.Render(window);
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }
}
