using System.Text.RegularExpressions;
using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EtheriT.Coker.Application.SiteCrawl;

// 要請 AI 命名的頁面：Key＝確認畫面的選單 Key；Path＝上層標題（例 產品資訊 > 光電轉換器），幫 AI 判斷語意。
public sealed record SiteRouteNameRequest(string Key, string Title, string? Path, string? SourceUrl);

// Names 只含取得可用名稱的頁面；Error 有值＝AI 無法使用或呼叫失敗；
// Rejected＝最後仍沒有名稱的頁面 → AI 最後一次給的名稱與被退原因（顯示給使用者看）。
internal sealed class SiteCrawlAiQuotaException(string message) : Exception(message);

public sealed record SiteRouteNameResult(IReadOnlyDictionary<string, string> Names, string? Error,
    IReadOnlyDictionary<string, string>? Rejected = null)
{
    public bool QuotaExhausted { get; init; }
}

// 確認畫面的路徑名稱交給 AI 建議（使用者 2026-11-30 決定）：英文與數字、以 2 個單字為主最多 3 個、用「-」連接（SEO）。
// 這個格式只限制 AI 產生的名稱，使用者自己輸入的不受限。不合規則或撞名（同批互撞、和網站既有路徑名稱撞）的頁面
// 帶著被退原因再請 AI 重新命名一次，仍失敗就留空，由確認畫面標紅讓使用者填；不加 -2 流水號。
public sealed partial class SiteRouteNamer(IWebsiteAiService ai, CokerDbContext db, ILogger<SiteRouteNamer> logger)
{
    // 一批 40 頁曾整批回空（2026-12-17 妙管家），改 20 頁，回空時再對半拆。
    private const int ChunkSize = 20;
    private const int Rounds = 2;
    private const int MaxTaken = 2000;
    private const int MaxOutputTokens = 4000;
    private const int MaxTitleLength = 200;
    private const int MaxPathLength = 500;
    private const int MaxUrlLength = 500;
    private const int MaxWords = 3;
    private const int MaxLength = 50;

    // 單字＝英文或數字，大小寫不限、可以沒有英文字母（使用者 2026-11-30 決定）；1～3 個單字，用一個「-」連接。
    [GeneratedRegex(@"^[A-Za-z0-9]+(?:-[A-Za-z0-9]+){0,2}$")]
    private static partial Regex AiNamePattern();

    // 50 字是資料庫欄位 WebMenu.RouterName 的上限；Home 保留給首頁。
    public static bool IsValidAiName(string value) =>
        value.Length <= MaxLength && AiNamePattern().IsMatch(value) && !value.Equals("Home", StringComparison.OrdinalIgnoreCase);

    // AI 名稱不合格的原因（第二輪回饋給 AI、最後顯示給使用者）；合格時回傳 null。
    internal static string? RejectReason(string? name, IReadOnlySet<string> used)
    {
        if (string.IsNullOrWhiteSpace(name)) return "沒有回傳名稱";
        if (name.Split('-').Length > MaxWords) return "超過 3 個單字";
        if (!IsValidAiName(name)) return "格式不符，只能英文與數字、用一個 - 連接，最多 50 字，不能是 Home";
        if (used.Contains(name)) return "和其他頁面或網站既有的名稱重複";
        return null;
    }

    public async Task<SiteRouteNameResult> NameAsync(IReadOnlyList<SiteRouteNameRequest> pages, IEnumerable<string> taken,
        CancellationToken token)
    {
        var used = new HashSet<string>(taken.Where(name => !string.IsNullOrWhiteSpace(name)).Select(name => name.Trim()),
            StringComparer.OrdinalIgnoreCase) { "Home" };
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var rejected = new Dictionary<string, string>(StringComparer.Ordinal);
        var pending = pages.DistinctBy(page => page.Key, StringComparer.Ordinal).ToList();
        string? lastError = null;
        for (var round = 0; round < Rounds && pending.Count > 0; round++)
        {
            var failed = new List<SiteRouteNameRequest>();
            var batches = new Queue<SiteRouteNameRequest[]>(pending.Chunk(ChunkSize));
            while (batches.TryDequeue(out var chunk))
            {
                var (suggested, error, unavailable, quota, empty) = await RequestAsync(chunk, used, rejected, token);
                if (unavailable) return new(names, error) { QuotaExhausted = quota };
                // AI 整批回空內容（多半是輸出額度在思考時就用完）時拆成兩半再問，不讓整批一起失敗
                // （2026-12-17 妙管家匯入 40 頁剛好一整批全部沒名稱）。
                if (empty && chunk.Length > 1)
                {
                    batches.Enqueue(chunk[..(chunk.Length / 2)]);
                    batches.Enqueue(chunk[(chunk.Length / 2)..]);
                    continue;
                }
                lastError = error ?? lastError;
                for (var index = 0; index < chunk.Length; index++)
                {
                    // 先到先得：同批撞名的第二個以後、和既有名稱撞的，都帶著原因留到下一輪重新命名。
                    var page = chunk[index];
                    var name = suggested.GetValueOrDefault(index);
                    var reason = RejectReason(name, used);
                    if (reason == null)
                    {
                        used.Add(name!);
                        names[page.Key] = name!;
                        rejected.Remove(page.Key);
                        continue;
                    }
                    rejected[page.Key] = string.IsNullOrWhiteSpace(name) ? reason : $"{name}（{reason}）";
                    failed.Add(page);
                }
            }
            pending = failed;
        }

        if (pending.Count == 0) return new(names, null);
        var left = pending.ToDictionary(page => page.Key, page => rejected.GetValueOrDefault(page.Key) ?? "沒有回傳名稱",
            StringComparer.Ordinal);
        logger.LogInformation("Site crawl AI route naming left {Count} pages unnamed: {Rejected}", pending.Count,
            string.Join("; ", pending.Select(page => $"{page.Title} -> {left[page.Key]}")));
        return new(names, lastError, left);
    }

