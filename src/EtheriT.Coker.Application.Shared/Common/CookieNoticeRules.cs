using System;
using System.Collections.Generic;
using System.Linq;

namespace EtheriT.Coker.Application.Shared.Common
{
    /// <summary>前台 Cookie 提醒的顯示規則；沒有設定值時視為自動。</summary>
    public static class CookieNoticeRules
    {
        public const string SettingKey = "CookieNotice";
        public const long SettingGroupId = 11;

        /// <remarks>可購物的網站必須先同意才能加入購物車，因此不受「不顯示」影響。</remarks>
        public static bool ShouldShow(IEnumerable<string>? values, bool hasMember, bool hasShopping, bool hasTracking)
        {
            if (hasShopping) return true;
            return values?.FirstOrDefault()?.Trim() switch
            {
                "Always" => true,
                "Never" => false,
                _ => hasMember || hasTracking
            };
        }
    }
}
