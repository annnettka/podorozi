using Microsoft.AspNetCore.DataProtection;

namespace PoDorozi.Api;

public static class DataProtectionConfiguration
{
    public static IServiceCollection AddPersistentDataProtection(this IServiceCollection services, IConfiguration configuration)
    {
        // Stable across release directories. Custom session tokens remain hashed in PostgreSQL.
        var protection = services.AddDataProtection().SetApplicationName("PoDorozi");
        var path = configuration["DataProtection:KeysPath"];
        if (string.IsNullOrWhiteSpace(path))
        {
            if (configuration.GetValue<bool>("DataProtection:RequirePersistentKeys"))
                throw new InvalidOperationException("Configure DataProtection:KeysPath outside the deployment directory.");
            return services;
        }
        if (!Path.IsPathFullyQualified(path))
            throw new InvalidOperationException("DataProtection:KeysPath must be an absolute path.");
        Directory.CreateDirectory(path);
        protection.PersistKeysToFileSystem(new DirectoryInfo(path));
        return services;
    }
}
