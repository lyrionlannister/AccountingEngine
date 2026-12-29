using System.Collections.Concurrent;

namespace Accounting.Ai.Mcp;

/// <summary>
/// Límite por credencial en ventana fija de un minuto, en memoria del
/// proceso. Es la segunda capa tras el límite global por IP del API: una
/// credencial filtrada o un cliente en bucle no puede martillar las
/// herramientas aunque rote de IP. Con varias instancias del API el límite
/// efectivo se multiplica por instancia; si eso importa al desplegar, este
/// contador es el único punto a mover a un almacén compartido.
/// </summary>
public sealed class McpRateLimiter
{
    private readonly ConcurrentDictionary<Guid, Window> _windows = new();

    /// <summary>True si la llamada cabe en la ventana; si no, segundos para reintentar.</summary>
    public bool TryAcquire(Guid credentialPublicId, int limitPerMinute, DateTimeOffset now, out int retryAfterSeconds)
    {
        var limit = Math.Max(1, limitPerMinute);
        var windowStart = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, now.Offset);

        while (true)
        {
            var window = _windows.GetOrAdd(credentialPublicId, _ => new Window(windowStart, 0));
            lock (window)
            {
                if (window.Start != windowStart)
                {
                    // Ventana vencida: se reemplaza y se reintenta sobre la nueva.
                    if (_windows.TryUpdate(credentialPublicId, new Window(windowStart, 0), window))
                        continue;
                    continue;
                }
                if (window.Count >= limit)
                {
                    retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(
                        (windowStart.AddMinutes(1) - now).TotalSeconds));
                    return false;
                }
                window.Count++;
                retryAfterSeconds = 0;
                return true;
            }
        }
    }

    private sealed class Window(DateTimeOffset start, int count)
    {
        public DateTimeOffset Start { get; } = start;
        public int Count { get; set; } = count;
    }
}
