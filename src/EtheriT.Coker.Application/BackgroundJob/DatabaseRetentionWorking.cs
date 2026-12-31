using System.Data;
using EtheriT.Coker.Application.Configuration;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EtheriT.Coker.Application.BackgroundJob
{
    public sealed class DatabaseRetentionWorking
    {
        private readonly CokerDbContext db;
        private readonly DatabaseRetentionOptions options;
        private readonly ILogger<DatabaseRetentionWorking> logger;

        public DatabaseRetentionWorking(
            CokerDbContext db,
            IOptions<DatabaseRetentionOptions> options,
            ILogger<DatabaseRetentionWorking> logger)
        {
            this.db = db;
            this.options = options.Value;
            this.logger = logger;
        }

        [AutomaticRetry(Attempts = 1)]
        [DisableConcurrentExecution(3600)]
        public async Task CleanupAuditLogs()
        {
            var retentionDays = Math.Max(1, options.AuditLogRetentionDays);
            var batchSize = Math.Clamp(options.AuditLogBatchSize, 1, 2_000);
            var maxRows = Math.Max(batchSize, options.AuditLogMaxRowsPerRun);
            var cutoff = DateTime.Now.AddDays(-retentionDays);
            var totalDeleted = 0;
            // 讀取失敗會中斷這次清除，避免刪掉該保留的畫布歷程。
            var keepIds = await GetCanvasHistoryToKeepAsync(cutoff);

            while (totalDeleted < maxRows)
            {
                var currentBatchSize = Math.Min(batchSize, maxRows - totalDeleted);
                var deleted = await ExecuteScalarAsync(
                    """
                    SET NOCOUNT ON;

                    DECLARE @Keep TABLE ([Id] bigint NOT NULL PRIMARY KEY);
                    INSERT INTO @Keep ([Id])
                    SELECT [Id] FROM OPENJSON(@KeepIds) WITH ([Id] bigint '$.Id');

                    DELETE TOP (@BatchSize) [log]
                    FROM [dbo].[AuditLogs] AS [log] WITH (ROWLOCK, READPAST)
                    WHERE [log].[ExecutionTime] < @Cutoff
                      AND NOT EXISTS (SELECT 1 FROM @Keep AS [keep] WHERE [keep].[Id] = [log].[Id]);

                    SELECT @@ROWCOUNT;
                    """,
                    ("@BatchSize", currentBatchSize),
                    ("@Cutoff", cutoff),
                    ("@KeepIds", keepIds));

                totalDeleted += deleted;
                if (deleted < currentBatchSize)
                    break;
            }

            logger.LogInformation(
                "AuditLogs retention cleanup completed. RetentionDays={RetentionDays}, Cutoff={Cutoff}, DeletedRows={DeletedRows}",
                retentionDays,
                cutoff,
                totalDeleted);
        }

        // 每一頁最後幾筆成功的畫布儲存或發布，以 JSON 回傳其中已超過保留期限的紀錄。
        // 服務與方法名稱對應 AuditLogAppService.GetCanvasAuditLogSource；頁面 Id 固定在 Parameters 最前面。
        private async Task<string> GetCanvasHistoryToKeepAsync(DateTime cutoff)
        {
            var keep = Math.Max(0, options.CanvasHistoryKeepPerPage);
            if (keep == 0) return "[]";

            var result = await ExecuteScalarObjectAsync(
                """
                SET NOCOUNT ON;

                DECLARE @Result nvarchar(max);

                WITH [Canvas] AS
                (
                    SELECT
                        [log].[Id], [log].[ExecutionTime], [log].[FK_WebsiteId], [log].[ServiceName],
                        -- 補上空白與逗號，內容過短時 SUBSTRING 的長度也不會是負數。
                        LEFT([log].[Parameters], 40) + N'       ,' AS [Head]
                    FROM [dbo].[AuditLogs] AS [log]
                    WHERE [log].[ServiceName] IN
                          (N'Product', N'Article', N'WebMenu', N'Advertise', N'TechnicalCertificate', N'ObjectType', N'Template')
                      AND [log].[MethodName] IN
                          (N'SaveConten', N'ImportConten', N'saveConten', N'importConten', N'saveDefaultFooter', N'importDefaultFooter')
                      AND LEFT([log].[Parameters], 6) = N'{"Id":'
                      AND JSON_VALUE
                          (
                              CASE WHEN ISJSON([log].[ReturnValue]) = 1 THEN [log].[ReturnValue] END,
                              '$.Success'
                          ) = N'true'
                ),
                [Page] AS
                (
                    SELECT
                        [Id], [ExecutionTime], [FK_WebsiteId], [ServiceName],
                        TRY_CONVERT(bigint, SUBSTRING([Head], 7, CHARINDEX(N',', [Head], 7) - 7)) AS [PageId]
                    FROM [Canvas]
                ),
                [Ranked] AS
                (
                    SELECT
                        [Id], [ExecutionTime],
                        ROW_NUMBER() OVER
                        (
                            PARTITION BY [FK_WebsiteId], [ServiceName], [PageId]
                            ORDER BY [ExecutionTime] DESC, [Id] DESC
                        ) AS [RowNumber]
                    FROM [Page]
                    WHERE [PageId] IS NOT NULL
                )
                SELECT @Result =
                (
                    SELECT [Id]
                    FROM [Ranked]
                    WHERE [RowNumber] <= @Keep AND [ExecutionTime] < @Cutoff
                    FOR JSON PATH
                );

                SELECT @Result;
                """,
                ("@Keep", keep),
                ("@Cutoff", cutoff));
            return result as string ?? "[]";
        }

        [AutomaticRetry(Attempts = 1)]
        [DisableConcurrentExecution(3600)]
        public async Task CleanupExpiredTokens()
        {
            var batchSize = Math.Clamp(options.TokenBatchSize, 1, 5_000);
            var maxRows = Math.Max(batchSize, options.TokenMaxRowsPerRun);
            var totalDeleted = 0;

            while (totalDeleted < maxRows)
            {
                var currentBatchSize = Math.Min(batchSize, maxRows - totalDeleted);
                var deleted = await ExecuteScalarAsync(
                    """
                    SET NOCOUNT ON;
                    SET XACT_ABORT ON;

                    DECLARE @ExpiredTokens TABLE
                    (
                        [Id] uniqueidentifier NOT NULL PRIMARY KEY
                    );

                    DECLARE @CartsToDelete TABLE
                    (
                        [Id] bigint NOT NULL PRIMARY KEY
                    );

                    BEGIN TRANSACTION;

                    INSERT INTO @ExpiredTokens ([Id])
                    SELECT TOP (@BatchSize) [id]
                    FROM [dbo].[Tokens] WITH (UPDLOCK, READPAST, ROWLOCK)
                    WHERE [EndTime] IS NOT NULL
                      AND [EndTime] < @Now
                    ORDER BY [EndTime], [id];

                    DECLARE @TokenCount int = @@ROWCOUNT;

                    INSERT INTO @CartsToDelete ([Id])
                    SELECT DISTINCT [cart].[Id]
                    FROM [dbo].[ShoppingCarts] AS [cart] WITH (UPDLOCK, READPAST, ROWLOCK)
                    INNER JOIN @ExpiredTokens AS [expired]
                        ON [cart].[FK_Tid] = [expired].[Id]
                    WHERE [cart].[IsOrder] = CAST(0 AS bit)
                      AND NOT EXISTS
                      (
                          SELECT 1
                          FROM [dbo].[FrontUsers] AS [member]
                          WHERE [member].[UUID] = [cart].[UUID]
                             OR
                             (
                                 [cart].[FK_Uid] IS NOT NULL
                                 AND [cart].[FK_Uid] > 0
                                 AND [member].[FK_User] = [cart].[FK_Uid]
                             )
                      )
                      AND NOT EXISTS
                      (
                          SELECT 1
                          FROM [dbo].[MappingOldNewUUID] AS [mapping]
                          INNER JOIN [dbo].[FrontUsers] AS [member]
                              ON [member].[UUID] = [mapping].[UserUUID]
                          WHERE [mapping].[TempUUID] = [cart].[UUID]
                      );

                    DELETE [map]
                    FROM [dbo].[TokenMapShoppingCarts] AS [map]
                    INNER JOIN @ExpiredTokens AS [expired]
                        ON [map].[UUID] = [expired].[Id];

                    DELETE [map]
                    FROM [dbo].[TokenMapShoppingCarts] AS [map]
                    INNER JOIN @CartsToDelete AS [cart]
                        ON [map].[FK_Tid] = [cart].[Id];

                    DELETE [cart]
                    FROM [dbo].[ShoppingCarts] AS [cart]
                    INNER JOIN @CartsToDelete AS [target]
                        ON [cart].[Id] = [target].[Id];

                    DELETE [token]
                    FROM [dbo].[Tokens] AS [token]
                    INNER JOIN @ExpiredTokens AS [expired]
                        ON [token].[id] = [expired].[Id];

                    COMMIT TRANSACTION;

                    SELECT @TokenCount;
                    """,
                    ("@BatchSize", currentBatchSize),
                    ("@Now", DateTime.Now));

                totalDeleted += deleted;
                if (deleted < currentBatchSize)
                    break;
            }

            var orphanCartMaxRows = Math.Max(batchSize, options.OrphanCartMaxRowsPerRun);
            var totalDeletedOrphanCarts = 0;

            while (totalDeletedOrphanCarts < orphanCartMaxRows)
            {
                var currentBatchSize = Math.Min(
                    batchSize,
                    orphanCartMaxRows - totalDeletedOrphanCarts);
                var deleted = await ExecuteScalarAsync(
                    """
                    SET NOCOUNT ON;
                    SET XACT_ABORT ON;

                    DECLARE @OrphanCarts TABLE
                    (
                        [Id] bigint NOT NULL PRIMARY KEY
                    );

                    BEGIN TRANSACTION;

                    INSERT INTO @OrphanCarts ([Id])
                    SELECT TOP (@BatchSize) [cart].[Id]
                    FROM [dbo].[ShoppingCarts] AS [cart] WITH (UPDLOCK, READPAST, ROWLOCK)
                    LEFT JOIN [dbo].[Tokens] AS [token]
                        ON [token].[id] = [cart].[FK_Tid]
                    WHERE [cart].[IsOrder] = CAST(0 AS bit)
                      AND [token].[id] IS NULL
                      AND NOT EXISTS
                      (
                          SELECT 1
                          FROM [dbo].[FrontUsers] AS [member]
                          WHERE [member].[UUID] = [cart].[UUID]
                             OR
                             (
                                 [cart].[FK_Uid] IS NOT NULL
                                 AND [cart].[FK_Uid] > 0
                                 AND [member].[FK_User] = [cart].[FK_Uid]
                             )
                      )
                      AND NOT EXISTS
                      (
                          SELECT 1
                          FROM [dbo].[MappingOldNewUUID] AS [mapping]
                          INNER JOIN [dbo].[FrontUsers] AS [member]
                              ON [member].[UUID] = [mapping].[UserUUID]
                          WHERE [mapping].[TempUUID] = [cart].[UUID]
                      )
                    ORDER BY [cart].[Id];

                    DECLARE @CartCount int = @@ROWCOUNT;

                    DELETE [map]
                    FROM [dbo].[TokenMapShoppingCarts] AS [map]
                    INNER JOIN @OrphanCarts AS [cart]
                        ON [map].[FK_Tid] = [cart].[Id];

                    DELETE [cart]
                    FROM [dbo].[ShoppingCarts] AS [cart]
                    INNER JOIN @OrphanCarts AS [target]
                        ON [cart].[Id] = [target].[Id];

                    COMMIT TRANSACTION;

                    SELECT @CartCount;
                    """,
                    ("@BatchSize", currentBatchSize));

                totalDeletedOrphanCarts += deleted;
                if (deleted < currentBatchSize)
                    break;
            }

            logger.LogInformation(
                "Expired token cleanup completed. DeletedTokens={DeletedTokens}, DeletedOrphanCarts={DeletedOrphanCarts}",
                totalDeleted,
                totalDeletedOrphanCarts);
        }

        [AutomaticRetry(Attempts = 1)]
        [DisableConcurrentExecution(3600)]
        public Task CleanupExpiredHangfireFailedJobs()
        {
            var retentionDays = Math.Max(1, options.HangfireFailedJobRetentionDays);
            var cutoffUtc = DateTime.UtcNow.AddDays(-retentionDays);
            var monitoringApi = JobStorage.Current.GetMonitoringApi();
            const int pageSize = 1_000;
            var offset = 0;
            var deletedCount = 0;

            while (true)
            {
                var failedJobs = monitoringApi.FailedJobs(offset, pageSize);
                if (failedJobs.Count == 0)
                    break;

                var deletedFromPage = 0;
                foreach (var failedJob in failedJobs)
                {
                    var failedAt = failedJob.Value.FailedAt;
                    if (!failedAt.HasValue
                        || failedAt.Value.ToUniversalTime() > cutoffUtc
                        || !Hangfire.BackgroundJob.Delete(failedJob.Key))
                        continue;

                    deletedFromPage++;
                    deletedCount++;
                }

                if (failedJobs.Count < pageSize)
                    break;

                // 已轉為 Deleted 的工作會從 Failed 清單移除，偏移量只計算仍留在清單的資料。
                offset += failedJobs.Count - deletedFromPage;
            }

            logger.LogInformation(
                "Hangfire failed-job retention cleanup completed. RetentionDays={RetentionDays}, CutoffUtc={CutoffUtc}, DeletedJobs={DeletedJobs}",
                retentionDays,
                cutoffUtc,
                deletedCount);

            return Task.CompletedTask;
        }

        private async Task<int> ExecuteScalarAsync(
            string commandText,
            params (string Name, object Value)[] parameters)
        {
            var result = await ExecuteScalarObjectAsync(commandText, parameters);
            return result == null || result == DBNull.Value
                ? 0
                : Convert.ToInt32(result);
        }

        private async Task<object?> ExecuteScalarObjectAsync(
            string commandText,
            params (string Name, object Value)[] parameters)
        {
            var connection = db.Database.GetDbConnection();
            var shouldClose = connection.State != ConnectionState.Open;

            if (shouldClose)
                await connection.OpenAsync();

            try
            {
                await using var command = connection.CreateCommand();
                command.CommandText = commandText;
                command.CommandTimeout = Math.Clamp(options.CommandTimeoutSeconds, 30, 1_800);

                foreach (var (name, value) in parameters)
                {
                    var parameter = command.CreateParameter();
                    parameter.ParameterName = name;
                    parameter.Value = value;
                    command.Parameters.Add(parameter);
                }

                return await command.ExecuteScalarAsync();
            }
            finally
            {
                if (shouldClose)
                    await connection.CloseAsync();
            }
        }
    }
}
