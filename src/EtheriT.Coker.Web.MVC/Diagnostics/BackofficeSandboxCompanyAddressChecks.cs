using AutoMapper;
using EtheriT.Coker.Application.Company;
using System.ComponentModel.DataAnnotations;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static void CompanyAddressContracts(IMapper mapper)
    {
        foreach (var code in new[] { "CN", "HK", "GB", "JP", "US" })
            Require(InternationalAddressRules.Get(code).Fields.Select(field => field.Name).SequenceEqual(
                new[] { "AddressRegion", "AddressLocality", "PostalCode", "StreetAddress" }),
                "海外地址必須使用相同選填欄位及順序。");
        Require(InternationalAddressRules.Get("UNKNOWN").Fields.Single().Name == "StreetAddress",
            "未知規則必須保留自由地址輸入。");
        foreach (var source in new[] { "302新竹縣竹北市縣政十三路19號", "新竹縣 竹北市 縣政十三路19號" })
        {
            var address = new CompanyAddressInput { Address = source };
            CompanyAddress.Normalize(address);
            Require(address.AddressCountry == "TW" && address.AddressRegion == "新竹縣" &&
                address.AddressLocality == "竹北市" && address.PostalCode == "302" &&
                address.StreetAddress == "縣政十三路19號", "舊地址應拆成相同欄位並補既有行政區郵碼。");
            var saved = address.Address;
            CompanyAddress.Normalize(address);
            Require(saved == address.Address, "重複正規化不可重複行政區。");
        }
        foreach (var code in new[] { "30201", "302001" })
        {
            var address = new CompanyAddressInput { Address = code + "新竹縣竹北市路名 A 棟" };
            CompanyAddress.Normalize(address);
            Require(address.PostalCode == code && address.StreetAddress == "路名 A 棟", "郵碼及門牌內部空白應保留。");
        }
        var taiwan = new CompanyAddressInput { Address = "台南市新市區中正路1號" };
        CompanyAddress.Normalize(taiwan);
        Require(taiwan.AddressRegion == "臺南市" && taiwan.AddressLocality == "新市區", "應以真實行政區資料辨識台／臺與新市區。");

        var overseas = new CompanyDto
        {
            AddressCountry = "gb", AddressRegion = "London", AddressLocality = "Westminster",
            PostalCode = "SW1A 1AA", StreetAddress = "1 Test Street"
        };
        CompanyAddress.Normalize(overseas);
        Require(overseas.AddressCountry == "GB" && overseas.PostalCode == "SW1A 1AA", "海外代碼及英數郵碼應保留。");
        var entity = mapper.Map<EtheriT.Coker.Core.Models.Company>(overseas);
        var roundTrip = mapper.Map<CompanyDto>(entity);
        Require(roundTrip.AddressCountry == "GB" && roundTrip.AddressRegion == "London" &&
            roundTrip.AddressLocality == "Westminster" && roundTrip.PostalCode == "SW1A 1AA" &&
            roundTrip.StreetAddress == "1 Test Street" && roundTrip.Address == overseas.Address,
            "共用 Entity／DTO 雙向映射應保留各地址欄位。");

        foreach (var raw in new[] { "", "Unknown overseas address", "新竹縣資料不明" })
        {
            var address = new CompanyAddressInput { Address = raw };
            CompanyAddress.Normalize(address);
            Require(address.Address == raw && address.AddressCountry == "", "未知地址不能猜國家或丟原文。");
        }
        var full = new CompanyAddressInput { AddressCountry = "", Address = "302新竹縣竹北市原文" };
        CompanyAddress.Normalize(full);
        Require(full.AddressCountry == "" && full.Address == "302新竹縣竹北市原文", "明確完整地址模式不能自動轉換。");
        var optional = new CompanyAddressInput { AddressCountry = "TW", StreetAddress = "完整地址原文" };
        CompanyAddress.Normalize(optional);
        Require(optional.AddressRegion == "" && optional.AddressLocality == "" && optional.Address == "完整地址原文", "台灣行政區允許不選。");
        foreach (var invalid in new[]
        {
            new CompanyAddressInput { AddressCountry = "TW", AddressRegion = "新竹縣", AddressLocality = "中正區" },
            new CompanyAddressInput { AddressCountry = "TW", PostalCode = "ABC" },
            new CompanyAddressInput { AddressCountry = "T1" },
            new CompanyAddressInput { AddressCountry = "US", StreetAddress = new string('A', 151) }
        })
        {
            var rejected = false;
            try { CompanyAddress.Normalize(invalid); } catch (ValidationException) { rejected = true; }
            Require(rejected, "錯誤行政區／郵碼／國碼與超長地址必須拒絕。");
        }
        var display = new CompanyAddressInput { Address = "302新竹縣竹北市路名1號" };
        CompanyAddress.PrepareDisplay(display);
        Require(display.Address == "302新竹縣竹北市路名1號" && display.AddressCountry == "TW", "載入解析不能改寫原完整地址。");
    }
}
