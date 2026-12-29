using EtheriT.Coker.Application.Shared.Common;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static void LlmsTxtCompose()
    {
        var content = new LlmsTxtContent
        {
            SiteName = "檢測商店\n名稱",
            Summary = "<p>第一行</p>\r\n<p>第二行 &amp; 說明</p>",
            Facts = { "網站：https://shop.example/", "  " },
            Sections =
            {
                new LlmsTxtSection("網站頁面", new[]
                {
                    new LlmsTxtLink("關於[我們]", "https://shop.example/A/about", "關於[我們]"),
                    new LlmsTxtLink("重複", "https://shop.example/A/about"),
                    new LlmsTxtLink("括號(網址)", "https://shop.example/A/a (b)", new string('長', 200))
                }),
                new LlmsTxtSection("空段落", Array.Empty<LlmsTxtLink>())
            }
        };
        var text = LlmsTxtRules.Compose(content);
        var lines = text.Split('\n');
        Require(lines[0] == "# 檢測商店 名稱", "The H1 must be the one-line site name.");
        Require(text.Contains("> 第一行 第二行 & 說明\n"), "The summary must be a single blockquote line without HTML.");
        Require(text.Contains("- 網站：https://shop.example/\n") && !text.Contains("-   "), "Blank facts must be skipped.");
        Require(text.Contains("## 網站頁面\n\n- [關於\\[我們\\]](https://shop.example/A/about)\n"),
            "Link text must escape brackets, and a note equal to the title must be omitted.");
        Require(text.Split("https://shop.example/A/about)").Length == 2, "Duplicate URLs in one section must be listed once.");
        Require(text.Contains("(https://shop.example/A/a%20%28b%29): ") && text.Contains("…\n"),
            "URLs must escape spaces and parentheses; long notes must be truncated.");
        Require(!text.Contains("## 空段落"), "Empty sections must not be written.");
    }
}
