namespace EtheriT.Coker.Application.Configuration
{
    public sealed class DatabaseRetentionOptions
    {
        public int AuditLogRetentionDays { get; set; } = 365;
        // 超過保留天數時，每一頁的畫布歷程仍保留最後幾筆。
        public int CanvasHistoryKeepPerPage { get; set; } = 5;
        public int AuditLogBatchSize { get; set; } = 500;
        public int AuditLogMaxRowsPerRun { get; set; } = 10_000;
        public int TokenBatchSize { get; set; } = 1_000;
        public int TokenMaxRowsPerRun { get; set; } = 20_000;
        public int OrphanCartMaxRowsPerRun { get; set; } = 5_000;
        public int RemoteRetentionDays { get; set; } = 90;
        public int RemoteBatchSize { get; set; } = 100;
        public int RemoteMaxRowsPerRun { get; set; } = 20_000;
        public int RemoteMaxRunSeconds { get; set; } = 45;
        public int HangfireFailedJobRetentionDays { get; set; } = 180;
        public int CommandTimeoutSeconds { get; set; } = 120;
    }
}
