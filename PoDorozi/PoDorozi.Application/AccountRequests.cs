namespace PoDorozi.Application;

public sealed record AccountDeletionInput(string? Reason, bool Confirmed = false, string? PolicyVersion = null);
public sealed record DeletionImpactDto(int Trips, int Bookings, int Requests, DateTimeOffset? ProtectedUntil);
public sealed record AccountDeletionDto(Guid Id, DateTimeOffset CreatedAt, string Status, DateTimeOffset? ProcessAfter,
    DateTimeOffset? DueAt, DateTimeOffset? FinishedAt, DeletionImpactDto? Impact, int Attempts = 0, string? LastError = null);
public sealed record DeletionReceipt(string Token, DateTimeOffset ExpiresAt);
public interface IAccountRequests
{
    Task<AccountDeletionDto?> Find(Guid user, CancellationToken ct);
    Task<DeletionImpactDto> Impact(Guid user, CancellationToken ct);
    Task<AccountDeletionDto> Request(Guid user, AccountDeletionInput input, CancellationToken ct);
    Task<AccountDeletionDto> Cancel(Guid user, CancellationToken ct);
    Task<DeletionReceipt?> IssueReceipt(Guid user, CancellationToken ct);
    Task<AccountDeletionDto?> ReceiptStatus(string token, CancellationToken ct);
    bool IsAdministrator(Guid user);
    Task<IReadOnlyList<AccountDeletionDto>> Queue(Guid administrator, CancellationToken ct);
    Task<AccountDeletionDto> Process(Guid administrator, Guid request, CancellationToken ct);
}
