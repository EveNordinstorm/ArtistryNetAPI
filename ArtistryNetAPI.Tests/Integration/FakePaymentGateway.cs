using System.Collections.Concurrent;
using ArtistryNetAPI.Interfaces;

namespace ArtistryNetAPI.Tests.Integration;

public class FakePaymentGateway : IPaymentGateway
{
    public record RecordedSession(int OrderId, string SessionId, List<CheckoutLineItem> Items, DateTime ExpiresAt);

    public ConcurrentBag<RecordedSession> Sessions { get; } = new();
    public ConcurrentBag<string> ExpiredIds { get; } = new();
    public HashSet<string> CompletedSessionIds { get; } = new();
    public bool FailOnCreate { get; set; }
    public bool FailOnExpireAsAlreadyCompleted { get; set; }

    public Task<CheckoutSessionResult> CreateCheckoutSessionAsync(CheckoutSessionRequest request)
    {
        if (FailOnCreate)
        {
            throw new InvalidOperationException("Simulated gateway failure.");
        }
        var id = $"cs_test_{Guid.NewGuid():N}";
        Sessions.Add(new RecordedSession(request.OrderId, id, request.Items.ToList(), request.ExpiresAt));
        return Task.FromResult(new CheckoutSessionResult
        {
            Id = id,
            Url = $"https://stripe.test/pay/{id}"
        });
    }

    public Task ExpireSessionAsync(string sessionId)
    {
        if (FailOnExpireAsAlreadyCompleted || CompletedSessionIds.Contains(sessionId))
        {
            throw new InvalidOperationException("Session already complete.");
        }
        ExpiredIds.Add(sessionId);
        return Task.CompletedTask;
    }
}
