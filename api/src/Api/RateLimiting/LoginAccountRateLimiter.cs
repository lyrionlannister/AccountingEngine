using System.Collections.Concurrent;

namespace Api.RateLimiting;

/// <summary>
/// Límite por cuenta contando SOLO fallos (10 en 15 minutos): un login
/// correcto no consume cupo ni se autobloquea, y el éxito limpia el contador.
/// El límite por IP del middleware sigue contando todo intento.
/// </summary>
public sealed class LoginAccountRateLimiter
{
    private const int MaxFailures = 10;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> _failures = new();

    public bool IsBlocked(string email)
    {
        var queue = Prune(email);
        return queue is not null && queue.Count >= MaxFailures;
    }

    public void RecordFailure(string email)
    {
        var key = Normalize(email);
        var queue = _failures.GetOrAdd(key, _ => new Queue<DateTimeOffset>());
        lock (queue)
        {
            queue.Enqueue(DateTimeOffset.UtcNow);
            PruneLocked(queue);
        }
    }

    public void RecordSuccess(string email) => _failures.TryRemove(Normalize(email), out _);

    private Queue<DateTimeOffset>? Prune(string email)
    {
        if (!_failures.TryGetValue(Normalize(email), out var queue))
            return null;

        lock (queue)
        {
            PruneLocked(queue);
            return queue;
        }
    }

    private static void PruneLocked(Queue<DateTimeOffset> queue)
    {
        var cutoff = DateTimeOffset.UtcNow.Subtract(Window);
        while (queue.Count > 0 && queue.Peek() < cutoff)
            queue.Dequeue();
    }

    private static string Normalize(string email) => email.Trim().ToLowerInvariant();
}
