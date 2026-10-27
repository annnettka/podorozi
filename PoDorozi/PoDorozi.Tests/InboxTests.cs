using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using PoDorozi.Application;
using PoDorozi.Domain;
using PoDorozi.Infrastructure.Persistence;
using Xunit;
namespace PoDorozi.Tests;

[Collection("postgres")]
public sealed class InboxTests(PostgresFixture fixture)
{
    private static long sequence = 120000;
    private static async Task<(HttpClient Client, ProfileDto Profile)> Actor(WebApplicationFactory<Program> f)
    {
        var c = f.CreateClient(new() { BaseAddress = new Uri("https://localhost") }); c.DefaultRequestHeaders.Add("X-PoDorozi", "1");
        return (c, await Post<ProfileDto>(c, "/auth/telegram", new { initData = TelegramPayload.Signed(Interlocked.Increment(ref sequence)) }));
    }
    private static async Task<T> Post<T>(HttpClient c, string path, object input)
    {
        var response = await c.PostAsJsonAsync("/api/v1" + path, input); var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {text}"); return (await response.Content.ReadFromJsonAsync<T>())!;
    }
    private static Task<TripDto> Trip(HttpClient c, DateTimeOffset? departure = null) => Post<TripDto>(c, "/trips", new CreateTripRequest(LocationSeed.All[0].Id, LocationSeed.All[1].Id, departure ?? DateTimeOffset.UtcNow.AddDays(2), 3, 50, null, null));
    private static Task<BookingDto> Book(HttpClient c, Guid trip) => Post<BookingDto>(c, $"/trips/{trip}/bookings", new BookingInput(1, "Біля входу", Guid.NewGuid()));
    [PostgresFact] public async Task Guests_cannot_read_private_inbox_or_journeys()
    {
        using var c = fixture.Client();
        foreach (var path in new[] { "/inbox", "/inbox/summary", "/users/me/journeys", "/users/me/next-trip" }) Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1" + path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/v1/inbox/read", new InboxReadInput("booking_" + Guid.NewGuid(), DateTimeOffset.UtcNow))).StatusCode);
    }
    [PostgresFact] public async Task Reading_a_booking_notification_does_not_resolve_the_driver_decision()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, du) = await Actor(f); var (p, _) = await Actor(f); using var driver = d; using var passenger = p;
        var t = await Trip(d); var b = await Book(p, t.Id);
        var summary = await d.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary"); Assert.Equal(new(1, 1), summary);
        var all = await d.GetFromJsonAsync<PageDto<InboxItemDto>>("/api/v1/inbox?filter=all"); Assert.Single(all!.Items); Assert.True(all.Items[0].Actionable);
        await using var db = fixture.Context(); Assert.Null((await db.Notifications.SingleAsync(n => n.UserId == du.Id)).ReadAt);
        var details = await d.GetFromJsonAsync<BookingDto>($"/api/v1/bookings/{b.Id}"); Assert.NotNull(details!.ObservedAt);
        (await d.PostAsJsonAsync("/api/v1/inbox/read", new InboxReadInput($"booking_{b.Id}", details.ObservedAt.Value))).EnsureSuccessStatusCode();
        Assert.Equal(new(0, 1), await d.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary"));
        var attention = await d.GetFromJsonAsync<PageDto<InboxItemDto>>("/api/v1/inbox?filter=attention"); Assert.Single(attention!.Items);
        (await d.PostAsync($"/api/v1/bookings/{b.Id}/confirm", null)).EnsureSuccessStatusCode();
        Assert.Equal(new(0, 0), await d.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary")); Assert.Equal(new(1, 0), await p.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary"));
        Assert.Empty((await d.GetFromJsonAsync<PageDto<InboxItemDto>>("/api/v1/inbox?filter=attention"))!.Items);
    }
    [PostgresFact] public async Task Receipt_is_owned_persistent_and_does_not_read_events_after_the_observed_snapshot()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, du) = await Actor(f); var (p, _) = await Actor(f); var (x, _) = await Actor(f); using var driver = d; using var passenger = p; using var stranger = x;
        var t = await Trip(d); var b = await Book(p, t.Id); var details = (await d.GetFromJsonAsync<BookingDto>($"/api/v1/bookings/{b.Id}"))!;
        await using var db = fixture.Context(); db.Notifications.Add(new Notification { UserId = du.Id, Target = $"booking_{b.Id}", Text = "Пізніша подія", CreatedAt = details.ObservedAt!.Value.AddSeconds(2) }); await db.SaveChangesAsync();
        (await x.PostAsJsonAsync("/api/v1/inbox/read", new InboxReadInput($"booking_{b.Id}", details.ObservedAt.Value))).EnsureSuccessStatusCode();
        Assert.Equal(2, (await d.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary"))!.UnreadCount);
        var input = new InboxReadInput($"booking_{b.Id}", details.ObservedAt.Value.ToOffset(TimeSpan.FromHours(3)));
        (await d.PostAsJsonAsync("/api/v1/inbox/read", input)).EnsureSuccessStatusCode(); (await d.PostAsJsonAsync("/api/v1/inbox/read", input)).EnsureSuccessStatusCode();
        Assert.Equal(1, (await d.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary"))!.UnreadCount);
        Assert.Equal(1, await db.Notifications.CountAsync(n => n.UserId == du.Id && n.ReadAt != null));
        Assert.Equal(0, (await x.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary"))!.UnreadCount);
        var legacy = new Notification { UserId = du.Id, Target = $"conversation_{Guid.NewGuid()}", Text = "Збережена подія", CreatedAt = DateTimeOffset.UtcNow };
        db.Notifications.Add(legacy); await db.SaveChangesAsync();
        (await d.PostAsJsonAsync("/api/v1/inbox/read", new InboxReadInput(legacy.Target, DateTimeOffset.UtcNow))).EnsureSuccessStatusCode(); await db.Entry(legacy).ReloadAsync(); Assert.NotNull(legacy.ReadAt);
    }
    [PostgresFact] public async Task Conversation_events_are_grouped_with_real_participant_message_previews()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, _) = await Actor(f); var (p, pu) = await Actor(f); using var driver = d; using var passenger = p;
        var t = await Trip(d); await Book(p, t.Id); var c = await Post<ConversationDto>(p, "/conversations", new ConversationInput(t.Id, pu.Id));
        for (var i = 0; i < 3; i++) await Post<MessageDto>(p, $"/conversations/{c.Id}/messages", new MessageInput("Приватне повідомлення " + i, Guid.NewGuid()));
        Assert.Equal(4, (await d.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary"))!.UnreadCount);
        var inbox = (await d.GetFromJsonAsync<PageDto<InboxItemDto>>("/api/v1/inbox?filter=all"))!; Assert.Equal(2, inbox.TotalCount); Assert.Equal(2, inbox.Items.Select(x => x.Target).Distinct().Count());
        var chat = Assert.Single(inbox.Items, x => x.Kind == "conversation"); Assert.Equal(3, chat.UnreadCount); Assert.Equal("Приватне повідомлення 2", chat.Preview); Assert.NotNull(chat.LastMessageAt);
        var messages = (await d.GetFromJsonAsync<PageDto<MessageDto>>($"/api/v1/conversations/{c.Id}/messages"))!; Assert.NotNull(messages.ObservedAt);
        (await d.PostAsJsonAsync("/api/v1/inbox/read", new InboxReadInput(chat.Target, messages.ObservedAt!.Value))).EnsureSuccessStatusCode(); Assert.Equal(1, (await d.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary"))!.UnreadCount);
        Assert.True(Assert.Single((await p.GetFromJsonAsync<PageDto<JourneyDto>>("/api/v1/users/me/journeys?view=pending"))!.Items).CanMessage);
        (await d.PutAsJsonAsync($"/api/v1/users/{pu.Id}/block", new { blocked = true })).EnsureSuccessStatusCode();
        Assert.False(Assert.Single((await p.GetFromJsonAsync<PageDto<JourneyDto>>("/api/v1/users/me/journeys?view=pending"))!.Items).CanMessage);
    }
    [PostgresFact] public async Task Incoming_offer_is_actionable_for_passenger_only_and_routes_to_its_own_details()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, _) = await Actor(f); var (p, _) = await Actor(f); using var driver = d; using var passenger = p;
        var t = await Trip(d); var r = await Post<RideRequestDto>(p, "/ride-requests", new CreateRideRequestRequest(t.From.Id, t.To.Id, t.DepartureAt, 1, 50, null));
        var o = await Post<OfferDto>(d, $"/ride-requests/{r.Id}/offers", new OfferInput(t.Id, null));
        Assert.Equal(new(1, 1), await p.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary")); Assert.Equal(new(0, 0), await d.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary"));
        var row = Assert.Single((await p.GetFromJsonAsync<PageDto<InboxItemDto>>("/api/v1/inbox?filter=attention"))!.Items); Assert.Equal($"offer_{o.Id}", row.Target);
        var details = (await p.GetFromJsonAsync<OfferDto>($"/api/v1/offers/{o.Id}"))!; Assert.NotNull(details.ObservedAt);
        (await p.PostAsJsonAsync("/api/v1/inbox/read", new InboxReadInput(row.Target, details.ObservedAt!.Value))).EnsureSuccessStatusCode(); Assert.Equal(new(0, 1), await p.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary"));
        (await p.PostAsync($"/api/v1/offers/{o.Id}/reject", null)).EnsureSuccessStatusCode(); Assert.Equal(0, (await p.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary"))!.ActionableCount);
    }
    [PostgresFact] public async Task Inbox_pagination_and_trip_filter_are_server_side_with_constant_query_count()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, du) = await Actor(f); var (p, _) = await Actor(f); using var driver = d; using var passenger = p;
        TripDto? chosen = null;
        for (var i = 0; i < 14; i++) { chosen = await Trip(d); await Book(p, chosen.Id); }
        var first = (await d.GetFromJsonAsync<PageDto<InboxItemDto>>("/api/v1/inbox?filter=all"))!; var second = (await d.GetFromJsonAsync<PageDto<InboxItemDto>>("/api/v1/inbox?filter=all&page=2"))!;
        Assert.Equal(14, first.TotalCount); Assert.Equal(12, first.Items.Count); Assert.Equal(2, second.Items.Count); Assert.Empty(first.Items.Select(x => x.Target).Intersect(second.Items.Select(x => x.Target)));
        Assert.Single((await d.GetFromJsonAsync<PageDto<InboxItemDto>>($"/api/v1/inbox?filter=all&trip={chosen!.Id}"))!.Items);
        var counter = new QueryCounter(); await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(fixture.Connection).AddInterceptors(counter).Options);
        var svc = new InboxService(db, TimeProvider.System); await svc.List(du.Id, "all", 1, null, default); Assert.Equal(2, counter.Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await d.GetAsync("/api/v1/inbox?filter=invalid")).StatusCode); Assert.Equal(HttpStatusCode.BadRequest, (await d.GetAsync("/api/v1/inbox?page=0")).StatusCode);
    }
    [PostgresFact] public async Task Journeys_separate_confirmed_pending_history_and_next_trip_never_uses_pending()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, _) = await Actor(f); var (p, _) = await Actor(f); var (x, _) = await Actor(f); using var driver = d; using var passenger = p; using var stranger = x;
        Assert.Equal("null", await x.GetStringAsync("/api/v1/users/me/next-trip"));
        var later = await Trip(d, DateTimeOffset.UtcNow.AddDays(3)); var first = await Trip(d, DateTimeOffset.UtcNow.AddDays(1)); var pending = await Book(p, first.Id); var confirmed = await Book(p, later.Id);
        (await d.PostAsync($"/api/v1/bookings/{confirmed.Id}/confirm", null)).EnsureSuccessStatusCode();
        var next = (await p.GetFromJsonAsync<JourneyDto>("/api/v1/users/me/next-trip"))!; Assert.Equal(confirmed.Id, next.BookingId); Assert.Equal("Confirmed", next.Status);
        Assert.Equal(first.Id, (await d.GetFromJsonAsync<JourneyDto>("/api/v1/users/me/next-trip"))!.TripId);
        Assert.Equal(2, (await p.GetFromJsonAsync<PageDto<JourneyDto>>("/api/v1/users/me/journeys?view=upcoming"))!.Items.Count);
        Assert.Equal(pending.Id, Assert.Single((await p.GetFromJsonAsync<PageDto<JourneyDto>>("/api/v1/users/me/journeys?view=pending"))!.Items).BookingId);
        (await p.PostAsync($"/api/v1/bookings/{pending.Id}/cancel", null)).EnsureSuccessStatusCode();
        Assert.Single((await p.GetFromJsonAsync<PageDto<JourneyDto>>("/api/v1/users/me/journeys?view=history"))!.Items);
        Assert.Empty((await x.GetFromJsonAsync<PageDto<JourneyDto>>("/api/v1/users/me/journeys"))!.Items);
    }
    [PostgresFact] public async Task Messenger_groups_resolved_updates_but_preserves_unresolved_decisions()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, _) = await Actor(f); var (p, pu) = await Actor(f); var (x, _) = await Actor(f); using var driver = d; using var passenger = p; using var stranger = x;
        var t = await Trip(d); var b = await Book(p, t.Id); var c = await Post<ConversationDto>(p, "/conversations", new ConversationInput(t.Id, pu.Id));
        await Post<MessageDto>(p, $"/conversations/{c.Id}/messages", new MessageInput("Буду біля входу.", Guid.NewGuid()));
        var initial = (await d.GetFromJsonAsync<PageDto<InboxItemDto>>("/api/v1/inbox?filter=all"))!; Assert.Equal(2, initial.TotalCount); Assert.Single(initial.Items, i => i.Actionable);
        var context = (await d.GetFromJsonAsync<ConversationDetailsDto>($"/api/v1/conversations/{c.Id}"))!; Assert.True(context.CanSend); Assert.Equal("Pending", context.BookingStatus); Assert.True(context.IsDriver);
        (await d.PostAsJsonAsync("/api/v1/inbox/read", new InboxReadInput($"conversation_{c.Id}", context.ObservedAt))).EnsureSuccessStatusCode();
        Assert.Equal(new InboxSummaryDto(1, 1), await d.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary"));
        (await d.PostAsync($"/api/v1/bookings/{b.Id}/confirm", null)).EnsureSuccessStatusCode();
        var grouped = (await d.GetFromJsonAsync<PageDto<InboxItemDto>>("/api/v1/inbox"))!; var row = Assert.Single(grouped.Items); Assert.Equal("conversation", row.Kind); Assert.Equal("Буду біля входу.", row.Preview); Assert.True(row.HasSystemUpdate);
        Assert.Equal((await d.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary"))!.UnreadCount, row.UnreadCount);
        var personal = Assert.Single((await p.GetFromJsonAsync<PageDto<InboxItemDto>>("/api/v1/inbox"))!.Items); Assert.True(personal.OwnMessage); Assert.True(personal.HasSystemUpdate);
        var passengerContext = (await p.GetFromJsonAsync<ConversationDetailsDto>($"/api/v1/conversations/{c.Id}"))!; Assert.Equal("Confirmed", passengerContext.BookingStatus); Assert.NotEmpty(passengerContext.Updates);
        (await p.PostAsJsonAsync("/api/v1/inbox/read", new InboxReadInput(personal.Target, passengerContext.ObservedAt))).EnsureSuccessStatusCode(); Assert.Equal(0, (await p.GetFromJsonAsync<InboxSummaryDto>("/api/v1/inbox/summary"))!.UnreadCount);
        Assert.Equal(HttpStatusCode.NotFound, (await x.GetAsync($"/api/v1/conversations/{c.Id}")).StatusCode);
        (await d.PutAsJsonAsync($"/api/v1/users/{pu.Id}/block", new { blocked = true })).EnsureSuccessStatusCode(); Assert.False((await p.GetFromJsonAsync<ConversationDetailsDto>($"/api/v1/conversations/{c.Id}"))!.CanSend);
    }
    [PostgresFact] public async Task Journey_message_link_requires_an_existing_permitted_conversation()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (d, _) = await Actor(f); var (p, pu) = await Actor(f); using var driver = d; using var passenger = p;
        var t = await Trip(d); await Book(p, t.Id);
        var before = Assert.Single((await p.GetFromJsonAsync<PageDto<JourneyDto>>("/api/v1/users/me/journeys?view=upcoming"))!.Items); Assert.Equal("Pending", before.Status); Assert.Null(before.ConversationId);
        var c = await Post<ConversationDto>(p, "/conversations", new ConversationInput(t.Id, pu.Id));
        Assert.Equal(c.Id, Assert.Single((await p.GetFromJsonAsync<PageDto<JourneyDto>>("/api/v1/users/me/journeys"))!.Items).ConversationId);
        var own = Assert.Single((await d.GetFromJsonAsync<PageDto<JourneyDto>>("/api/v1/users/me/journeys"))!.Items); Assert.Equal(c.Id, own.ConversationId); Assert.True(own.CanMessage);
    }
    [PostgresFact] public async Task Deletion_request_is_owned_idempotent_and_does_not_delete_account_or_trips()
    {
        using var f = fixture.Factory.WithWebHostBuilder(_ => {}); var (a, au) = await Actor(f); var (b, _) = await Actor(f); using var owner = a; using var other = b;
        var t = await Trip(a); Assert.Equal("null", await a.GetStringAsync("/api/v1/users/me/deletion-request"));
        var requests = await Task.WhenAll(Post<AccountDeletionDto>(a, "/users/me/deletion-request", new AccountDeletionInput("  Прошу видалити  ", true, AccountRequests.PolicyVersion)), Post<AccountDeletionDto>(a, "/users/me/deletion-request", new AccountDeletionInput("  Прошу видалити  ", true, AccountRequests.PolicyVersion)));
        Assert.Equal(requests[0], requests[1]); Assert.Equal("Pending", requests[0].Status); Assert.Equal("null", await b.GetStringAsync("/api/v1/users/me/deletion-request"));
        await using var db = fixture.Context(); var stored = Assert.Single(await db.AccountDeletionRequests.Where(r => r.UserId == au.Id).ToListAsync()); Assert.Equal("Прошу видалити", stored.Reason);
        Assert.True(await db.Users.AnyAsync(u => u.Id == au.Id)); Assert.Equal(TripStatus.Published, (await db.Trips.SingleAsync(x => x.Id == t.Id)).Status);
        Assert.Equal(HttpStatusCode.OK, (await a.GetAsync("/api/v1/users/me")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync("/api/v1/users/me/deletion-request", new { userId = Guid.NewGuid(), reason = "чужий" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync("/api/v1/users/me/deletion-request", new AccountDeletionInput(new string('a', 501), true, AccountRequests.PolicyVersion))).StatusCode);
        using var guest = fixture.Client(); Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/v1/users/me/deletion-request")).StatusCode);
    }
    private sealed class QueryCounter : DbCommandInterceptor
    {
        public int Count;
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken ct = default) { Count++; return ValueTask.FromResult(result); }
    }
}
