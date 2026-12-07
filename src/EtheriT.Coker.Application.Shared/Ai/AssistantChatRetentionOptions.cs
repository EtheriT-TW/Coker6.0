namespace EtheriT.Coker.Application.Shared.Ai;

public sealed class AssistantChatRetentionOptions
{
    public int ConversationDays { get; set; } = 90;
    public int ExecutionDays { get; set; } = 30;
    public int BatchSize { get; set; } = 25;
    public int MaxBatches { get; set; } = 20;
}
