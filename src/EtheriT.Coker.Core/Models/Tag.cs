using EtheriT.Coker.Core.Entity;
using System.ComponentModel.DataAnnotations;

namespace EtheriT.Coker.Core.Models
{
	public class Tag : FullAuditedEntity
    {
        public long FK_WebsiteId { get; set; }
        [StringLength(50)] public string Title { get; set; }
        public bool IsTemporary { get; set; }
        // 商品標籤的獨特性；尚未計算時使用中性權重。
        public double ProductIdfWeight { get; set; } = 1d;
        public DateTime? ProductIdfUpdatedAtUtc { get; set; }
        // 此標籤代表商品品牌（每站在標籤設定自行勾選，程式不依名稱或 Id 判斷）。
        public bool IsBrand { get; set; }
        // 品牌正式名稱（例如標籤「MOTUL 魔特機油」→「MOTUL」）；空白時使用標籤名稱。
        [StringLength(100)] public string? BrandName { get; set; }
        public List<Tag_Associate>? Tag_Associates { get; set; }
        public List<Tag_TagGroup>? Tag_TagGroups { get; set; }
        public List<UserTagStatistic>? UserTagStatistics { get; set; }
        public Website? Website { get; set; }
    }
}
