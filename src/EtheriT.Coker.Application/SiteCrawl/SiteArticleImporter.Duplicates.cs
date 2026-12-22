namespace EtheriT.Coker.Application.SiteCrawl;

// 舊站同一則內容用不同 id 重複刊登（例 988job 的職缺）時只匯入最新一篇（使用者 2026-12-22 決定）。
public sealed partial class SiteArticleImporter
{
    // Hashes：文章 key → 內容指紋；Duplicates：保留的文章 key → 併入它的其他頁面。
    internal sealed record ArticleGroups(Dictionary<string, string> Hashes,
        Dictionary<string, List<SiteLayoutScanner.LayoutPage>> Duplicates);

    // 重複的頁面會從 pages 移除，標籤併到保留的那篇。日期最新的優先，同一天取列表排在前面的。
    internal static ArticleGroups MergeDuplicates(Dictionary<string, SiteLayoutScanner.LayoutPage> pages,
        Dictionary<string, Membership> membership)
    {
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, page) in pages)
            if (page is { ExternalUrl: null, Content: not null }
                && SiteCrawlFingerprint.ComputeContent(page.Content, page.Article!.Title) is { } hash)
                hashes[key] = hash;

        var duplicates = new Dictionary<string, List<SiteLayoutScanner.LayoutPage>>(StringComparer.Ordinal);
        foreach (var group in hashes.GroupBy(x => x.Value, x => x.Key).Where(group => group.Skip(1).Any()).ToList())
        {
            var ordered = group.OrderByDescending(key => membership.GetValueOrDefault(key)?.Date ?? DateTime.MinValue)
                .ThenBy(key => membership.GetValueOrDefault(key)?.Order ?? int.MaxValue).ToList();
            var kept = ordered[0];
            var others = ordered.Skip(1).ToList();
            duplicates[kept] = others.Select(key => pages[key]).ToList();
            if (membership.GetValueOrDefault(kept) is { } member)
            {
                var merged = others.SelectMany(key => membership.GetValueOrDefault(key)?.TagIds ?? [])
                    .Where(id => !member.TagIds.Contains(id)).ToHashSet();
                membership[kept] = member with { TagIds = [.. member.TagIds, .. merged], MergedTagIds = merged };
            }
            foreach (var key in others) pages.Remove(key);
        }
        return new(hashes, duplicates);
    }

    // 保留的文章還沒匯入過時，沿用同內容、先前已匯入的那篇：同組的舊 id，或舊 id 已不在舊站、只剩對照的（重新刊登）。
    internal static void ReuseImported(Dictionary<string, SiteLayoutScanner.LayoutPage> pages, ArticleGroups groups,
        HashSet<long> existingIds, SiteCrawlImportState state)
    {
        bool IsLive(string? key) => key != null && state.Find(key) is { } item && existingIds.Contains(item.NewId);
        // 這次有抓到的 id 以這次的內容為準，不用上次存的指紋比對。
        var scanned = pages.Values.Concat(groups.Duplicates.Values.SelectMany(x => x))
            .Select(page => DetailStateKey(page.Url, isProduct: false)).ToHashSet(StringComparer.Ordinal);
        var byContent = state.Items.Where(x => x.Key.StartsWith("Article|", StringComparison.Ordinal)
                && x.Value.ContentHash != null && !scanned.Contains(x.Key) && existingIds.Contains(x.Value.NewId))
            .GroupBy(x => x.Value.ContentHash!, x => x.Key)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        foreach (var (key, hash) in groups.Hashes)
        {
            if (!pages.TryGetValue(key, out var page) || DetailStateKey(page.Url, isProduct: false) is not { } stateKey
                || IsLive(stateKey)) continue;
            var previous = (groups.Duplicates.GetValueOrDefault(key) ?? [])
                .Select(other => DetailStateKey(other.Url, isProduct: false)).FirstOrDefault(IsLive)
                ?? byContent.GetValueOrDefault(hash);
            if (previous != null) state.MoveItem(previous, stateKey, page.Url);
        }
    }

    // 重複的舊網址也指到保留的那篇（內文連結與舊網址轉址），並列在匯入結果。
    private static void RegisterDuplicates(SiteLayoutScanner.LayoutPage kept, long id, List<SiteLayoutScanner.LayoutPage> duplicates,
        Dictionary<string, Membership> membership, HashSet<long> existingIds, SiteLayoutResult result)
    {
        foreach (var page in duplicates)
        {
            SiteCrawlHtml.RegisterDetail(result, page.Url, membership.GetValueOrDefault(page.Article!.Key)?.ListUrl, isProduct: false, id);
            var message = $"「{page.Article.Title}」{page.Url.PathAndQuery} 與 {kept.Url.PathAndQuery} 內容相同";
            // 加入這項判斷前已各自匯入的，不自動刪除。
            if (DetailStateKey(page.Url, isProduct: false) is { } key && result.ImportState?.Find(key) is { } item
                && item.NewId != id && existingIds.Contains(item.NewId))
            {
                result.ClaimedRemovalTargets.Add(("Article", item.NewId));
                message += $"；先前已匯入成文章編號 {item.NewId}，請到文章管理確認後刪除";
            }
            result.AddDuplicateArticle(message);
        }
    }
}
