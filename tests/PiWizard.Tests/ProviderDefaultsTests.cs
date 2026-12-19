using PiWizard.Core;

namespace PiWizard.Tests;

public class ProviderDefaultsTests
{
    [Theory]
    [InlineData("anthropic", "")]
    [InlineData("openai", "")]
    [InlineData("OpenAI", "")]
    [InlineData("my-proxy", "openai-completions")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void AutoApiFor_builtin_is_blank_and_custom_defaults_to_openai_completions(string id, string expected)
    {
        Assert.Equal(expected, ProviderDefaults.AutoApiFor(id));
    }

    [Fact]
    public void ResolveAutoApi_follows_id_changes_while_field_untouched()
    {
        var api = ProviderDefaults.ResolveAutoApi("my-proxy", "", "");
        Assert.Equal("openai-completions", api);

        // 切到内置 ID：仍是上次自动填充的值，可以清空为“跟随 pi 内置默认”
        Assert.Equal("", ProviderDefaults.ResolveAutoApi("anthropic", api, "openai-completions"));
    }

    [Fact]
    public void ResolveAutoApi_does_not_overwrite_user_typed_api()
    {
        Assert.Equal("anthropic-messages", ProviderDefaults.ResolveAutoApi("my-proxy", "anthropic-messages", "openai-completions"));
        Assert.Equal("anthropic-messages", ProviderDefaults.ResolveAutoApi("anthropic", "anthropic-messages", ""));
    }
}