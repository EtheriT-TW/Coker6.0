using System.Text;

namespace EtheriT.Coker.Application.Shared.Common
{
    /// <summary>網站的品牌設定狀態，後台用來決定是否顯示品牌欄位與品牌過濾。</summary>
    public class ProductBrandSettingDto
    {
        /// <summary>網站是否有任何勾選「品牌」的標籤。</summary>
        public bool HasBrandTags { get; set; }
        /// <summary>網站資訊的預設品牌／自有品牌名稱。</summary>
        public string? DefaultBrandName { get; set; }
        /// <summary>有品牌標籤或有預設品牌，才算有設定品牌。</summary>
        public bool IsConfigured => HasBrandTags || !string.IsNullOrWhiteSpace(DefaultBrandName);
    }

    /// <summary>商品品牌來源。</summary>
    public enum ProductBrandSourceEnum
    {
        /// <summary>沒有品牌標籤，網站也沒設定預設品牌。</summary>
        None = 0,
        /// <summary>來自商品的品牌標籤。</summary>
        Tag = 1,
        /// <summary>來自網站資訊的「預設品牌／自有品牌」。</summary>
        SiteDefault = 2,
        /// <summary>商品同時有多個不同品牌的品牌標籤，資料需整理，不輸出品牌。</summary>
        Conflict = 3
    }

    /// <summary>商品身上一個「是品牌」的標籤。</summary>
    public sealed record ProductBrandTag(long TagId, string Title, string? BrandName)
    {
        public string Name => string.IsNullOrWhiteSpace(BrandName) ? Title.Trim() : BrandName.Trim();
    }

    public sealed class ProductBrandInfo
    {
        public string? Name { get; set; }
        public ProductBrandSourceEnum Source { get; set; }
        public long? TagId { get; set; }
        public string? TagTitle { get; set; }
        /// <summary>衝突時列出的品牌名稱，供後台顯示。</summary>
        public List<string> ConflictNames { get; set; } = new();
        /// <summary>有多個品牌標籤，但依商品名稱判斷出其中一個（ConflictNames 保留全部名稱）。</summary>
        public bool ResolvedByTitle { get; set; }

        public string SourceLabel => Source switch
        {
            ProductBrandSourceEnum.Tag => "標籤",
            ProductBrandSourceEnum.SiteDefault => "預設",
            ProductBrandSourceEnum.Conflict => "多個品牌標籤",
            _ => "未設定"
        };

        public string DisplayText => Source switch
        {
            ProductBrandSourceEnum.Tag when ResolvedByTitle => $"{Name}（依商品名稱，另有：{string.Join("、", ConflictNames.Where(n => !string.Equals(n, Name, StringComparison.OrdinalIgnoreCase)))}）",
            ProductBrandSourceEnum.Tag or ProductBrandSourceEnum.SiteDefault => $"{Name}（{SourceLabel}）",
            ProductBrandSourceEnum.Conflict => $"多個品牌標籤：{string.Join("、", ConflictNames)}",
            _ => "未設定"
        };
    }

    /// <summary>
    /// 商品品牌判斷規則（多站共用，不依任何站的 Id 或名稱）：
    /// 品牌標籤 → 網站預設品牌 → 不輸出。
    /// 同一商品有多個「不同名稱」的品牌標籤時視為衝突，不輸出品牌，也不退回預設品牌，由後台列表提示整理。
    /// </summary>
    public static class ProductBrandRules
    {
        /// <summary>前台標籤搜尋頁的關鍵字代號（與商品頁標籤連結相同）。</summary>
        public const string TagSearchType = "-2";

        /// <summary>
        /// 品牌判斷：品牌標籤 → 網站預設品牌 → 無。
        /// 商品有多個不同品牌標籤時，若給了商品名稱，取名稱中最早出現的品牌（例如「ODK 帝國蠟」同時掛 ODK、TACSystem → ODK）；
        /// 名稱裡都沒出現或無法分出先後，才算衝突、不輸出品牌。
        /// </summary>
        public static ProductBrandInfo Resolve(IEnumerable<ProductBrandTag>? brandTags, string? siteDefaultBrandName, string? productTitle = null)
        {
            var tags = (brandTags ?? Enumerable.Empty<ProductBrandTag>())
                .Where(tag => !string.IsNullOrWhiteSpace(tag.Name))
                .OrderBy(tag => tag.TagId)
                .ToList();
            var names = tags
                .Select(tag => tag.Name)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (names.Count > 1)
            {
                var winner = PickByTitle(names, productTitle);
                if (winner != null)
                {
                    var winnerTag = tags.First(tag => string.Equals(tag.Name, winner, StringComparison.OrdinalIgnoreCase));
                    return new ProductBrandInfo
                    {
                        Name = winnerTag.Name,
                        Source = ProductBrandSourceEnum.Tag,
                        TagId = winnerTag.TagId,
                        TagTitle = winnerTag.Title.Trim(),
                        ConflictNames = names,
                        ResolvedByTitle = true
                    };
                }

                return new ProductBrandInfo
                {
                    Source = ProductBrandSourceEnum.Conflict,
                    ConflictNames = names
                };
            }

            if (tags.Count > 0)
            {
                var tag = tags[0];
                return new ProductBrandInfo
                {
                    Name = tag.Name,
                    Source = ProductBrandSourceEnum.Tag,
                    TagId = tag.TagId,
                    TagTitle = tag.Title.Trim()
                };
            }

            var siteDefault = siteDefaultBrandName?.Trim();
            return string.IsNullOrWhiteSpace(siteDefault)
                ? new ProductBrandInfo { Source = ProductBrandSourceEnum.None }
                : new ProductBrandInfo { Name = siteDefault, Source = ProductBrandSourceEnum.SiteDefault };
        }

