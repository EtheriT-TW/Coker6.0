using System.ComponentModel.DataAnnotations;

namespace EtheriT.Coker.Application.Company;

/// <summary>三端共用。Country 空字串為完整地址模式；null 相容舊客戶端。</summary>
public class CompanyAddressInput
{
    [StringLength(150, ErrorMessage = "完整地址合計不可超過 150 個字元。")] public string? Address { get; set; }
    [StringLength(2, ErrorMessage = "請選擇有效的國家／地區。")] public string? AddressCountry { get; set; }
    [StringLength(100, ErrorMessage = "縣市／州／省不可超過 100 個字元。")] public string? AddressRegion { get; set; }
    [StringLength(100, ErrorMessage = "鄉鎮／城市不可超過 100 個字元。")] public string? AddressLocality { get; set; }
    [StringLength(20, ErrorMessage = "郵遞區號不可超過 20 個字元。")] public string? PostalCode { get; set; }
    [StringLength(150, ErrorMessage = "詳細地址不可超過 150 個字元。")] public string? StreetAddress { get; set; }
}
