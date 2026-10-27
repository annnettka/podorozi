using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PoDorozi.Application;
using PoDorozi.Infrastructure.Auth;
using PoDorozi.Infrastructure.Persistence;
using PoDorozi.Infrastructure.Routing;

namespace PoDorozi.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<AppDbContext>((provider, o) => o.UseNpgsql(
            provider.GetRequiredService<IConfiguration>().GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Configure ConnectionStrings:DefaultConnection using environment variables or User Secrets.")));
        services.AddSingleton(TimeProvider.System);
        services.AddOptions<TelegramOptions>().Bind(config.GetSection("Telegram"))
            .Validate(x => x.MaxAgeSeconds is >= 30 and <= 600, "Telegram MaxAgeSeconds must be 30–600.").ValidateOnStart();
        services.AddScoped<ITripRepository, TripRepository>();
        services.AddScoped<TripService>();
        services.AddScoped<IRideRequestRepository, RideRequestRepository>();
        services.AddScoped<RideRequestService>();
        services.AddScoped<IExternalIdentityValidator, TelegramIdentityValidator>();
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<ISessionService, SessionService>();
        services.AddScoped<IProfileVehicles, ProfileVehicles>();
        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<ICommunicationService, CommunicationService>();
        services.AddScoped<IInboxService, InboxService>();
        services.AddScoped<IAccountRequests, AccountRequests>();
        services.AddSingleton<RoutingBudget>();
        services.AddHttpClient<IRoutingProvider, OsrmRoutingProvider>(c => c.Timeout = TimeSpan.FromSeconds(3)).RemoveAllLoggers();
        services.AddScoped<IRoadTrips, RoadTrips>(); services.AddScoped<RoadFeasibility>(); services.AddScoped<IActiveTrips, ActiveTrips>();
        services.AddHealthChecks().AddCheck<RoutingHealthCheck>("routing");
        services.AddHostedService<RoutingMaintenanceWorker>();
        services.AddHttpClient<TelegramDelivery>(c => c.Timeout = TimeSpan.FromSeconds(10)).RemoveAllLoggers();
        services.AddHostedService<NotificationWorker>();
        services.AddHostedService<AccountDeletionWorker>();
        return services;
    }
}
