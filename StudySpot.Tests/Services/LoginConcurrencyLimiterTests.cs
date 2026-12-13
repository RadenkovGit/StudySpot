using StudySpot.Services;
using static StudySpot.Common.LoginLimitConstants;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Unit")]
public class LoginConcurrencyLimiterTests
{
    private const string Account = "MARIA@EXAMPLE.TEST";

    private LoginConcurrencyLimiter limiter = null!;

    [SetUp]
    public void SetUp() => limiter = new LoginConcurrencyLimiter();

    [TearDown]
    public void TearDown() => limiter.Dispose();

    [Test]
    public async Task SecondAttemptForAnAccount_WaitsForTheFirst()
    {
        var first = await limiter.AcquireAsync(Account);
        var second = limiter.AcquireAsync(Account).AsTask();

        Assert.That(second.IsCompleted, Is.False);

        first.Dispose();
        using var lease = await second.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.That(lease.IsAcquired, Is.True);
    }

    [Test]
    public async Task AccountInAnotherSlot_DoesNotWait()
    {
        // Two accounts can share a slot, so the test picks one that does not.
        var other = Enumerable.Range(1, 1000)
            .Select(i => $"USER{i}@EXAMPLE.TEST")
            .First(name => limiter.GetSlot(name) != limiter.GetSlot(Account));
        using var first = await limiter.AcquireAsync(Account);

        var second = limiter.AcquireAsync(other);

        Assert.That(second.IsCompletedSuccessfully, Is.True);
        using var lease = await second;
        Assert.That(lease.IsAcquired, Is.True);
    }

    [Test]
    public async Task WhenTooManyAreWaiting_TheNextAttemptIsRefused()
    {
        using var first = await limiter.AcquireAsync(Account);
        var waiting = Enumerable.Range(0, WaitingAttemptsPerSlot)
            .Select(_ => limiter.AcquireAsync(Account).AsTask())
            .ToList();

        var next = limiter.AcquireAsync(Account);

        Assert.That(next.IsCompletedSuccessfully, Is.True);
        using var refused = await next;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(refused.IsAcquired, Is.False);
            Assert.That(waiting, Has.None.Matches<Task>(t => t.IsCompleted));
        }
    }
}
