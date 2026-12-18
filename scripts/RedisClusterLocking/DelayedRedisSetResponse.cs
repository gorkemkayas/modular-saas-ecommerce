using System.Reflection;
using StackExchange.Redis;

internal sealed class DelayedRedisSetResponse
{
    private readonly TaskCompletionSource<bool> _writeResult = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _deliverResponse = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _setCalls;

    internal DelayedRedisSetResponse(IDatabase database)
    {
        var wrappedDatabase = CreateProxy<IDatabase>((method, args) =>
        {
            if (method.Name != nameof(IDatabaseAsync.StringSetAsync))
                return method.Invoke(database, args);

            Interlocked.Increment(ref _setCalls);
            return DelayAsync((Task<bool>)method.Invoke(database, args)!);
        });

        Connection = CreateProxy<IConnectionMultiplexer>((method, _) =>
            method.Name == nameof(IConnectionMultiplexer.GetDatabase)
                ? wrappedDatabase
                : throw new NotSupportedException(method.Name));
    }

    internal IConnectionMultiplexer Connection { get; }
    internal Task<bool> WriteResult => _writeResult.Task;
    internal int SetCalls => Volatile.Read(ref _setCalls);
    internal void Deliver() => _deliverResponse.TrySetResult();

    private async Task<bool> DelayAsync(Task<bool> write)
    {
        try
        {
            var result = await write;
            _writeResult.TrySetResult(result);
            await _deliverResponse.Task;
            return result;
        }
        catch (Exception exception)
        {
            _writeResult.TrySetException(exception);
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
