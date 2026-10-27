namespace PoDorozi.Infrastructure.Routing;

// One bounded budget shared by all HTTP adapter instances in this API process.
public sealed class RoutingBudget { internal SemaphoreSlim Slots { get; } = new(2,2); }
