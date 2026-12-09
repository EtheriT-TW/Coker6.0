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

        public string SourceLabel => Source switch
        {
            ProductBrandSourceEnum.Tag => "標籤",
            ProductBrandSourceEnum.SiteDefault => "預設",
            ProductBrandSourceEnum.Conflict => "多個品牌標籤",
            _ => "未設定"
        };

        public string DisplayText => Source switch
        {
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

        public static ProductBrandInfo Resolve(IEnumerable<ProductBrandTag>? brandTags, string? siteDefaultBrandName)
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
