namespace EtheriT.Coker.Application.Shared.Dto.enumType
{
    public enum ImportLogLevelEnum
    {
        // 一般紀錄（開始、結果），不是異常
        Info = 0,
        // 有匯入，但不完整
        Warning = 1,
        // 某一項沒匯入
        Error = 2,
        // 整批中斷
        Fatal = 3
    }
}
