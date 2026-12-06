using Microsoft.Extensions.Caching.Memory;

namespace Andhrimnir.Server;

internal sealed class LoginAttempts(IMemoryCache cache, TimeProvider clock)
{
    private readonly object _cacheLock = new();

    public async Task<IResult> CheckAsync(HttpContext context, Func<Task<IResult>> authenticate)
    {
        var address = context.Connection.RemoteIpAddress?.MapToIPv6();
        AttemptWindow window;
        lock (_cacheLock)
        {
            window = cache.GetOrCreate((typeof(LoginAttempts), address), entry =>
            {
                entry.SlidingExpiration = TimeSpan.FromMinutes(10);
                return new AttemptWindow();
            })!;
        }

        if (!await window.Gate.WaitAsync(0, context.RequestAborted))
            return RetryAfter(context, 1);

        try
        {
            if (window.BlockedUntil is { } blockedUntil)
            {
                var remaining = blockedUntil - clock.GetUtcNow();
                if (remaining > TimeSpan.Zero)
                    return RetryAfter(context, (int)Math.Ceiling(remaining.TotalSeconds));
                window.BlockedUntil = null;
                window.Failures = 0;
            }

            var result = await authenticate();
            if (result is not IStatusCodeHttpResult { StatusCode: StatusCodes.Status401Unauthorized })
            {
                window.Failures = 0;
                return result;
            }

            if (++window.Failures < 5)
                return result;

            window.BlockedUntil = clock.GetUtcNow().AddMinutes(5);
            return RetryAfter(context, 300);
        }
        finally
        {
            window.Gate.Release();
        }
    }

    private static IResult RetryAfter(HttpContext context, int seconds)
    {
        context.Response.Headers.RetryAfter = seconds.ToString();
        return Results.StatusCode(StatusCodes.Status429TooManyRequests);
    }

    private sealed class AttemptWindow
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public int Failures { get; set; }
        public DateTimeOffset? BlockedUntil { get; set; }
    }
}
