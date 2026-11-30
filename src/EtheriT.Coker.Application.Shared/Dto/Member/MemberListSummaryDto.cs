namespace EtheriT.Coker.Application.Shared.Dto.Member
{
    public sealed class MemberListSummaryDto
    {
        public int Total { get; init; }
        public int NewThisMonth { get; init; }
        public int NewLastMonth { get; init; }
        public int WithPurchases { get; init; }
        public int Inactive { get; init; }
        public int Suspended { get; init; }
    }
}
