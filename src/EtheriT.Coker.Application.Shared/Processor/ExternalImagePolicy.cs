namespace EtheriT.Coker.Application.Shared.Processor
{
    /// <summary>
    /// 前台 CSP 的 img-src 與網站匯入共用同一份圖片來源：前台顯示得出來的外站圖片，匯入時保留原網址。
    /// </summary>
    public static class ExternalImagePolicy
    {
        public const string CspSourceExpression =
            "'self' *.ezsale.tw *.facebook.com https://static.xx.fbcdn.net https://usage.trackjs.com *.yahoo.com *.google.com *.google.com.tw *.google-analytics.com *.googletagmanager.com *.gstatic.com *.googleapis.com *.youtube.com i.ytimg.com *.cdninstagram.com pbs.twimg.com abs.twimg.com ton.twimg.com ad.doubleclick.net googleads.g.doubleclick.net tr.line.me cdn.ckeditor.com i.imgur.com lh3.googleusercontent.com cdn.discordapp.com githubusercontent.com images.unsplash.com cdn.pixabay.com res.cloudinary.com scaleflex.cloudimg.io data: blob: https://ecpg-stage.ecpay.com.tw https://ecpg.ecpay.com.tw logistics-stage.ecpay.com.tw logistics.ecpay.com.tw postgate-stage.ecpay.com.tw postgate.ecpay.com.tw";

        // shortcut: 只看共用清單，不含各前台 appsettings 的 AdditionalImages；後台讀不到那份設定，站台要用時再加進這裡。
        public static bool IsAllowed(Uri uri) =>
            uri.IsAbsoluteUri && uri.Scheme is "http" or "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
            CspSourceExpression.Split(' ').Any(source => ExternalStylesheetPolicy.MatchesHost(uri.IdnHost, source));
    }
}
