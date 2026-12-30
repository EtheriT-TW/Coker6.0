using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EtheriT.Coker.Application.Shared.Dto.enumType.Logistics;
using EtheriT.Coker.Application.Shared.Dto.Freight;

namespace EtheriT.Coker.Application.Shared.Common
{
    /// <summary>
    /// 商品結構化資料的運費（shippingDetails）與退貨政策（hasMerchantReturnPolicy）規則。
    /// 設定放在商店設定（StoreSet 群組 2），運費從啟用中的「一般」運費方案自動帶出。
    /// </summary>
    public static class ProductOfferPolicyRules
    {
        public const long SettingGroupId = 2;
        public const string ReturnPolicyUrlKey = "ReturnPolicyUrl";
        public const string ReturnDaysKey = "ReturnDays";
        public const string NoReturnTagKey = "NoReturnTag";
        public const string NoReturnNoticeKey = "NoReturnNotice";
        public const string DefaultNoReturnNotice = "此商品非瑕疵恕不接受退換貨。";

        /// <summary>現有物流方式都是台灣境內配送（郵局、宅配、超商、自取）。</summary>
        public const string ShippingCountry = "TW";

        private const int MaxReturnDays = 365;

        /// <summary>退貨天數；未填、非數字或 0 以下視為未設定，不輸出退貨政策。</summary>
        public static int? ParseReturnDays(string? value)
            => int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var days) && days > 0
                ? Math.Min(days, MaxReturnDays)
                : null;

