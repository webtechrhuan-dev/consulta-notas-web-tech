namespace ConsultaNotas.Api;

public static class SefazKeyQueryLimit
{
    public const int MaxRequests = 20;
    public static readonly TimeSpan Window = TimeSpan.FromHours(1);

    public static bool IsReached(long requestsInWindow) => requestsInWindow >= MaxRequests;

    public static DateTimeOffset GetRetryAt(DateTimeOffset? oldestRequest, DateTimeOffset now)
    {
        if (oldestRequest is null) return now.Add(Window);
        var retryAt = oldestRequest.Value.Add(Window);
        return retryAt > now ? retryAt : now;
    }
}
