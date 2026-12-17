using EtheriT.Coker.Application.Shared.Dto.Directory;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.enumType.Order;
using EtheriT.Coker.Application.Shared.Dto.enumType.Product;
using EtheriT.Coker.Application.Shared.Dto.Product;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Application.Product
{
    public partial class ProductAppService
    {
        // 點擊紀錄只看這段期間內的資料，也避免整張 Prod_Logs 被掃描
        private const int CartRecommendClickDays = 90;
        // 「前兩期」＝最近兩筆訂單
        private const int CartRecommendRecentOrderCount = 2;
        // 只有這些狀態的訂單算「買過」；已取消、付款失敗、待付款、待確認不算
        private static readonly OrderStatusEnum[] CartRecommendPurchasedStates =
        {
            OrderStatusEnum.已付款, OrderStatusEnum.已出貨, OrderStatusEnum.已完成
        };

        /// <summary>
        /// 購物車推薦商品。依優先序填滿 count 個，不設各來源上限：
        /// 1. 點擊過、目前不在購物車、也沒買過的商品（近 90 天，最近點的優先）
        /// 2. 最近兩筆訂單買過的商品（較新的訂單優先）
        /// 3. 使用者在意標籤相關的商品（標籤權重加總高的優先）
        /// 不分是否登入，一律以目前 Token 的 UUID（含已對應的訪客 UUID）判斷。
        /// </summary>
        public async Task<CartRecommendationsDto> GetCartRecommendations(int count = 10)
        {
            count = Math.Clamp(count, 1, 50);
            var result = new CartRecommendationsDto();

            var siteId = loginUserData.GetFrontWebsiteId();
            if (siteId <= 0) return result;
            var site = await db.Websites.AsNoTracking()
                .Where(w => w.Id == siteId && !w.IsDeleted)
                .Select(w => new { w.Id, w.OrgName })
                .FirstOrDefaultAsync();
            if (site == null) return result;

            var (currentUuid, userUuids) = await GetRecommendationUserUuids();
            if (currentUuid == Guid.Empty) return result;

            var now = DateTime.Now;
            var candidates = CartRecommendCandidates(siteId, now);

            // 排除名單：目前購物車（與購物車頁 GetAll 相同，只看目前 Token 的 UUID）
            var cartProductIds = db.ShoppingCarts.AsNoTracking()
                .Where(c => c.UUID == currentUuid && !c.IsOrder && !c.IsDeleted)
                .Select(c => c.Prod_Stock.FK_Pid);

            // 有效訂單內的一般商品明細（不含加購品、滿額贈品）
            var purchasedLines = from o in db.Order_Headers.AsNoTracking()
                                 join d in db.Order_Details.AsNoTracking() on o.Id equals d.FK_OId
                                 join c in db.ShoppingCarts.AsNoTracking() on d.FK_SCId equals c.Id
                                 where o.FK_WebsiteId == siteId && !o.IsDeleted && !d.IsDeleted
                                     && userUuids.Contains(o.FK_UUID)
                                     && CartRecommendPurchasedStates.Contains(o.State)
                                     && !c.IsAdditional && c.FK_MarketingRewardItemId == null
                                 select new { OrderId = o.Id, OrderTime = o.CreationTime, ProductId = c.Prod_Stock.FK_Pid };

            var picked = new List<(long Id, CartRecommendationSourceEnum Source)>();

            // 1. 點擊過、不在購物車、沒買過的商品（買過的交給第 2 步）
            var since = now.AddDays(-CartRecommendClickDays);
            var purchasedProductIds = purchasedLines.Select(l => l.ProductId);
            var clickedIds = await db.Prod_Logs.AsNoTracking()
                .Where(l => userUuids.Contains(l.UUID) && l.Action == LogActionEnum.點擊 && l.CreationTime >= since)
                .GroupBy(l => l.FK_Pid)
                .Select(g => new { ProductId = g.Key, LastClick = g.Max(l => l.CreationTime) })
                .Where(x => candidates.Any(p => p.Id == x.ProductId)
                    && !cartProductIds.Contains(x.ProductId)
                    && !purchasedProductIds.Contains(x.ProductId))
                .OrderByDescending(x => x.LastClick).ThenBy(x => x.ProductId)
                .Take(count)
                .Select(x => x.ProductId)
                .ToListAsync();
            AddCartRecommendPicks(picked, clickedIds, CartRecommendationSourceEnum.點擊未加購, count);

            // 2. 最近兩筆訂單的商品
            if (picked.Count < count)
            {
                var recentOrderIds = await purchasedLines
                    .Select(l => new { l.OrderId, l.OrderTime }).Distinct()
                    .OrderByDescending(o => o.OrderTime).ThenByDescending(o => o.OrderId)
                    .Take(CartRecommendRecentOrderCount)
                    .Select(o => o.OrderId)
                    .ToListAsync();
                if (recentOrderIds.Count > 0)
                {
                    var excluded = picked.Select(p => p.Id).ToList();
                    var orderedIds = await purchasedLines
                        .Where(l => recentOrderIds.Contains(l.OrderId))
                        .GroupBy(l => l.ProductId)
                        .Select(g => new { ProductId = g.Key, LastOrder = g.Max(l => l.OrderTime) })
                        .Where(x => candidates.Any(p => p.Id == x.ProductId)
                            && !cartProductIds.Contains(x.ProductId)
                            && !excluded.Contains(x.ProductId))
                        .OrderByDescending(x => x.LastOrder).ThenBy(x => x.ProductId)
                        .Take(count)
                        .Select(x => x.ProductId)
                        .ToListAsync();
                    AddCartRecommendPicks(picked, orderedIds, CartRecommendationSourceEnum.近兩筆訂單, count);
                }
            }

            // 3. 在意標籤相關的商品
            if (picked.Count < count)
            {
                var excluded = picked.Select(p => p.Id).ToList();
                var tags = db.Tags.AsNoTracking().Where(t => !t.IsDeleted && !t.IsTemporary && t.FK_WebsiteId == siteId);
                var interests = from stat in db.UserTagStatistics.AsNoTracking()
                                join t in tags on stat.FK_TagId equals t.Id
                                where userUuids.Contains(stat.UUID) && stat.Weight > 0
                                group stat by stat.FK_TagId into g
                                select new { TagId = g.Key, Weight = g.Sum(s => s.Weight) };
                var tagIds = await (from b in db.Tag_Associates.AsNoTracking()
                                    join i in interests on b.FK_TId equals i.TagId
                                    where !b.IsDeleted && b.Type == TagAssociateTypeEnum.商品
                                    select new { ProductId = b.FK_AId, TagId = b.FK_TId, i.Weight })
                    .Distinct()
                    .GroupBy(x => x.ProductId)
                    .Select(g => new { ProductId = g.Key, Score = g.Sum(x => x.Weight) })
                    .Where(x => candidates.Any(p => p.Id == x.ProductId)
                        && !cartProductIds.Contains(x.ProductId)
                        && !excluded.Contains(x.ProductId))
                    .OrderByDescending(x => x.Score).ThenBy(x => x.ProductId)
                    .Take(count)
                    .Select(x => x.ProductId)
                    .ToListAsync();
                AddCartRecommendPicks(picked, tagIds, CartRecommendationSourceEnum.在意標籤, count);
            }

            if (picked.Count == 0) return result;

            // 圖片與價格（含會員價、時價、紅利）沿用目錄卡片的取法
            var cards = await GetDirectoryReleInfo(new DirectoryReleInfoInputDto
            {
                Ids = picked.Select(p => p.Id).ToList(),
                SiteId = siteId
            }) ?? new List<DirectoryReleInfoDto>();
            var cardMap = cards.ToDictionary(c => c.Id);

            // 以優先序為主；查不到卡片資料的商品直接拿掉
            var orgName = Uri.EscapeDataString(string.IsNullOrWhiteSpace(site.OrgName) ? "Page" : site.OrgName);
            result.Items = picked
                .Where(p => cardMap.ContainsKey(p.Id))
                .Select(p => new CartRecommendationItemDto
                {
                    Id = p.Id,
                    Title = cardMap[p.Id].Title ?? "",
                    Link = $"/{orgName}/search/product/{p.Id}",
                    Source = p.Source,
                    Product = cardMap[p.Id]
                }).ToList();
            return result;
        }

        /// <summary>
        /// 可被推薦的商品：本站、上架中、在販售期間、不是售完或停產，且至少有一個可見的非時價規格。
        /// </summary>
        private IQueryable<EtheriT.Coker.Core.Models.Prod> CartRecommendCandidates(long siteId, DateTime now)
        {
            var displayStocks = db.Prod_Stocks.AsNoTracking()
                .Where(s => !s.IsDeleted && s.Visible && !s.IsTimePrice);
            return db.Prods.AsNoTracking().Where(p => p.FK_WebsiteId == siteId
                && !p.IsDeleted && p.Visible && !p.RemovedFromShelves
                && (p.permanent || (p.StartTime <= now && p.EndTime > now))
                && p.Status != ProdStatusEnum.售完 && p.Status != ProdStatusEnum.停產
                && displayStocks.Any(s => s.FK_Pid == p.Id));
        }

        private static void AddCartRecommendPicks(
            List<(long Id, CartRecommendationSourceEnum Source)> picked,
            IEnumerable<long> ids,
            CartRecommendationSourceEnum source,
            int count)
        {
            foreach (var id in ids)
            {
                if (picked.Count >= count) return;
                if (picked.Any(p => p.Id == id)) continue;
                picked.Add((id, source));
            }
        }
    }
}
