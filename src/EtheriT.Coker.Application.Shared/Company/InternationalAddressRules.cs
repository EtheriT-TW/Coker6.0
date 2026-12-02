
namespace EtheriT.Coker.Application.Company;

public sealed record AddressFieldRule(string Name, string Label);
public sealed record AddressCountryRule(IReadOnlyList<AddressFieldRule> Fields, string PostalExample);

/// <summary>三端共用選填欄位契約。僅控制欄位與格式，不宣稱驗證實際地址。</summary>
public static class InternationalAddressRules
{
    private static readonly AddressCountryRule Standard = new(
        [new("AddressRegion", "行政區"), new("AddressLocality", "城市"),
         new("PostalCode", "郵遞區號"), new("StreetAddress", "詳細地址")], "");
    public static IReadOnlyDictionary<string, AddressCountryRule> All { get; } =
        CompanyAddress.Countries.Keys.ToDictionary(code => code, _ => Standard);
    public static AddressCountryRule Get(string? country) =>
        country != null && All.TryGetValue(country, out var rule) ? rule :
            new AddressCountryRule([new("StreetAddress", "完整地址")], "");

    public static string Format(CompanyAddressInput address)
    {
        if (string.IsNullOrEmpty(address.AddressCountry)) return address.Address ?? "";
        var values = new Dictionary<string, string?>
        {
            ["AddressRegion"] = address.AddressRegion, ["AddressLocality"] = address.AddressLocality,
            ["PostalCode"] = address.PostalCode, ["StreetAddress"] = address.StreetAddress
        };
        // 台灣相容既有完整地址；海外依共用欄位順序，額外既有值不丟棄。
        var order = address.AddressCountry == "TW"
            ? new[] { "PostalCode", "AddressRegion", "AddressLocality", "StreetAddress" }
            : Get(address.AddressCountry).Fields.Select(field => field.Name).Concat(values.Keys).Distinct();
        return string.Join(" ", new[] { address.AddressCountry == "TW" ? "" : address.AddressCountry }
            .Concat(order.Select(name => values[name])).Where(value => !string.IsNullOrWhiteSpace(value)));
    }
}
