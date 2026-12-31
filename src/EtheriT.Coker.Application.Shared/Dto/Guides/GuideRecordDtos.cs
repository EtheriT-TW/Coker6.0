namespace EtheriT.Coker.Application.Shared.Dto.Guides;

public sealed class GuideRecordStateDto
{
    public bool ShouldAsk { get; set; }
}

public sealed class GuideRecordSaveDto
{
    public string Key { get; set; } = "";
    // Learned 學過、Later 24 小時後再問、Never 不再詢問。
    public string Status { get; set; } = "";
}
