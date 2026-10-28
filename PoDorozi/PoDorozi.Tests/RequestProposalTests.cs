using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using PoDorozi.Application;
using PoDorozi.Domain;
using PoDorozi.Infrastructure.Persistence;
using Xunit;
namespace PoDorozi.Tests;

[Collection("postgres")]
public sealed class RequestProposalTests(PostgresFixture fixture) : IDisposable
{
    private readonly WebApplicationFactory<Program> app = fixture.Factory.WithWebHostBuilder(_ => { });
    public void Dispose() => app.Dispose();
    private static long sequence = 900000;
    private async Task<(HttpClient Client, ProfileDto User)> Actor() {
        var c = app.CreateClient(new() { BaseAddress = new Uri("https://localhost") }); c.DefaultRequestHeaders.Add("X-PoDorozi", "1");
        return (c, await Post<ProfileDto>(c, "/auth/telegram", new { initData = TelegramPayload.Signed(Interlocked.Increment(ref sequence)) }));
    }
    private static async Task<T> Post<T>(HttpClient c, string path, object? input = null) {
        var response = await c.PostAsJsonAsync("/api/v1" + path, input); var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {text}"); return (await response.Content.ReadFromJsonAsync<T>())!;
    }
    private static Task<RideRequestDto> Request(HttpClient c) => Post<RideRequestDto>(c, "/ride-requests",
        new CreateRideRequestRequest(LocationSeed.All[0].Id, LocationSeed.All[1].Id, DateTimeOffset.UtcNow.AddDays(2), 2, 50, "Біля входу"));
    private static Task<ConversationDto> Open(HttpClient c, Guid id) => Post<ConversationDto>(c, $"/ride-requests/{id}/conversation");
    private static Task<MessageDto> Send(HttpClient c, Guid id, Guid key, string text = "Можу підвезти") => Post<MessageDto>(c, $"/conversations/{id}/messages", new MessageInput(text, key));
    private static async Task<InboxSummaryDto> Summary(HttpClient c) => (await c.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary"))!;

    [PostgresFact] public async Task Draft_is_private_no_unsolicited_message_and_repeated_open_is_unique() {
        var (p, pu) = await Actor(); var (d, du) = await Actor(); using var passenger = p; using var driver = d;
        var r = await Request(p);
        Assert.Equal(HttpStatusCode.OK, (await d.GetAsync($"/api/v1/ride-requests/{r.Id}")).StatusCode);
        var drafts = await Task.WhenAll(Open(d, r.Id), Open(d, r.Id)); Assert.Equal(drafts[0].Id, drafts[1].Id);
        Assert.Equal(pu.Id, drafts[0].Other.Id); Assert.Null(drafts[0].TripId); Assert.Equal(r.Id, drafts[0].RideRequestId);
        await using var db = fixture.Context(); Assert.Single(await db.Conversations.Where(c => c.RideRequestId == r.Id).ToListAsync());
        Assert.Empty(await db.Messages.Where(m => m.ConversationId == drafts[0].Id).ToListAsync());
        Assert.Equal(new(0, 0), await Summary(p)); Assert.Equal(new(0, 0), await Summary(d));
        Assert.Empty((await p.GetFromJsonAsync<PageDto<InboxItemDto>>("/api/v1/inbox"))!.Items);
        Assert.Equal(HttpStatusCode.NotFound, (await p.GetAsync($"/api/v1/conversations/{drafts[0].Id}")).StatusCode);
        Assert.Equal("Draft", (await d.GetFromJsonAsync<ConversationDetailsDto>($"/api/v1/conversations/{drafts[0].Id}"))!.RequestOfferStatus);
        Assert.False(await db.Trips.AnyAsync(t => t.DriverId == du.Id));
    }
    [PostgresFact] public async Task Explicit_send_notifies_recipient_once_retry_is_idempotent_and_passenger_can_reply() {
        var (p, pu) = await Actor(); var (d, _) = await Actor(); using var passenger = p; using var driver = d;
        var r = await Request(p); var c = await Open(d, r.Id); var key = Guid.NewGuid();
        var messages = await Task.WhenAll(Send(d, c.Id, key), Send(d, c.Id, key)); Assert.Equal(messages[0].Id, messages[1].Id);
        Assert.Equal(new(1, 1), await Summary(p)); Assert.Equal(new(0, 0), await Summary(d));
        var row = Assert.Single((await p.GetFromJsonAsync<PageDto<InboxItemDto>>("/api/v1/inbox?filter=attention"))!.Items);
        Assert.Equal($"conversation_{c.Id}", row.Target); Assert.Equal("conversation", row.Kind); Assert.Equal(1, row.UnreadCount); Assert.Equal("Можу підвезти", row.Preview);
        var context = (await p.GetFromJsonAsync<ConversationDetailsDto>($"/api/v1/conversations/{c.Id}"))!;
        Assert.Equal("Pending", context.RequestOfferStatus); Assert.Equal(2, context.Seats); Assert.True(context.CanSend);
        // Listing the inbox did not mark anything read; a detail snapshot does.
        Assert.Equal(1, (await Summary(p)).UnreadCount);
        (await p.PostAsJsonAsync("/api/v1/inbox/read", new InboxReadInput(row.Target, context.ObservedAt))).EnsureSuccessStatusCode();
        Assert.Equal(new(0, 1), await Summary(p));
        await Send(p, c.Id, Guid.NewGuid(), "Дякую, обговорімо зустріч");
        Assert.Equal(1, (await Summary(d)).UnreadCount);
        Assert.Equal(2, (await d.GetFromJsonAsync<PageDto<MessageDto>>($"/api/v1/conversations/{c.Id}/messages"))!.TotalCount);
        await using var db = fixture.Context(); Assert.Equal(1, await db.NotificationOutbox.CountAsync(o => o.Notification.UserId == pu.Id && o.Notification.Target == row.Target));
    }
    [PostgresFact] public async Task Discussion_acceptance_never_books_or_fulfills_request_and_formal_flow_still_works() {
        var (p, _) = await Actor(); var (d, _) = await Actor(); using var passenger = p; using var driver = d;
        var r = await Request(p); var c = await Open(d, r.Id); await Send(d, c.Id, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, (await d.PostAsync($"/api/v1/conversations/{c.Id}/proposal/accept", null)).StatusCode);
        var accepted = await Task.WhenAll(p.PostAsync($"/api/v1/conversations/{c.Id}/proposal/accept", null), p.PostAsync($"/api/v1/conversations/{c.Id}/proposal/accept", null)); foreach (var response in accepted) response.EnsureSuccessStatusCode();
        Assert.Equal("Accepted", (await d.GetFromJsonAsync<ConversationDetailsDto>($"/api/v1/conversations/{c.Id}"))!.RequestOfferStatus);
        Assert.Equal(new(1, 0), await Summary(p)); Assert.Equal(new(1, 0), await Summary(d));
        Assert.Equal("Open", (await p.GetFromJsonAsync<RideRequestDto>($"/api/v1/ride-requests/{r.Id}"))!.Status);
        await using var db = fixture.Context(); Assert.False(await db.Bookings.AnyAsync(b => b.PassengerId == r.Passenger.Id));
        var t = await Post<TripDto>(d, "/trips", new CreateTripRequest(r.From.Id, r.To.Id, r.DepartureAt, 3, 50, null, null));
        var o = await Post<OfferDto>(d, $"/ride-requests/{r.Id}/offers", new OfferInput(t.Id, "Місце зустрічі погоджено"));
        var booking = await Post<OfferDto>(p, $"/offers/{o.Id}/accept"); Assert.NotNull(booking.BookingId);
        Assert.Equal(1, (await d.GetFromJsonAsync<TripDto>($"/api/v1/trips/{t.Id}"))!.Seats);
        Assert.False((await p.GetFromJsonAsync<ConversationDetailsDto>($"/api/v1/conversations/{c.Id}"))!.CanSend);
    }
    [PostgresFact] public async Task Anonymous_self_unrelated_and_invalid_request_access_is_rejected() {
        var (p, _) = await Actor(); var (d, _) = await Actor(); var (x, _) = await Actor(); using var passenger = p; using var driver = d; using var outsider = x; using var guest = fixture.Client();
        var r = await Request(p);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsync($"/api/v1/ride-requests/{r.Id}/conversation", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await p.PostAsync($"/api/v1/ride-requests/{r.Id}/conversation", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await d.PostAsync($"/api/v1/ride-requests/{Guid.NewGuid()}/conversation", null)).StatusCode);
        var c = await Open(d, r.Id); await Send(d, c.Id, Guid.NewGuid());
        foreach (var suffix in new[] { "", "/messages" }) Assert.Equal(HttpStatusCode.NotFound, (await x.GetAsync($"/api/v1/conversations/{c.Id}{suffix}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await x.PostAsJsonAsync($"/api/v1/conversations/{c.Id}/messages", new MessageInput("Чужий", Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await x.PostAsync($"/api/v1/conversations/{c.Id}/proposal/reject", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync($"/api/v1/conversations/{c.Id}/messages", new MessageInput("Гість", Guid.NewGuid()))).StatusCode);
    }
    [PostgresFact] public async Task Closed_expired_rejected_and_blocked_requests_stop_new_writes() {
        var (p, pu) = await Actor(); var (d, _) = await Actor(); using var passenger = p; using var driver = d;
        var r = await Request(p); var c = await Open(d, r.Id); await Send(d, c.Id, Guid.NewGuid());
        (await p.PostAsync($"/api/v1/conversations/{c.Id}/proposal/reject", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await d.PostAsJsonAsync($"/api/v1/conversations/{c.Id}/messages", new MessageInput("Ще", Guid.NewGuid()))).StatusCode);
        var r2 = await Request(p); var c2 = await Open(d, r2.Id);
        (await p.PostAsync($"/api/v1/ride-requests/{r2.Id}/cancel", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await d.PostAsync($"/api/v1/ride-requests/{r2.Id}/conversation", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await d.PostAsJsonAsync($"/api/v1/conversations/{c2.Id}/messages", new MessageInput("Ще", Guid.NewGuid()))).StatusCode);
        var r3 = await Request(p); await using var db = fixture.Context();
        await db.RideRequests.Where(r => r.Id == r3.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.DepartureAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
        Assert.Equal(HttpStatusCode.Conflict, (await d.PostAsync($"/api/v1/ride-requests/{r3.Id}/conversation", null)).StatusCode);
        var r4 = await Request(p); var c4 = await Open(d, r4.Id);
        (await d.PutAsJsonAsync($"/api/v1/users/{pu.Id}/block", new { blocked = true })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await d.PostAsync($"/api/v1/ride-requests/{r4.Id}/conversation", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await d.PostAsJsonAsync($"/api/v1/conversations/{c4.Id}/messages", new MessageInput("Ще", Guid.NewGuid()))).StatusCode);
    }
    [PostgresFact] public async Task Multiple_drivers_have_separate_private_proposals_and_pending_deleted_accounts_are_protected() {
        var (p, pu) = await Actor(); var (d, _) = await Actor(); var (x, _) = await Actor(); using var passenger = p; using var driver = d; using var otherDriver = x;
        var r = await Request(p); var a = await Open(d, r.Id); var b = await Open(x, r.Id); Assert.NotEqual(a.Id, b.Id);
        await Send(d, a.Id, Guid.NewGuid()); await Send(x, b.Id, Guid.NewGuid());
        Assert.Equal(new(2, 2), await Summary(p)); Assert.Equal(HttpStatusCode.NotFound, (await d.GetAsync($"/api/v1/conversations/{b.Id}")).StatusCode);
        await Post<AccountDeletionDto>(p, "/users/me/deletion-request", new AccountDeletionInput(null, true, AccountRequests.PolicyVersion));
        Assert.Equal(HttpStatusCode.Conflict, (await d.PostAsync($"/api/v1/ride-requests/{r.Id}/conversation", null)).StatusCode);
        var masked = (await d.GetFromJsonAsync<ConversationDetailsDto>($"/api/v1/conversations/{a.Id}"))!; Assert.False(masked.CanSend); Assert.Null(masked.Other.PhotoUrl); Assert.Equal("Профіль недоступний", masked.Other.DisplayName);
        await using var db = fixture.Context(); await db.Users.Where(u => u.Id == pu.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsDeleted, true));
        Assert.Equal(HttpStatusCode.Gone, (await d.PostAsync($"/api/v1/ride-requests/{r.Id}/conversation", null)).StatusCode);
    }
}
