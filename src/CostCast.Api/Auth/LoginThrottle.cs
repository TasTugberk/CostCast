using System.Collections.Concurrent;

namespace CostCast.Api.Auth;

/// <summary>
/// Limits failed password sign-ins, so nobody can guess passwords or lock directory accounts by trying over and over:
/// after 5 failures for the same account from the same computer, or 20 from one computer in total, further attempts
/// from that computer wait until the 15-minute window has passed. A successful sign-in clears the account's count.
/// Kept in memory: an app restart resets it, which is acceptable for this purpose.
/// </summary>
public sealed class LoginThrottle(TimeProvider clock)
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    public const int PerAccount = 5, PerComputer = 20;

    private readonly ConcurrentDictionary<string, List<DateTimeOffset>> _failures = new();

    /// <summary>How long the caller must wait, or null when the attempt may go ahead.</summary>
    public TimeSpan? WaitFor(string account, string ip)
    {
        var now = clock.GetUtcNow();
        TimeSpan? Check(string key, int limit)
        {
            if (!_failures.TryGetValue(key, out var list)) return null;
            lock (list)
            {
                list.RemoveAll(t => now - t >= Window);
                return list.Count >= limit ? list[0] + Window - now : null;
            }
        }
        return Check(AccountKey(account, ip), PerAccount) ?? Check(IpKey(ip), PerComputer);
    }

    public void Failed(string account, string ip)
    {
        var now = clock.GetUtcNow();
        foreach (var key in new[] { AccountKey(account, ip), IpKey(ip) })
        {
            var list = _failures.GetOrAdd(key, _ => []);
            lock (list) list.Add(now);
        }
        if (_failures.Count > 10_000) Prune(now);
    }

    public void Succeeded(string account, string ip) => _failures.TryRemove(AccountKey(account, ip), out _);

    private void Prune(DateTimeOffset now)
    {
        foreach (var (key, list) in _failures)
            lock (list) { list.RemoveAll(t => now - t >= Window); if (list.Count == 0) _failures.TryRemove(key, out _); }
    }

    private static string AccountKey(string account, string ip) => "a:" + account.Trim().ToLowerInvariant() + "@" + ip;
    private static string IpKey(string ip) => "i:" + ip;
}
