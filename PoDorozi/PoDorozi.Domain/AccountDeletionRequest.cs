namespace PoDorozi.Domain;

public sealed class AccountDeletionRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? Reason { get; set; }
    public string Status { get; set; } = "AwaitingConfirmation";
    public DateTimeOffset? ConfirmedAt { get; set; }
    public DateTimeOffset? ProcessAfter { get; set; }
    public DateTimeOffset? DueAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public DateTimeOffset? LastAttemptAt { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public string? ReceiptHash { get; set; }
    public DateTimeOffset? ReceiptExpiresAt { get; set; }
    public string? PolicyVersion { get; set; }
}
