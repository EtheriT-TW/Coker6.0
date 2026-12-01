using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EtheriT.Coker.Application.Shared.Dto.Member
{
    public class MemberGetAllListDto
    {
        public long Id { get; set; }
        public Guid UUID { get; set; }
        public string Name { get; set; }
        public string? CellPhone { get; set; }
        public string? TelPhone { get; set; }
        public string? Address { get; set; }
        public string Email { get; set; }
        public int Bonus { get; set; }
        public decimal? Total { get; set; }
        public int PurchaseCount { get; set; }
        public DateTime? LastPurchaseDate { get; set; }
        public int Status { get; set; }
        public long? Level { get; set; }
        public long? RoleId { get; set; }
        public DateTime CreationTime { get; set; }

    }
}
