using PiWizard.Core;

namespace PiWizard.Tests;

public class HttpClientsTests
{
    [Fact]
    public void Create_rejects_malformed_proxy_urls_with_ArgumentException()
    {
        Assert.Throws<ArgumentException>(() => HttpClients.Create("not a proxy"));
        Assert.Throws<ArgumentException>(() => HttpClients.Create("http://"));
        Assert.Throws<ArgumentException>(() => HttpClients.Create("socks5://127.0.0.1:1080"));
        Assert.Throws<ArgumentException>(() => HttpClients.Create("127.0.0.1:7890"));
    }

    [Fact]
    public void Create_accepts_blank_or_valid_http_proxy()
    {
        using var a = HttpClients.Create(null);
        using var b = HttpClients.Create("   ");
        using var c = HttpClients.Create("http://127.0.0.1:7890");
        using var d = HttpClients.Create("https://proxy.example.com:8443");

        Assert.NotNull(a);
        Assert.NotNull(b);
        Assert.NotNull(c);
        Assert.NotNull(d);
    }

    [Fact]
    public void TryValidateProxy_accepts_blank_and_http_urls_only()
    {
        Assert.True(HttpClients.TryValidateProxy(null, out var error));
        Assert.Null(error);
        Assert.True(HttpClients.TryValidateProxy("  ", out error));
        Assert.Null(error);
        Assert.True(HttpClients.TryValidateProxy("http://127.0.0.1:7890", out error));
        Assert.Null(error);
        Assert.True(HttpClients.TryValidateProxy("https://proxy.example.com", out error));

        Assert.False(HttpClients.TryValidateProxy("127.0.0.1:7890", out error));
        Assert.False(string.IsNullOrWhiteSpace(error));
        Assert.False(HttpClients.TryValidateProxy("socks5://127.0.0.1:1080", out error));
        Assert.False(HttpClients.TryValidateProxy("http://", out error));
    }
}