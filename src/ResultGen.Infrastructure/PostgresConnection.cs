using Npgsql;

namespace ResultGen.Infrastructure;

/// <summary>
/// Accepts both styles of connection string: Npgsql keywords ("Host=...;Username=...") and the URL that Neon and
/// Render show ("postgresql://user:password@host/db?sslmode=require"). A database on another machine always gets
/// an encrypted connection: a weaker SSL mode is raised to Require.
/// </summary>
public static class PostgresConnection
{
    public static string Normalize(string value)
    {
        value = value.Trim();
        var isUrl = value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase);
        var builder = isUrl ? FromUrl(value) : new NpgsqlConnectionStringBuilder(value);

        if (!IsLocal(builder.Host) && builder.SslMode is SslMode.Disable or SslMode.Allow or SslMode.Prefer)
        {
            builder.SslMode = SslMode.Require;
        }

        return builder.ConnectionString;
    }

    private static NpgsqlConnectionStringBuilder FromUrl(string value)
    {
        // Never put the value in the message: it contains the password.
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Host.Length == 0)
        {
            throw new FormatException("ConnectionStrings:ResultGen looks like a postgres:// URL but could not be read.");
        }

        var user = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
            Username = Uri.UnescapeDataString(user[0]),
        };
        if (user.Length == 2) builder.Password = Uri.UnescapeDataString(user[1]);

        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            // Other libpq options (such as Neon's channel_binding) are negotiated by Npgsql itself.
            if (parts.Length == 2 && parts[0].Equals("sslmode", StringComparison.OrdinalIgnoreCase))
            {
                builder.SslMode = Uri.UnescapeDataString(parts[1]).ToLowerInvariant() switch
                {
                    "disable" => SslMode.Disable,
                    "allow" => SslMode.Allow,
                    "prefer" => SslMode.Prefer,
                    "verify-ca" => SslMode.VerifyCA,
                    "verify-full" => SslMode.VerifyFull,
                    _ => SslMode.Require,
                };
            }
        }

        return builder;
    }

    private static bool IsLocal(string? host) =>
        string.IsNullOrEmpty(host) || host is "localhost" or "127.0.0.1" or "::1" || host.StartsWith('/');
}
