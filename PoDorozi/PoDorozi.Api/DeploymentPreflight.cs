using Npgsql;

namespace PoDorozi.Api;

public static class DeploymentPreflight
{
    public static bool Matches(IConfiguration configuration, string? database, string? role)
    {
        try
        {
            var connection = new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("DefaultConnection"));
            var token = configuration["Telegram:BotToken"];
            return !string.IsNullOrWhiteSpace(database) && !string.IsNullOrWhiteSpace(role) &&
                connection.Host is "127.0.0.1" or "localhost" or "::1" or "/var/run/postgresql" && connection.Port == 5432 &&
                connection.Database == database && connection.Username == role &&
                !string.IsNullOrWhiteSpace(token) && !token.Contains("REPLACE_", StringComparison.Ordinal);
        }
        catch (ArgumentException) { return false; }
    }

    public static async Task<int> Run(IConfiguration configuration)
    {
        var database = configuration["DeploymentDatabase"];
        var role = configuration["DeploymentRole"];
        if (!Matches(configuration, database, role))
        {
            Console.Error.WriteLine("Deployment check failed: database/role mismatch or missing Telegram configuration. Secret values are suppressed.");
            return 1;
        }
        try
        {
            var settings = new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("DefaultConnection"))
                { Timeout = 5, CommandTimeout = 5, Pooling = false, IncludeErrorDetail = false };
            await using var connection = new NpgsqlConnection(settings.ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("SELECT current_database() = @database AND current_user = @role", connection);
            command.Parameters.AddWithValue("database", database!);
            command.Parameters.AddWithValue("role", role!);
            if (await command.ExecuteScalarAsync() is not true) throw new InvalidOperationException();
            Console.WriteLine("Deployment configuration and database identity verified; no data was changed.");
            if (configuration.GetValue<bool>("CheckTelegramBot"))
            {
                using var http = new HttpClient();
                var bot = await TelegramBotPreflight.Check(configuration, http);
                Console.WriteLine($"Telegram bot check: code={bot.Code} stage={bot.Stage}");
                if (!bot.Success) return 1;
            }
            return 0;
        }
        catch (Exception)
        {
            // Connection errors can contain sensitive server details. Never print them here.
            Console.Error.WriteLine("Deployment database check failed. Verify protected server configuration, PostgreSQL authentication and permissions.");
            return 1;
        }
    }
}
