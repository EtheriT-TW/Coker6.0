using System.Text.Json;
using System.Text.Json.Serialization;
using EtheriT.Coker.Application.Shared;

namespace EtheriT.Coker.Application.SiteCrawl;

public sealed class SiteCrawlStateStore(IUploadPathResolver paths)
{
    private const int Version = 1;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public async Task<SiteCrawlImportState> LoadAsync(string orgName, Uri source, CancellationToken token)
    {
        var path = StatePath(orgName);
        var (state, recovered) = await ReadSavedAsync(path, token);
        if (state != null && NormalizeHost(state.SourceHost) != NormalizeHost(source.IdnHost))
            throw new SiteCrawlSourceMismatchException(state.SourceHost, source.IdnHost);
        return new SiteCrawlImportState(path, state ?? new SiteCrawlState(Version, source.IdnHost, null, new()), recovered, state != null)
        {
            KeepsExisting = File.Exists(KeepPath(orgName))
        };
    }

    // 這個網站已匯入的來源網址，還沒匯入過時為 null。舊的對照沒有記完整網址，用來源網域的首頁代替。
    public async Task<string?> FindSourceUrlAsync(string orgName, CancellationToken token)
    {
        var (state, _) = await ReadSavedAsync(StatePath(orgName), token);
        if (state == null) return null;
        if (state.SourceUrl != null) return state.SourceUrl;
        var isHttp = state.Items.Values.Any(item => item.SourceUrl?.StartsWith("http://", StringComparison.OrdinalIgnoreCase) == true);
        return new UriBuilder(isHttp ? "http" : "https", state.SourceHost).Uri.AbsoluteUri;
    }

    private string KeepPath(string orgName) => Path.Combine(paths.GetRootPath(orgName), "_crawl", "keep-existing");

    // 目前有效的對照原文；沒有匯入過時為 null。
    internal async Task<string?> ReadTextAsync(string orgName, CancellationToken token)
    {
        try
        {
            var (state, _) = await ReadSavedAsync(StatePath(orgName), token);
            return state == null ? null : JsonSerializer.Serialize(state, JsonOptions);
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    internal static SiteCrawlState? Parse(string? json) =>
        json == null ? null : JsonSerializer.Deserialize<SiteCrawlState>(json, JsonOptions);

    // 清除或還原後換成指定版本的對照；json 為 null 表示回到沒有匯入過。
    internal async Task ReplaceAsync(string orgName, string? json, bool keepExisting)
    {
        var path = StatePath(orgName);
        if (Parse(json) is { } state)
            await WriteAsync(path, state, recovered: false);
        else
        {
            // 資料夾不存在時沒有檔案可刪，File.Delete 會丟例外。
            if (!System.IO.Directory.Exists(Path.GetDirectoryName(path))) return;
            // 先刪備份：中途失敗時正式檔還在，可以再執行一次。
            File.Delete(path + ".bak");
            File.Delete(path);
        }
        if (keepExisting) await File.WriteAllTextAsync(KeepPath(orgName), "");
        else File.Delete(KeepPath(orgName));
    }

    private string StatePath(string orgName) => Path.Combine(paths.GetRootPath(orgName), "_crawl", "import-state.json");

    private static async Task<(SiteCrawlState? State, bool Recovered)> ReadSavedAsync(string path, CancellationToken token)
    {
        if (await ReadAsync(path, token) is { } state) return (state, false);
        var backup = await ReadAsync(path + ".bak", token);
        return (backup, backup != null);
    }

    internal static string NormalizeHost(string host)
    {
        host = host.ToLowerInvariant();
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }

    private static async Task<SiteCrawlState?> ReadAsync(string path, CancellationToken token)
    {
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var state = await JsonSerializer.DeserializeAsync<SiteCrawlState>(stream, JsonOptions, token);
            return state is { Version: Version, Items: not null } && !string.IsNullOrWhiteSpace(state.SourceHost)
                && state.Items.Values.All(item => item is { NewId: > 0 }) ? state : null;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or JsonException)
        {
            return null;
        }
    }

    internal static async Task WriteAsync(string path, SiteCrawlState state, bool recovered)
    {
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        await using (var stream = File.Create(temporary))
            await JsonSerializer.SerializeAsync(stream, state, JsonOptions);

        // 匯入中每建一筆就存一次，Windows 上防毒或索引服務剛好開著檔案時 File.Replace 會丟 IOException；
        // 短暫等待後重試，不讓一次碰撞就整份對照沒存（2026-12-17 妙管家重新匯入）。
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (File.Exists(path))
                    // 正式檔損毀時保留仍可用的備份，避免用壞檔蓋掉最後一份有效對照。
                    File.Replace(temporary, path, recovered ? null : path + ".bak");
                else
                    File.Move(temporary, path);
                return;
            }
            catch (IOException) when (attempt < MaxWriteAttempts)
            {
                await Task.Delay(WriteRetryDelay * attempt);
            }
        }
    }

    private const int MaxWriteAttempts = 4;
    private static readonly TimeSpan WriteRetryDelay = TimeSpan.FromMilliseconds(200);
}

