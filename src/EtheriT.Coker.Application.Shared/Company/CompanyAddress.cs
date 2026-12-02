using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Globalization;

namespace EtheriT.Coker.Application.Company;

public static class CompanyAddress
{
    public static IReadOnlyDictionary<string, string> Countries { get; } = BuildCountries();

    private static Dictionary<string, string> BuildCountries()
    {
        var countries = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            var region = new RegionInfo(culture.Name);
            if (Regex.IsMatch(region.TwoLetterISORegionName, "^[A-Z]{2}$"))
                countries.TryAdd(region.TwoLetterISORegionName, region.EnglishName);
        }
        countries["TW"] = "台灣";
        countries["JP"] = "日本";
        countries["US"] = "美國";
        countries["GB"] = "英國";
        countries["HK"] = "香港";
        countries["CN"] = "中國";
        countries["SG"] = "新加坡";
        return countries;
    }
    private static readonly Lazy<Dictionary<string, Dictionary<string, string>>> TaiwanData = new(() =>
    {
        using var stream = typeof(CompanyAddress).Assembly.GetManifestResourceStream(
            "EtheriT.Coker.Application.Shared.Company.TaiwanAddress.json")
            ?? throw new InvalidOperationException("缺少台灣行政區資料");
        return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
    });

    // 來源為專案既有 jquery-twzipcode 1.7.14 行政區資料，不連外服務。
    public static IReadOnlyDictionary<string, Dictionary<string, string>> Taiwan => TaiwanData.Value;

    public static void PrepareDisplay(CompanyAddressInput value)
    {
        var original = value.Address;
        try { Normalize(value); }
        catch (ValidationException)
        {
            value.AddressCountry = "";
            value.AddressRegion = value.AddressLocality = value.PostalCode = value.StreetAddress = null;
        }
        // 載入不重寫完整地址；只有使用者儲存才採用共同格式。
        value.Address = original;
    }

    public static void Normalize(CompanyAddressInput value)
    {
        value.Address = value.Address?.Trim() ?? "";
        // 舊資料只在完整辨識縣市及鄉鎮時拆分，無法辨識保留全文、不猜國家。
        if (value.AddressCountry == null)
        {
            var postal = Regex.Match(value.Address, @"^(?<code>[0-9]{6}|[0-9]{5}|[0-9]{3})\s*");
            var remainder = postal.Success ? value.Address[postal.Length..] : value.Address;
            foreach (var county in Taiwan)
            {
                if (!remainder.Replace('台', '臺').StartsWith(county.Key, StringComparison.Ordinal)) continue;
                var local = remainder[county.Key.Length..].TrimStart();
                var district = county.Value.Keys.FirstOrDefault(name =>
                    local.Replace('台', '臺').StartsWith(name, StringComparison.Ordinal));
                if (district == null) break;
                value.AddressCountry = "TW";
                value.AddressRegion = county.Key;
                value.AddressLocality = district;
                value.PostalCode = postal.Success ? postal.Groups["code"].Value : county.Value[district];
                value.StreetAddress = local[district.Length..].TrimStart();
                break;
            }
        }

        value.AddressCountry = value.AddressCountry?.Trim().ToUpperInvariant() ?? "";
        if (value.AddressCountry.Length == 0)
        {
            value.AddressRegion = value.AddressLocality = value.PostalCode = value.StreetAddress = null;
            Validator.ValidateObject(value, new ValidationContext(value), validateAllProperties: true);
            return;
        }
        if (!Countries.ContainsKey(value.AddressCountry))
            throw new ValidationException("請選擇有效的國家／地區，或留白使用完整地址。");

        value.AddressRegion = value.AddressRegion?.Trim() ?? "";
        value.AddressLocality = value.AddressLocality?.Trim() ?? "";
        value.PostalCode = value.PostalCode?.Trim() ?? "";
        value.StreetAddress = value.StreetAddress?.Trim() ?? "";
        if (value.AddressCountry == "TW")
        {
            value.AddressRegion = value.AddressRegion.Replace('台', '臺');
            value.AddressLocality = value.AddressLocality.Replace('台', '臺');
            if (value.AddressRegion.Length > 0 && !Taiwan.ContainsKey(value.AddressRegion))
                throw new ValidationException("請選擇有效的台灣縣市。");
            if (value.AddressLocality.Length > 0 &&
                (!Taiwan.TryGetValue(value.AddressRegion, out var districts) || !districts.ContainsKey(value.AddressLocality)))
                throw new ValidationException("鄉鎮與縣市不符，請重新選擇。");
            if (value.PostalCode.Length == 0 && Taiwan.TryGetValue(value.AddressRegion, out var towns) &&
                towns.TryGetValue(value.AddressLocality, out var code)) value.PostalCode = code;
            if (value.PostalCode.Length > 0 && !Regex.IsMatch(value.PostalCode, @"^(?:[0-9]{3}|[0-9]{5}|[0-9]{6})$"))
                throw new ValidationException("台灣郵遞區號需為 3、5 或 6 碼數字。");
        }
        value.Address = InternationalAddressRules.Format(value);
        Validator.ValidateObject(value, new ValidationContext(value), validateAllProperties: true);
    }
}
