using System.Net;

namespace PiWizard.Core;

public static class HttpClients
{
    /// <summary>PiWizard 自己的代理设置：留空 = 跟随系统；填了走指定 HTTP 代理（本地地址默认绕过）。</summary>
    public static HttpClient Create(string? proxyUrl)
    {
        HttpClientHandler handler;
        if (!string.IsNullOrWhiteSpace(proxyUrl))
        {
            var proxy = new WebProxy(proxyUrl.Trim()) { BypassProxyOnLocal = true };
            handler = new HttpClientHandler { Proxy = proxy, UseProxy = true };
        }
        else
        {
            handler = new HttpClientHandler();
        }
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
    }
}