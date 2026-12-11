using System.Collections.ObjectModel;

namespace EtheriT.Coker.Web.MVC.Services.Ai;

public static class AiUsageFeatures
{
    public const string ArticleImport = "article-import";
    public const string SiteRouteNaming = "site-route-naming";
    public const string ConnectionTest = "connection-test";
    public const string CanvasPrefix = "canvas-";
    public const string AssistantChat = "assistant-chat";
    public const string AssistantProductControl = "assistant-product-control";
    public const string AssistantProductGenerate = "assistant-product-generate";
    public const string AssistantGapClassify = "assistant-gap-classify";
    public const string AssistantGapVerify = "assistant-gap-verify";
    public const string AssistantGapSuggest = "assistant-gap-suggest";
    public const string Unknown = "unknown";

    public static IReadOnlyDictionary<string, string> Names { get; } = new ReadOnlyDictionary<string, string>(
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ArticleImport] = "文章匯入",
            [SiteRouteNaming] = "匯入路徑命名",
            [ConnectionTest] = "連線測試",
            ["rate-limit-check"] = "即時查詢速率額度",
            [CanvasPrefix + "intent"] = "畫布需求判定",
            [CanvasPrefix + "plan"] = "畫布規劃",
            [CanvasPrefix + "ui-review"] = "畫布複核",
            [AssistantChat] = "小助手對話",
            [AssistantProductControl] = "小助手商品操作判定",
            [AssistantProductGenerate] = "小助手商品草稿產生",
            [AssistantGapClassify] = "小助手待補需求分類",
            [AssistantGapVerify] = "小助手待補需求驗證",
            [AssistantGapSuggest] = "小助手待補知識建議",
            [Unknown] = "未分類"
        });

    public static string DisplayName(string feature) => Names.GetValueOrDefault(feature, Names[Unknown]);
}
