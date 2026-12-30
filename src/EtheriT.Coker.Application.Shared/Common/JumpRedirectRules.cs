using System;

namespace EtheriT.Coker.Application.Shared.Common
{
    /// <summary>
    /// 跳頁轉址狀態碼：站內目標視為搬家用 301；外站目標多為活動導流，維持 302。
    /// 兩者都要求瀏覽器不快取，後台改目標後立即生效。
    /// </summary>
    public static class JumpRedirectRules
    {
        public static bool IsPermanent(string? targetUrl, string? requestHost)
        {
            if (string.IsNullOrWhiteSpace(targetUrl)) return false;
            var target = targetUrl.Trim();
            if (target.StartsWith("//")) return false;
            if (target.StartsWith("/")) return true;
            if (!Uri.TryCreate(target, UriKind.Absolute, out var uri)) return false;
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
            return !string.IsNullOrWhiteSpace(requestHost)
                && string.Equals(uri.Host, requestHost.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
