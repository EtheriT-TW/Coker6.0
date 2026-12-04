using EtheriT.Coker.Web.MVC.Startup;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task RecurringJobInitializationRegression(CancellationToken token)
    {
        using var started = new CancellationTokenSource();
        var attempts = 0;
        var log = new InitializationFixtureLog();
        var pending = RecurringJobInitializationService.InitializeWithRetryAsync(
            started.Token, () => attempts++,
            (_, _) => throw new InvalidOperationException("Successful initialization must not wait for retry."),
            log, token);
        Require(attempts == 0 && !pending.IsCompleted, "Registration ran before application startup.");
        started.Cancel();
        await pending.WaitAsync(TimeSpan.FromSeconds(2), token);
        Require(attempts == 1 && log.Levels.SequenceEqual(new[] { LogLevel.Information }),
            "Successful registration must run once and stop.");

        attempts = 0;
        log = new InitializationFixtureLog();
        var delays = new List<TimeSpan>();
        await RecurringJobInitializationService.InitializeWithRetryAsync(
            started.Token,
            () =>
            {
                attempts++;
                if (attempts < 5)
                    throw new InvalidOperationException("Simulated unavailable registration dependency.");
            },
            (delay, _) => { delays.Add(delay); return Task.CompletedTask; },
            log, token);
        Require(attempts == 5 && delays.SequenceEqual(new[]
            {
                TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30),
                TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(5)
            }), "Registration did not recover after the bounded retry batch and delayed retry.");
        Require(log.Levels.SequenceEqual(new[]
            { LogLevel.Warning, LogLevel.Warning, LogLevel.Error, LogLevel.Warning, LogLevel.Information }),
            "Registration failure, delayed recovery and success must be logged.");

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        attempts = 0;
        var waits = 0;
        await RecurringJobInitializationService.InitializeWithRetryAsync(
            started.Token,
            () => { attempts++; throw new InvalidOperationException("Persistent fixture failure."); },
            (_, cancellation) =>
            {
                waits++;
                if (waits != 3)
                    return Task.CompletedTask;
                stop.Cancel();
                return Task.FromCanceled(cancellation);
            },
            new InitializationFixtureLog(), stop.Token);
        Require(attempts == 3 && waits == 3,
            "Shutdown during the delayed retry must stop registration without propagating cancellation.");

        using var notStarted = new CancellationTokenSource();
        using var stopBeforeStartup = CancellationTokenSource.CreateLinkedTokenSource(token);
        attempts = 0;
        pending = RecurringJobInitializationService.InitializeWithRetryAsync(
            notStarted.Token, () => attempts++, (_, _) => Task.CompletedTask,
            new InitializationFixtureLog(), stopBeforeStartup.Token);
        stopBeforeStartup.Cancel();
        await pending.WaitAsync(TimeSpan.FromSeconds(2), token);
        Require(attempts == 0, "Shutdown before startup must not register jobs.");
    }

    private sealed class InitializationFixtureLog : ILogger
    {
        public List<LogLevel> Levels { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter) => Levels.Add(logLevel);
    }
}
