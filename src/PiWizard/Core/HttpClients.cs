using System.Net;

namespace PiWizard.Core;

public static class HttpClients
{
    /// <summary>校验代理设置：留空 = 跟随系统；否则必须是带主机名的 http:// 或 https:// 绝对地址。</summary>
    public static bool TryValidateProxy(string? proxyUrl, out string? error)
    {
        error = null;
        var text = proxyUrl?.Trim() ?? "";
        if (text.Length == 0) return true;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrWhiteSpace(uri.Host))
        {
            error = "代理地址必须是 http:// 或 https:// 开头的完整地址，或留空。";
            return false;
        }
        return true;
    }

    /// <summary>PiWizard 自己的代理设置：留空 = 跟随系统；填了走指定 HTTP 代理（本地地址默认绕过）。</summary>
    public static HttpClient Create(string? proxyUrl)
    {
        HttpClientHandler handler;
        if (!string.IsNullOrWhiteSpace(proxyUrl))
        {
            var text = proxyUrl.Trim();
            if (!TryValidateProxy(text, out var error)) throw new ArgumentException(error);
            var proxy = new WebProxy(text) { BypassProxyOnLocal = true };
            handler = new HttpClientHandler { Proxy = proxy, UseProxy = true };
        }
        else
        {
            handler = new HttpClientHandler();
        }
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
    }
}