    // 確認畫面單列「重新建議」：taken 是畫面上其他列（含這列目前的名稱），再加上網站既有選單的路徑名稱。
    public async Task<SiteRouteNameResult> SuggestAsync(long websiteId, SiteRouteNameRequest page, IEnumerable<string> taken,
        CancellationToken token)
    {
        var siteRoutes = await db.WebMenus.AsNoTracking()
            .Where(menu => menu.FK_WebsiteId == websiteId && !menu.IsDeleted && menu.RouterName != null && menu.RouterName != "")
            .Select(menu => menu.RouterName!)
            .ToListAsync(token);
        return await NameAsync([page], siteRoutes.Concat(taken), token);
    }

    private async Task<(Dictionary<int, string> Names, string? Error, bool Unavailable, bool QuotaExhausted, bool Empty)> RequestAsync(
        IReadOnlyList<SiteRouteNameRequest> pages, IReadOnlySet<string> used,
        IReadOnlyDictionary<string, string> rejected, CancellationToken token)
    {
        var input = new AiChatInput(SystemPrompt, [new AiMessage("user", BuildUserMessage(pages, used, rejected))])
        {
            Feature = "site-route-naming",
            ResponseFormat = AiResponseFormat.JsonObject,
            MaxOutputTokens = MaxOutputTokens
        };
        var response = await ai.ChatAsync(input, token);
        if (response.QuotaExhausted || response.Status is 401 or 403 or 409 or 501)
            return ([], response.Message, true, response.QuotaExhausted, false);
        // 422＝AI 有回應但沒有可用文字（AiClient 的「沒有回傳完整可用的文字結果」）。
        var empty = response.Status == 422 || response.Status == 200 && string.IsNullOrWhiteSpace(response.Content);
        if (response.Status != 200 || string.IsNullOrWhiteSpace(response.Content))
            return ([], string.IsNullOrWhiteSpace(response.Message) ? "AI 沒有回覆。" : response.Message, false, false, empty);
        try
        {
            return (ParseResponse(response.Content), null, false, false, false);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return ([], "AI 回覆的格式不正確。", false, false, false);
        }
    }

    private const string SystemPrompt = """
        你負責替網站頁面取網址的路徑名稱（SEO 用），前台網址是 /站台/路徑名稱。
        規則：
        1. 依頁面標題（title）與上層頁面（path）判斷內容，取能表達頁面內容的英文名稱；舊站網址（url）只當參考，常常沒有意義。
        2. 以 2 個英文單字為主，最多 3 個；單字之間只能用一個「-」連接，不可有空格、底線、中文或其他符號，總長不超過 50 字元。
        3. 大小寫不限，建議單字字首大寫（About、Contact-Us）；縮寫、品牌、型號照原本寫法（FAQ、PoE、12G、4K-Monitor）。
           標題太短看不出內容時，可參考上層頁面補一個字（例 12G-SDI）。
        4. 同一系列只差在數字的頁面（例 耐溫 85℃、耐溫 90℃），用「主題字＋數字」區分（Temp-85C、Temp-90C），不要超過 3 個單字。
        5. 不可使用 Home；不可和 taken 清單中的名稱相同（不分大小寫）；同一批的名稱也不可彼此重複，意思相近時換一個說法。
        6. 頁面有 rejected 時，代表上次建議的名稱不被接受（括號內是原因），請換一個符合以上規則的名稱。
        7. 只輸出 JSON：{"names":[{"id":編號,"name":"Contact-Us"}]}。每個輸入頁面都要輸出一筆，id 照輸入的編號。
        """;

    private static string BuildUserMessage(IReadOnlyList<SiteRouteNameRequest> pages, IReadOnlySet<string> used,
        IReadOnlyDictionary<string, string> rejected) =>
        JsonConvert.SerializeObject(new
        {
            taken = used.Order(StringComparer.OrdinalIgnoreCase).Take(MaxTaken),
            pages = pages.Select((page, index) => new
            {
                id = index,
                title = Limit(page.Title, MaxTitleLength),
                path = Limit(page.Path, MaxPathLength),
                url = Limit(page.SourceUrl, MaxUrlLength),
                rejected = rejected.GetValueOrDefault(page.Key)
            })
        });

    private static string? Limit(string? value, int length) =>
        value == null || value.Length <= length ? value : value[..length];

    internal static Dictionary<int, string> ParseResponse(string content)
    {
        var root = JObject.Parse(StripCodeFence(content));
        if (root["names"] is not JArray items)
            throw new InvalidOperationException("AI 回覆缺少 names。");
        var result = new Dictionary<int, string>();
        foreach (var item in items.OfType<JObject>())
        {
            if (int.TryParse(item["id"]?.ToString(), out var id) && item["name"] is JValue { Type: JTokenType.String } name)
                result.TryAdd(id, name.ToString().Trim());
        }
        return result;
    }

    // 有些模型即使指定 JSON 仍會包一層 ```json。
    private static string StripCodeFence(string content)
    {
        var text = content.Trim();
        if (!text.StartsWith("```", StringComparison.Ordinal)) return text;
        var start = text.IndexOf('\n');
        var end = text.LastIndexOf("```", StringComparison.Ordinal);
        return start > 0 && end > start ? text[(start + 1)..end].Trim() : text;
    }
}
