using System.Security.Cryptography;

namespace RimLang.Web;

internal sealed class LaunchTickets
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);
    private const int MaxPending = 32;
    private readonly Dictionary<string, DateTimeOffset> _pending = new(StringComparer.Ordinal);

    public string Issue()
    {
        string ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        lock (_pending)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            foreach (var expired in _pending.Where(entry => entry.Value <= now).ToArray())
                _pending.Remove(expired.Key);
            if (_pending.Count >= MaxPending)
                _pending.Remove(_pending.MinBy(entry => entry.Value).Key);

            _pending.Add(ticket, now + Lifetime);
        }
        return ticket;
    }

    public bool TryConsume(string ticket)
    {
        lock (_pending)
            return _pending.Remove(ticket, out DateTimeOffset expires) && expires > DateTimeOffset.UtcNow;
    }
}
