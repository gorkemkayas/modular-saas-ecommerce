using System.Reflection;
using StackExchange.Redis;

internal sealed class DelayedRedisResponse<TResult>
{
    private readonly TaskCompletionSource<TResult> _commandResult = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _deliverResponse = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _commandCalls;

    internal DelayedRedisResponse(IDatabase database, string command)
    {
        var wrappedDatabase = CreateProxy<IDatabase>((method, args) =>
        {
            var result = method.Invoke(database, args);
            if (method.Name != command || result is not Task<TResult> response)
                return result;

            return Interlocked.Increment(ref _commandCalls) == 1 ? DelayAsync(response) : response;
        });

        Connection = CreateProxy<IConnectionMultiplexer>((method, _) =>
            method.Name == nameof(IConnectionMultiplexer.GetDatabase)
                ? wrappedDatabase
                : throw new NotSupportedException(method.Name));
    }

    internal IConnectionMultiplexer Connection { get; }
    internal Task<TResult> CommandResult => _commandResult.Task;
    internal int CommandCalls => Volatile.Read(ref _commandCalls);
    internal void Deliver() => _deliverResponse.TrySetResult();

    private async Task<TResult> DelayAsync(Task<TResult> response)
    {
        try
        {
            var result = await response;
            _commandResult.TrySetResult(result);
            await _deliverResponse.Task;
            return result;
        }
        catch (Exception exception)
        {
            _commandResult.TrySetException(exception);
            throw;
        }
    }

    private static T CreateProxy<T>(Func<MethodInfo, object?[]?, object?> forward) where T : class
    {
        var proxy = DispatchProxy.Create<T, RedisMethodProxy>();
        ((RedisMethodProxy)(object)proxy).Forward = forward;
        return proxy;
    }
}

public class RedisMethodProxy : DispatchProxy
{
    internal Func<MethodInfo, object?[]?, object?> Forward { get; set; } = null!;

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        Forward(targetMethod ?? throw new InvalidOperationException("Missing Redis method."), args);
}
