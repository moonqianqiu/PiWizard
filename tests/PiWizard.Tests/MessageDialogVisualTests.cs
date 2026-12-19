using PiWizard.Dialogs;

namespace PiWizard.Tests;

public class MessageDialogVisualTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Question_uses_neutral_blue_icon_instead_of_success_resource(bool dark)
    {
        var question = MessageDialog.ResolveIcon(MessageKind.Question, dark);

        Assert.False(question.UseResourceKeys);
        Assert.DoesNotContain("Success", question.Background, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Success", question.Foreground, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("\uE897", question.Glyph);
    }

    [Fact]
    public void Question_icon_colors_adapt_to_theme_and_differ_from_info_glyph()
    {
        var light = MessageDialog.ResolveIcon(MessageKind.Question, dark: false);
        var dark = MessageDialog.ResolveIcon(MessageKind.Question, dark: true);
        Assert.NotEqual(light.Background, dark.Background);
        Assert.NotEqual(light.Foreground, dark.Foreground);

        Assert.NotEqual(MessageDialog.ResolveIcon(MessageKind.Info, false).Glyph, light.Glyph);
    }

    [Fact]
    public void Warning_and_error_keep_semantic_system_resources()
    {
        var warning = MessageDialog.ResolveIcon(MessageKind.Warning, false);
        var error = MessageDialog.ResolveIcon(MessageKind.Error, false);

        Assert.True(warning.UseResourceKeys);
        Assert.Contains("Caution", warning.Background);
        Assert.True(error.UseResourceKeys);
        Assert.Contains("Critical", error.Background);
    }
}