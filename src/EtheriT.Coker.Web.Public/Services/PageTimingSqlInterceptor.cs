using EtheriT.Coker.Application.Shared.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data.Common;

namespace EtheriT.Coker.Web.Public.Services;

// EF already measures command duration. Never record SQL text or parameter values.
public sealed class PageTimingSqlInterceptor(IHttpContextAccessor contexts) : DbCommandInterceptor
{
    public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    {
        PageRequestTiming.Record(contexts.HttpContext, "sql-read", eventData.Duration.TotalMilliseconds);
        return result;
    }
    public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
        DbDataReader result, CancellationToken cancellationToken = default)
        => new(ReaderExecuted(command, eventData, result));
    public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
    {
        PageRequestTiming.Record(contexts.HttpContext, "sql-scalar", eventData.Duration.TotalMilliseconds);
        return result;
    }
    public override ValueTask<object?> ScalarExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
        object? result, CancellationToken cancellationToken = default)
        => new(ScalarExecuted(command, eventData, result));
    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        PageRequestTiming.Record(contexts.HttpContext, "sql-write", eventData.Duration.TotalMilliseconds);
        return result;
    }
    public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
        int result, CancellationToken cancellationToken = default)
        => new(NonQueryExecuted(command, eventData, result));
    public override void CommandFailed(DbCommand command, CommandErrorEventData eventData)
        => PageRequestTiming.Record(contexts.HttpContext, "sql-failed", eventData.Duration.TotalMilliseconds);
    public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        CommandFailed(command, eventData);
        return Task.CompletedTask;
    }
}