        /// <summary>不可退貨標籤以標籤選擇模組選取，存成逗號分隔的標籤 Id；標籤改名不影響。</summary>
        public static IReadOnlyCollection<long> ParseTagIds(string? value)
            => (value ?? string.Empty)
                .Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(e => long.TryParse(e.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0)
                .Where(id => id > 0)
                .ToHashSet();

        public static bool IsNoReturn(IEnumerable<long>? productTagIds, IReadOnlyCollection<long> noReturnTagIds)
            => noReturnTagIds.Count > 0 && productTagIds != null && productTagIds.Any(noReturnTagIds.Contains);

        /// <summary>只有「一般」狀態的方案適用全部商品；「特殊」方案只給指定商品使用，不列入。</summary>
        public static List<FreightDisplayDto> GeneralPlans(IEnumerable<FreightDisplayDto>? plans)
            => (plans ?? Enumerable.Empty<FreightDisplayDto>())
                .Where(p => p.FreightStatusType == (int)FreightStatusTypeEnum.一般)
                .ToList();

        /// <summary>
        /// 商品適用的運費方案：商品綁定了「特殊」方案（例如加侖裝不可超商取貨）時只用這些方案，
        /// 與購物車相同；沒有綁定時用全站「一般」方案。
        /// </summary>
        public static List<FreightDisplayDto> PlansForProduct(IEnumerable<FreightDisplayDto>? plans, IEnumerable<long>? mappedPlanIds)
        {
            var all = (plans ?? Enumerable.Empty<FreightDisplayDto>()).ToList();
            var mapped = (mappedPlanIds ?? Enumerable.Empty<long>()).ToHashSet();
            var special = all
                .Where(p => p.Id.HasValue && mapped.Contains(p.Id.Value) &&
                            p.FreightStatusType == (int)FreightStatusTypeEnum.特殊)
                .ToList();
            return special.Count > 0 ? special : GeneralPlans(all);
        }

        /// <summary>單一商品（一件）以此價格下單時的運費；依箱計費需看包裝點數，無法單獨推算，回傳 null。</summary>
        public static decimal? ShippingRate(FreightDisplayDto plan, decimal price)
        {
            switch ((FreightTypeEnum)plan.FreightType)
            {
                case FreightTypeEnum.免運費:
                    return 0m;
                case FreightTypeEnum.單筆計算:
                    var origin = Math.Max(0, plan.Freight ?? 0);
                    var lowCon = plan.Low_Con ?? 0;
                    if (plan.DiscountFreightType == null || lowCon <= 0 || price < lowCon) return origin;
                    var discount = Math.Max(0, plan.Dis_Freight ?? 0);
                    return (DiscountFreightType)plan.DiscountFreightType.Value switch
                    {
                        DiscountFreightType.指定折抵後運費 => discount,
                        DiscountFreightType.折抵固定運費金額 => Math.Max(0, origin - discount),
                        _ => origin
                    };
                default:
                    return null;
            }
        }

        /// <summary>每個可計算的一般方案輸出一筆運費；同金額只留一筆。</summary>
        public static List<Dictionary<string, object?>>? BuildShippingDetails(
            IReadOnlyCollection<FreightDisplayDto> generalPlans, decimal price, string currency)
        {
            var rates = generalPlans
                .Select(p => ShippingRate(p, price))
                .Where(r => r.HasValue)
                .Select(r => r!.Value)
                .Distinct()
                .OrderBy(r => r)
                .ToList();
            if (rates.Count == 0) return null;
            return rates.Select(rate => new Dictionary<string, object?>
            {
                ["@type"] = "OfferShippingDetails",
                ["shippingRate"] = new Dictionary<string, object?>
                {
                    ["@type"] = "MonetaryAmount",
                    ["value"] = rate.ToString("0.################", CultureInfo.InvariantCulture),
                    ["currency"] = currency
                },
                ["shippingDestination"] = new Dictionary<string, object?>
                {
                    ["@type"] = "DefinedRegion",
                    ["addressCountry"] = ShippingCountry
                }
            }).ToList();
        }

        /// <summary>
        /// 退貨政策：不可退貨商品 → 不接受退貨；否則有設定天數才輸出。
        /// 退貨運費：所有一般方案都免運 → 店家負擔，否則買家負擔。
        /// 退貨方式：有面交/自取方案 → 可門市退貨；有其他配送方案 → 可寄回。
        /// </summary>
        public static Dictionary<string, object?>? BuildReturnPolicy(
            bool noReturn, int? returnDays, string? returnPolicyUrl, IReadOnlyCollection<FreightDisplayDto> generalPlans)
        {
            if (noReturn)
            {
                return new Dictionary<string, object?>
                {
                    ["@type"] = "MerchantReturnPolicy",
                    ["applicableCountry"] = ShippingCountry,
                    ["returnPolicyCategory"] = "https://schema.org/MerchantReturnNotPermitted",
                    ["merchantReturnLink"] = returnPolicyUrl
                };
            }
            if (!returnDays.HasValue) return null;

            var methods = new List<string>();
            if (generalPlans.Any(p => p.LogisticsType != ShippingTypeEnum.面交_自取))
                methods.Add("https://schema.org/ReturnByMail");
            if (generalPlans.Any(p => p.LogisticsType == ShippingTypeEnum.面交_自取))
                methods.Add("https://schema.org/ReturnInStore");

            string? fees = null;
            if (generalPlans.Count > 0)
            {
                var allFree = generalPlans.All(p =>
                    p.FreightType == (int)FreightTypeEnum.免運費 ||
                    (p.FreightType == (int)FreightTypeEnum.單筆計算 && (p.Freight ?? 0) <= 0));
                fees = allFree
                    ? "https://schema.org/FreeReturn"
                    : "https://schema.org/ReturnFeesCustomerResponsibility";
            }

            return new Dictionary<string, object?>
            {
                ["@type"] = "MerchantReturnPolicy",
                ["applicableCountry"] = ShippingCountry,
                ["returnPolicyCategory"] = "https://schema.org/MerchantReturnFiniteReturnWindow",
                ["merchantReturnDays"] = returnDays.Value,
                ["returnMethod"] = methods.Count switch { 0 => null, 1 => (object)methods[0], _ => methods },
                ["returnFees"] = fees,
                ["merchantReturnLink"] = returnPolicyUrl
            };
        }
    }
}
