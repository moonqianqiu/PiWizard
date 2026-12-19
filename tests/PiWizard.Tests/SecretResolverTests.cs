using PiWizard.Core;

namespace PiWizard.Tests;

public class SecretResolverTests
{
    [Fact]
    public void Classify_recognizes_three_forms()
    {
        Assert.Equal(SecretKind.Empty, SecretResolver.Classify(null));
        Assert.Equal(SecretKind.Empty, SecretResolver.Classify(""));
        Assert.Equal(SecretKind.Literal, SecretResolver.Classify("sk-abc"));
        Assert.Equal(SecretKind.EnvRef, SecretResolver.Classify("$OPENAI_API_KEY"));
        Assert.Equal(SecretKind.Command, SecretResolver.Classify("!op read op://x/key"));
    }

    [Fact]
    public void Literal_resolves_to_itself()
    {
        var r = SecretResolver.Resolve("sk-plain");
        Assert.Equal(SecretKind.Literal, r.Kind);
        Assert.Equal("sk-plain", r.Value);
        Assert.Null(r.Problem);
    }

    [Fact]
    public void EnvRef_reads_environment_variable()
    {
        var name = "PIWIZARD_TEST_KEY_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(name, "from-env");
        try
        {
            var r = SecretResolver.Resolve("$" + name);
            Assert.Equal(SecretKind.EnvRef, r.Kind);
            Assert.Equal("from-env", r.Value);
            Assert.Null(r.Problem);
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    [Fact]
    public void EnvRef_missing_reports_problem()
    {
        var r = SecretResolver.Resolve("$PIWIZARD_DEFINITELY_NOT_SET_" + Guid.NewGuid().ToString("N"));
        Assert.Equal(SecretKind.EnvRef, r.Kind);
        Assert.Null(r.Value);
        Assert.Contains("未设置", r.Problem);
    }

    [Fact]
    public void Command_is_never_resolved()
    {
        var r = SecretResolver.Resolve("!echo secret");
        Assert.Equal(SecretKind.Command, r.Kind);
        Assert.Null(r.Value);
        Assert.Contains("!command", r.Problem);
    }

    [Fact]
    public void Mask_hides_literal_but_keeps_reference_forms()
    {
        Assert.Equal("sk-••••cdef", SecretResolver.Mask("sk-abcdefghijklmnopcdef"));
        Assert.Equal("••••", SecretResolver.Mask("1234"));
        Assert.Equal("$MY_KEY", SecretResolver.Mask("$MY_KEY"));
        Assert.Equal("!op read x", SecretResolver.Mask("!op read x"));
        Assert.Equal("", SecretResolver.Mask(null));
    }

    [Fact]
    public void Describe_labels()
    {
        Assert.Equal("明文", SecretResolver.Describe("sk-x"));
        Assert.Equal("未设置", SecretResolver.Describe(null));
        Assert.Equal("$KEY（环境变量）", SecretResolver.Describe("$KEY"));
        Assert.Contains("!command", SecretResolver.Describe("!cmd"));
    }
}