        /// <summary>多個品牌時，回傳商品名稱中最早出現的品牌名稱；沒有或分不出先後時回傳 null。</summary>
        private static string? PickByTitle(List<string> names, string? productTitle)
        {
            var title = PrepareForMatch(productTitle);
            if (title.Length == 0) return null;

            var positions = names.Select(name =>
            {
                // 比對用字詞：品牌名稱本身與拆出的字詞（例如 Mercedes-Benz → mercedes benz、mercedes、benz）。
                // 拆出的字詞至少 4 個字母或 2 個中日韓文字，避免 Red Line 的 red 這類常見字誤判。
                // 不用標籤名稱的字詞：標籤常含「快樂跑」「原廠共用區」這類系列或分類字，會誤判。
                var full = PrepareForMatch(name);
                var keys = new List<string>();
                if (IsUsableKey(full)) keys.Add(full);
                keys.AddRange(full.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Where(key => key.Length >= 4 || (key.Length >= 2 && key.Any(IsCjk))));
                var best = keys.Distinct()
                    .Select(key => FindWord(title, key))
                    .Where(index => index >= 0)
                    .DefaultIfEmpty(int.MaxValue)
                    .Min();
                return (Name: name, Position: best);
            }).OrderBy(x => x.Position).ToList();

            if (positions[0].Position == int.MaxValue) return null;
            if (positions.Count > 1 && positions[1].Position == positions[0].Position) return null;
            return positions[0].Name;
        }

        /// <summary>
        /// 轉小寫、去掉撇號（Dr. Beasley's／Dr. Beasley‘s 視為相同），其餘標點換成空白。
        /// </summary>
        private static string PrepareForMatch(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var builder = new StringBuilder(value.Length);
            var space = false;
            foreach (var ch in value)
            {
                if (ch is '\'' or '’' or '‘' or '`' or '´') continue;
                if (char.IsLetterOrDigit(ch))
                {
                    builder.Append(char.ToLowerInvariant(ch));
                    space = false;
                }
                else if (!space && builder.Length > 0)
                {
                    builder.Append(' ');
                    space = true;
                }
            }
            return builder.ToString().TrimEnd();
        }

        /// <summary>
        /// 找字詞位置。英數字詞前後不能緊接英數字（ATE 不會比對到 Water、303 不會比對到料號裡的數字）；
        /// 中日韓文字詞不限前後。
        /// </summary>
        private static int FindWord(string title, string key)
        {
            var cjk = key.Any(IsCjk);
            for (var index = title.IndexOf(key, StringComparison.Ordinal); index >= 0;
                 index = title.IndexOf(key, index + 1, StringComparison.Ordinal))
            {
                if (cjk) return index;
                var before = index == 0 || !char.IsAsciiLetterOrDigit(title[index - 1]);
                var afterIndex = index + key.Length;
                var after = afterIndex >= title.Length || !char.IsAsciiLetterOrDigit(title[afterIndex]);
                if (before && after) return index;
            }
            return -1;
        }

        private static bool IsCjk(char ch) => ch >= 0x2E80;

        /// <summary>太短的字詞容易誤判：中日韓文至少 2 字，其他至少 3 字。</summary>
        private static bool IsUsableKey(string key) =>
            key.Length >= 3 || (key.Length == 2 && key.Any(IsCjk));

        /// <summary>與前台 co.Directory.encodeSearchKeyword 相同：~b64~ + UTF-8 base64url。</summary>
        public static string EncodeSearchKeyword(string? value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            return "~b64~" + Convert.ToBase64String(Encoding.UTF8.GetBytes(value))
                .Replace('+', '-')
                .Replace('/', '_')
                .TrimEnd('=');
        }

        /// <summary>品牌標籤的前台搜尋頁網址（不含開頭斜線），例如 C8SHOP/Search/Get/-2/~b64~…。</summary>
        public static string TagSearchPath(string? orgName, string tagTitle)
        {
            var org = (orgName ?? string.Empty).Trim('/');
            var path = $"Search/Get/{TagSearchType}/{EncodeSearchKeyword(tagTitle)}";
            return org.Length == 0 ? path : $"{org}/{path}";
        }
    }
}
