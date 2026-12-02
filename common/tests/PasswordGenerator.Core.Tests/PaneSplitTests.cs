using System.Text.Json;
using PasswordGenerator.Core;
using Xunit;

namespace PasswordGenerator.Core.Tests;

public class PaneSplitTests
{
    [Fact]
    public void The_default_share_is_the_proportion_of_the_smallest_widths()
    {
        Assert.Equal(480.0 / 980, PaneSplit.Default, 6);
        Assert.Equal(480, PaneSplit.PasswordsWidth(null, 980), 3);
    }

    [Theory]
    [InlineData(980, 480)]      // the smallest window: both panes at their smallest widths
    [InlineData(1024, 501.551)]
    [InlineData(1380, 675.918)]
    [InlineData(1920, 940.408)] // maximized on a full HD screen: room for a 64-character password
    public void Both_panes_grow_with_the_window(double total, double passwords)
    {
        Assert.Equal(passwords, PaneSplit.PasswordsWidth(null, total), 2);
        Assert.True(total - PaneSplit.PasswordsWidth(null, total) >= PaneSplit.TypingMin - 0.001);
    }

    [Theory]
    [InlineData(0.30, 1920, 576)]
    [InlineData(0.60, 1920, 1152)]
    [InlineData(0.90, 1920, 1420)]  // the typing pane keeps its 500
    [InlineData(0.10, 1920, 480)]   // the passwords pane keeps its 480
    [InlineData(0.60, 980, 480)]    // no room in the smallest window
    [InlineData(0.60, 1100, 600)]   // 660 wanted, the typing pane keeps its 500
    [InlineData(0.60, 800, 480)]    // narrower than both smallest widths together
    public void A_chosen_share_stays_inside_both_smallest_widths(double share, double total, double passwords)
    {
        Assert.Equal(passwords, PaneSplit.PasswordsWidth(share, total), 3);
    }

    [Fact]
    public void A_share_chosen_in_a_wide_window_survives_a_narrow_one()
    {
        // Dragged to 60 % while maximized; the same share applies again after the window was small in between.
        var share = PaneSplit.ShareOf(1152, 1920);
        Assert.Equal(0.6, share, 6);
        Assert.Equal(480, PaneSplit.PasswordsWidth(share, 980), 3);
        Assert.Equal(1152, PaneSplit.PasswordsWidth(share, 1920), 3);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(0.0)]
    [InlineData(1.0)]
    [InlineData(-0.4)]
    [InlineData(7.0)]
    public void Nothing_saved_or_a_damaged_value_gives_the_default(double? share)
    {
        Assert.Equal(PaneSplit.Default, PaneSplit.Normalize(share), 6);
    }

    [Fact]
    public void Extreme_shares_and_sizes_are_brought_into_range()
    {
        Assert.Equal(0.05, PaneSplit.Normalize(0.001), 6);
        Assert.Equal(0.95, PaneSplit.Normalize(0.999), 6);
        Assert.Equal(PaneSplit.Default, PaneSplit.ShareOf(600, 0), 6);
        Assert.Equal(PaneSplit.PasswordsMin, PaneSplit.PasswordsWidth(0.5, double.NaN));
        Assert.Equal(PaneSplit.PasswordsMin, PaneSplit.PasswordsWidth(0.5, -10));
    }

    [Fact]
    public void Settings_keep_the_share_and_old_files_have_none()
    {
        Assert.Null(new AppSettings().ChangeSplit);
        Assert.Null(JsonSerializer.Deserialize<AppSettings>("{\"Design\":\"TwoPaneLight\"}")!.Normalized().ChangeSplit);
        Assert.Equal(PaneSplit.Default, JsonSerializer.Deserialize<AppSettings>("{\"ChangeSplit\":-3}")!.Normalized().ChangeSplit!.Value, 6);

        var path = Path.Combine(Path.GetTempPath(), "pwg-split-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            Assert.True(SettingsStore.Save(path, new AppSettings { ChangeSplit = 0.6 }));
            Assert.Equal(0.6, SettingsStore.Load(path).ChangeSplit!.Value, 6);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