public sealed class SiteCrawlSourceMismatchException(string original, string requested) : InvalidOperationException(
    $"這個網站的匯入來源為「{original}」，無法從「{requested}」匯入。如果舊站確實換了網域，請刪除該站 upload 下的 _crawl 資料夾後重新匯入。")
{
}

public sealed class SiteCrawlImportState
{
    private readonly string path;
    private SiteCrawlState state;
    private bool recovered;
    private bool dirty;

    internal bool HasSavedState { get; }

    // 清除匯入資料時有保留的項目：下次匯入不當成第一次匯入，遇到既有內容列為衝突，不直接覆蓋。
    internal bool KeepsExisting { get; init; }

    internal SiteCrawlImportState(string path, SiteCrawlState state, bool recovered, bool hasSavedState)
    {
        this.path = path;
        this.state = state;
        this.recovered = recovered;
        HasSavedState = hasSavedState;
    }

    internal SiteCrawlStateItem? Find(string key) => state.Items.GetValueOrDefault(key);
    internal IReadOnlyDictionary<string, SiteCrawlStateItem> Items => state.Items;

    // 記下第一次匯入的網址。不標記 dirty：有實際匯入資料時才跟著存檔，匯入前就失敗的網址不會被綁定。
    internal void RememberSource(Uri source)
    {
        if (state.SourceUrl == null) state = state with { SourceUrl = source.AbsoluteUri };
    }

    internal void RememberList(string key, long id, Uri list)
    {
        if (Find(key) is not { } previous || previous.NewId != id || previous.SourceListUrl == list.AbsoluteUri) return;
        state.Items[key] = previous with { SourceListUrl = list.AbsoluteUri };
        dirty = true;
    }

    internal string MenuKey(Uri url)
    {
        var key = "Menu|" + SiteLayoutScanner.PageKey(url);
        if (Find(key) != null || url.HostNameType != UriHostNameType.Dns) return key;
        var host = SiteCrawlStateStore.NormalizeHost(url.IdnHost);
        var alternate = new UriBuilder(url) { Host = host == url.IdnHost ? "www." + host : host }.Uri;
        var alternateKey = "Menu|" + SiteLayoutScanner.PageKey(alternate);
        return Find(alternateKey) != null ? alternateKey : key;
    }

    public Task RecordTargetAsync(string key, long id, Uri? source, string? title, bool created) =>
        RecordTargetAsync(key, id, source, title, created, null, null);

    internal async Task RecordTargetAsync(string key, long id, Uri? source, string? title, bool created,
        string? writtenTitle, SiteCrawlFields? writtenFields)
    {
        if (state.Items.TryGetValue(key, out var previous) && previous.NewId == id)
        {
            if (writtenFields == null || writtenFields == previous.WrittenFields) return;
            state.Items[key] = previous with { WrittenFields = writtenFields };
        }
        else
        {
            // 先保留已取得的 Id。內容半途失敗時，空指紋可以讓下次接著寫。
            state.Items[key] = new SiteCrawlStateItem(id, null, null, writtenTitle, DateTimeOffset.UtcNow,
                source?.AbsoluteUri, title, writtenFields);
        }
        dirty = true;
        if (created) await SaveAsync();
    }

    internal void RecordWritten(string key, long id, Uri? source, string? title, string? sourceHash, SiteCrawlWritten written,
        SiteCrawlFields? sourceFields = null, string? desktopImage = null, string? sourceListUrl = null)
    {
        var previous = Find(key);
        if (sourceListUrl == null && previous?.NewId == id) sourceListUrl = previous.SourceListUrl;
        var kept = previous?.NewId == id ? previous : null;
        state.Items[key] = new SiteCrawlStateItem(id, sourceHash, written.Hash, written.Title, DateTimeOffset.UtcNow,
            source?.AbsoluteUri, title, written.Fields, sourceFields, desktopImage, written.DraftHash, sourceListUrl, true,
            kept?.WrittenParentId, kept?.WrittenSerNo, kept?.ContentHash);
        dirty = true;
    }

    // 匯入寫入的選單上層（0＝第一層）與文章排序值，之後比對現在的值就知道有沒有人調過。
    internal void RecordParent(string key, long id, long? parentId)
    {
        if (Find(key) is not { } item || item.NewId != id) return;
        state.Items[key] = item with { WrittenParentId = parentId ?? 0 };
        dirty = true;
    }

    internal void RecordSerNo(string key, long id, int serNo)
    {
        if (Find(key) is not { } item || item.NewId != id || item.WrittenSerNo == serNo) return;
        state.Items[key] = item with { WrittenSerNo = serNo };
        dirty = true;
    }

