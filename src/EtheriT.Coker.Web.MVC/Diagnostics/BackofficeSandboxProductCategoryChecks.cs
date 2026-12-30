using EtheriT.Coker.Application.Shared.Common;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static void ProductCategoryBreadcrumb()
    {
        // 目錄規則與前台列表相同：任一目錄標籤即列入、任一排除標籤即不列、沒有標籤的目錄不算分類。
        Require(ProductCategoryRules.Matches(new long[] { 1, 2 }, new long[] { 2, 9 }, null) &&
            !ProductCategoryRules.Matches(new long[] { 1, 2 }, new long[] { 2 }, new long[] { 1 }) &&
            !ProductCategoryRules.Matches(new long[] { 1 }, new long[] { 3 }, null) &&
            !ProductCategoryRules.Matches(new long[] { 1 }, Array.Empty<long>(), null),
            "Category matching must follow the directory rule and skip directories without tags.");

        // 交叉貼標籤時選最精準的分類，結果固定。
        var broad = new ProductCategoryRules.Candidate(10, 5, 2, 1);
        var exactShallow = new ProductCategoryRules.Candidate(11, 1, 0, 1);
        var exactDeep = new ProductCategoryRules.Candidate(12, 1, 1, 9);
        var exactDeepFirst = new ProductCategoryRules.Candidate(13, 1, 1, 3);
        Require(ProductCategoryRules.Pick(new[] { broad, exactShallow, exactDeep, exactDeepFirst })?.MenuId == 13 &&
            ProductCategoryRules.Pick(new[] { exactDeepFirst, exactDeep, exactShallow, broad })?.MenuId == 13 &&
            ProductCategoryRules.Pick(null) == null,
            "Pick must prefer fewest directory tags, then deepest menu, then menu order, regardless of input order.");

        // 只有網址沒帶分類時才補，從分類頁點進來保留原分類。
        Require(ProductCategoryRules.NeedsCategory("search", 3) && ProductCategoryRules.NeedsCategory("Product", 3) &&
            ProductCategoryRules.NeedsCategory("HONDA_Products_1", 1) && !ProductCategoryRules.NeedsCategory("HONDA_Products_1", 2),
            "Only product URLs without a category should get the resolved category.");
    }
}
