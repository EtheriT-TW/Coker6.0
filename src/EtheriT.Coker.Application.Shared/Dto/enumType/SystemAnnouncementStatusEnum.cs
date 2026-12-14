namespace EtheriT.Coker.Application.Shared.Dto.enumType
{
    /// <summary>
    /// 系統公告狀態：只有「發佈」會出現在客戶後台。
    /// 從 1 開始，避免 0（C# 預設值）被誤當成某個狀態。
    /// </summary>
    public enum SystemAnnouncementStatusEnum
    {
        草稿 = 1,
        發佈 = 2
    }
}
