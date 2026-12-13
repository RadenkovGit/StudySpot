using System.Threading.RateLimiting;
using static StudySpot.Common.LoginLimitConstants;

namespace StudySpot.Services;

// Identity reads the failed-attempt count of an account and writes it back, so sign-ins that overlap lose
// updates and the lockout is never reached. Attempts for the same account therefore wait for each other.
// This works within one running instance of the application, so it is registered as a singleton.
public sealed class LoginConcurrencyLimiter : IDisposable
{
    // A fixed set of slots keeps the memory bounded, and no account names are stored.
    private readonly ConcurrencyLimiter[] slots = Enumerable.Range(0, AccountSlots)
        .Select(_ => new ConcurrencyLimiter(new ConcurrencyLimiterOptions
        {
            PermitLimit = 1,
            QueueLimit = WaitingAttemptsPerSlot,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst
        }))
        .ToArray();

    public int GetSlot(string normalizedUserName) => (int)((uint)normalizedUserName.GetHashCode() % AccountSlots);

    // The lease is not acquired when too many attempts are already waiting.
    public ValueTask<RateLimitLease> AcquireAsync(string normalizedUserName, CancellationToken cancellationToken = default)
        => slots[GetSlot(normalizedUserName)].AcquireAsync(1, cancellationToken);

    public void Dispose()
    {
        foreach (var slot in slots)
        {
            slot.Dispose();
        }
    }
}
