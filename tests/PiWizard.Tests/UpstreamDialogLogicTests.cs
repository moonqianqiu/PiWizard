using PiWizard.Core;
using PiWizard.Dialogs;

namespace PiWizard.Tests;

public class UpstreamDialogLogicTests
{
    private static UpstreamDialog.Row NewRow(string id, bool configured = false) => new()
    {
        Model = new UpstreamModel(id, id, null),
        IsConfigured = configured,
        Display = id,
        SearchText = id,
    };

    [Fact]
    public void Select_all_only_checks_rows_visible_after_filtering()
    {
        var visible = NewRow("gpt-visible");
        var hidden = NewRow("claude-hidden");
        var all = new[] { visible, hidden };
        var filtered = UpstreamDialog.FilterRows(all, "gpt", onlyUnconfigured: false);

        var targets = UpstreamDialog.SelectAllTargets(filtered);

        Assert.Equal(new[] { visible }, targets);
    }

    [Fact]
    public void Filter_only_unconfigured_hides_configured_rows()
    {
        var configured = NewRow("a", configured: true);
        var unconfigured = NewRow("b");
        var filtered = UpstreamDialog.FilterRows(new[] { configured, unconfigured }, "", onlyUnconfigured: true);

        Assert.Equal(new[] { unconfigured }, filtered);
    }

    [Fact]
    public void Ok_button_requires_at_least_one_checked_selectable_row()
    {
        var row = NewRow("gpt-x");

        Assert.False(UpstreamDialog.ShouldEnableOk(new[] { row }));
        row.IsChecked = true;
        Assert.True(UpstreamDialog.ShouldEnableOk(new[] { row }));
    }
}