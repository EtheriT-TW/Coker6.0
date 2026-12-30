using EtheriT.Coker.Application.Shared.Common;
using EtheriT.Coker.Application.Shared.Dto.enumType.Logistics;
using EtheriT.Coker.Application.Shared.Dto.Freight;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static void ProductOfferPolicy()
    {
        FreightDisplayDto Plan(ShippingTypeEnum logistics, FreightTypeEnum type, int? fee = null, int? lowCon = null,
            DiscountFreightType? discount = null, int? disFreight = null, FreightStatusTypeEnum status = FreightStatusTypeEnum.一般)
            => new() { Title = "檢測方案", LogisticsType = logistics, FreightType = (int)type, Freight = fee, Low_Con = lowCon,
                DiscountFreightType = (int?)discount, Dis_Freight = disFreight, FreightStatusType = (int)status,
                Describe = "", LogisticsSubType = "", CVSStoreID = "" };

        // 運費：滿額免運、滿額折抵、免運、依箱計費與特殊方案
        var home = Plan(ShippingTypeEnum.宅配_貨運, FreightTypeEnum.單筆計算, 150, 2500, DiscountFreightType.指定折抵後運費, 0);
        var minus = Plan(ShippingTypeEnum.Seven取貨, FreightTypeEnum.單筆計算, 80, 1000, DiscountFreightType.折抵固定運費金額, 30);
        Require(ProductOfferPolicyRules.ShippingRate(home, 2499) == 150 && ProductOfferPolicyRules.ShippingRate(home, 2500) == 0,
            "Free-over-threshold freight must charge below the threshold and be free at it.");
        Require(ProductOfferPolicyRules.ShippingRate(minus, 999) == 80 && ProductOfferPolicyRules.ShippingRate(minus, 1000) == 50,
            "Fixed-discount freight must subtract the discount once the threshold is reached.");
        Require(ProductOfferPolicyRules.ShippingRate(Plan(ShippingTypeEnum.郵寄掛號, FreightTypeEnum.免運費), 1) == 0 &&
            ProductOfferPolicyRules.ShippingRate(Plan(ShippingTypeEnum.宅配_貨運, FreightTypeEnum.依箱計費, 100), 1) == null,
            "Free plans cost 0; box-based plans cannot be priced for one item.");
        var general = ProductOfferPolicyRules.GeneralPlans(new[] { home, minus,
            Plan(ShippingTypeEnum.宅配_貨運, FreightTypeEnum.單筆計算, 999, status: FreightStatusTypeEnum.特殊) });
        Require(general.Count == 2, "Special (product-specific) plans must not be published for every product.");
        var special = Plan(ShippingTypeEnum.宅配_貨運, FreightTypeEnum.單筆計算, 200, status: FreightStatusTypeEnum.特殊);
        special.Id = 900; home.Id = 901;
        var all = new[] { home, minus, special };
        Require(ProductOfferPolicyRules.PlansForProduct(all, new long[] { 900 }).Single() == special &&
            ProductOfferPolicyRules.PlansForProduct(all, new long[] { 901 }).Count == 2 &&
            ProductOfferPolicyRules.PlansForProduct(all, null).Count == 2,
            "Products bound to special plans must only publish those plans; others use the general plans.");
        var details = ProductOfferPolicyRules.BuildShippingDetails(general, 500, "TWD");
        Require(details?.Count == 2, "Each distinct general-plan rate must become one OfferShippingDetails entry.");
        Require(ProductOfferPolicyRules.BuildShippingDetails(new List<FreightDisplayDto>(), 500, "TWD") == null,
            "Sites without freight plans must not output shipping details.");

        // 退貨政策
        Require(ProductOfferPolicyRules.ParseReturnDays("7") == 7 && ProductOfferPolicyRules.ParseReturnDays("") == null &&
            ProductOfferPolicyRules.ParseReturnDays("0") == null && ProductOfferPolicyRules.ParseReturnDays("abc") == null,
            "Only positive return days enable the return policy.");
        Require(ProductOfferPolicyRules.BuildReturnPolicy(false, null, null, general) == null,
            "An unconfigured site must not claim a return policy.");
        var paid = ProductOfferPolicyRules.BuildReturnPolicy(false, 7, "https://shop.example/note", general)!;
        Require((string?)paid["returnPolicyCategory"] == "https://schema.org/MerchantReturnFiniteReturnWindow" &&
            (int?)paid["merchantReturnDays"] == 7 &&
            (string?)paid["returnFees"] == "https://schema.org/ReturnFeesCustomerResponsibility" &&
            (string?)paid["returnMethod"] == "https://schema.org/ReturnByMail",
            "Charged freight means the buyer pays return shipping; delivery plans mean return by mail.");
        var free = ProductOfferPolicyRules.BuildReturnPolicy(false, 7, null, new List<FreightDisplayDto> {
            Plan(ShippingTypeEnum.面交_自取, FreightTypeEnum.免運費), Plan(ShippingTypeEnum.郵寄掛號, FreightTypeEnum.免運費) })!;
        Require((string?)free["returnFees"] == "https://schema.org/FreeReturn" && free["returnMethod"] is List<string> { Count: 2 },
            "All-free plans mean free returns; pickup plans add in-store returns.");
        var tags = ProductOfferPolicyRules.ParseTagIds(" 12, 34,,abc,-5,12 ");
        Require(tags.Count == 2 && ProductOfferPolicyRules.IsNoReturn(new long[] { 7, 34 }, tags) &&
            !ProductOfferPolicyRules.IsNoReturn(new long[] { 7 }, tags) &&
            !ProductOfferPolicyRules.IsNoReturn(new long[] { 34 }, Array.Empty<long>()),
            "No-return tags are stored as comma-separated tag IDs; invalid or duplicate IDs are ignored.");
        var notPermitted = ProductOfferPolicyRules.BuildReturnPolicy(true, null, null, general)!;
        Require((string?)notPermitted["returnPolicyCategory"] == "https://schema.org/MerchantReturnNotPermitted" &&
            !notPermitted.ContainsKey("merchantReturnDays"),
            "No-return products must publish MerchantReturnNotPermitted even when return days are not set.");
    }
}