    // 文章內容指紋，之後換 id 重新刊登時用來認出同一篇。
    internal void RecordContent(string key, long id, string contentHash)
    {
        if (Find(key) is not { } item || item.NewId != id || item.ContentHash == contentHash) return;
        state.Items[key] = item with { ContentHash = contentHash };
        dirty = true;
    }

    // 同一篇內容改用另一個舊站 id：對照整筆移過去，寫入基準不變，仍能分辨新站有沒有人改過。
    internal void MoveItem(string from, string to, Uri source)
    {
        if (!state.Items.Remove(from, out var item)) return;
        state.Items[to] = item with { SourceUrl = source.AbsoluteUri };
        dirty = true;
    }

    // 要改成文章的選單（SiteMenuAdjuster）：改放在另一個 key，匯入就不再當成選單；文章建好後移除，沒建成就還原。
    private const string RetiredPrefix = "Retired";

    internal void RetireMenu(string key)
    {
        if (!state.Items.Remove(key, out var item)) return;
        state.Items[RetiredPrefix + key] = item;
        dirty = true;
    }

    internal IEnumerable<(string Key, SiteCrawlStateItem Item)> RetiredMenus() =>
        state.Items.Where(x => x.Key.StartsWith(RetiredPrefix, StringComparison.Ordinal)).Select(x => (x.Key, x.Value));

    internal void RestoreMenu(string retiredKey)
    {
        if (!state.Items.Remove(retiredKey, out var item)) return;
        state.Items.TryAdd(retiredKey[RetiredPrefix.Length..], item);
        dirty = true;
    }

    internal void ForgetRetired(string retiredKey) => dirty |= state.Items.Remove(retiredKey);

    // SiteRouteRenamer 改寫內容裡的連結後：寫入指紋原本和匯入時一致（沒被手動改過）的項目改用新指紋，
    // 下次重新匯入才不會被誤判成人工修改。被手動改過的項目維持原本的指紋（仍判成衝突）。
    internal void RebaseWritten(string prefix, long id, string oldHash, string newHash,
        string? oldDraft = null, string? newDraft = null, string? desktopImage = null)
    {
        foreach (var (key, item) in state.Items.ToList())
        {
            if (!key.StartsWith(prefix, StringComparison.Ordinal) || item.NewId != id || item.WrittenHash != oldHash) continue;
            if (desktopImage != null && !string.Equals(item.DesktopImage, desktopImage, StringComparison.OrdinalIgnoreCase)) continue;
            if (item.WrittenDraftHash != null && item.WrittenDraftHash != oldDraft) continue;
            state.Items[key] = item with { WrittenHash = newHash, WrittenDraftHash = item.WrittenDraftHash == null ? null : newDraft };
            dirty = true;
        }
    }

    public void RememberConflict(string key, long id, Uri source, string title, string sourceHash)
    {
        var previous = Find(key) is { } item && item.NewId == id
            ? item : new SiteCrawlStateItem(id, null, null, null, DateTimeOffset.UtcNow, null, null);
        // 已看過的來源版本可向前推進，寫入基準仍只來自實際匯入。
        state.Items[key] = previous with { SourceHash = sourceHash, SourceUrl = source.AbsoluteUri, SourceTitle = title };
        dirty = true;
    }

    internal void RecordFields(string key, long id, SiteCrawlFields written, SiteCrawlFields? source, Uri? sourceList)
    {
        if (Find(key) is not { } previous || previous.NewId != id) return;
        state.Items[key] = previous with
        {
            WrittenFields = written,
            SourceFields = source,
            SourceListUrl = sourceList?.AbsoluteUri ?? previous.SourceListUrl
        };
        dirty = true;
    }

    internal void Complete()
    {
        state = state with { LastImportedAt = DateTimeOffset.UtcNow };
        dirty = true;
    }

    public async Task SaveAsync()
    {
        if (!dirty) return;
        await SiteCrawlStateStore.WriteAsync(path, state, recovered);
        recovered = false;
        dirty = false;
    }
}

internal sealed record SiteCrawlState(
    [property: JsonRequired] int Version,
    [property: JsonRequired] string SourceHost,
    DateTimeOffset? LastImportedAt,
    [property: JsonRequired] Dictionary<string, SiteCrawlStateItem> Items,
    string? SourceUrl = null);

internal sealed record SiteCrawlStateItem(long NewId, string? SourceHash, string? WrittenHash, string? WrittenTitle,
    DateTimeOffset ImportedAt, string? SourceUrl, string? SourceTitle, SiteCrawlFields? WrittenFields = null,
    SiteCrawlFields? SourceFields = null, string? DesktopImage = null, string? WrittenDraftHash = null, string? SourceListUrl = null,
    bool HasVerifiedContentBaseline = false, long? WrittenParentId = null, int? WrittenSerNo = null,
    string? ContentHash = null);

internal sealed record SiteCrawlFields(DateTime? NodeDate = null, string? Description = null, string? Introduction = null,
    string? LinkUrl = null);
