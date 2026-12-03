using System.Text.Json;
using Microsoft.Maui.Storage;
using Supabase.Gotrue;
using Supabase.Gotrue.Interfaces;

namespace CollectorApp.Services;

public sealed class PersistedAuthTokens
{
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
}

public sealed class MauiSessionPersistence : IGotrueSessionPersistence<Session>
{
    private static string SessionFilePath =>
        Path.Combine(FileSystem.AppDataDirectory, "collectorapp_session_v1.json");

    public void SaveSession(Session session)
    {
        if (session == null ||
            string.IsNullOrWhiteSpace(session.AccessToken) ||
            string.IsNullOrWhiteSpace(session.RefreshToken))
        {
            return;
        }

        SaveTokens(session.AccessToken, session.RefreshToken);
    }

    public Session? LoadSession()
    {
        var tokens = LoadTokens();
        if (tokens == null)
            return null;

        return new Session
        {
            AccessToken = tokens.AccessToken,
            RefreshToken = tokens.RefreshToken
        };
    }

    public void DestroySession()
    {
        ClearTokens();
    }

    public static void SaveTokens(string accessToken, string refreshToken)
    {
        try
        {
            var dir = Path.GetDirectoryName(SessionFilePath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            var payload = new PersistedAuthTokens
            {
                AccessToken = accessToken,
                RefreshToken = refreshToken
            };

            File.WriteAllText(SessionFilePath, JsonSerializer.Serialize(payload));
        }
        catch
        {
        }
    }

    public static PersistedAuthTokens? LoadTokens()
    {
        try
        {
            if (!File.Exists(SessionFilePath))
                return null;

            var json = File.ReadAllText(SessionFilePath);
            if (string.IsNullOrWhiteSpace(json))
                return null;

            var tokens = JsonSerializer.Deserialize<PersistedAuthTokens>(json);
            if (tokens == null ||
                string.IsNullOrWhiteSpace(tokens.AccessToken) ||
                string.IsNullOrWhiteSpace(tokens.RefreshToken))
            {
                return null;
            }

            return tokens;
        }
        catch
        {
            ClearTokens();
            return null;
        }
    }

    public static void ClearTokens()
    {
        try
        {
            if (File.Exists(SessionFilePath))
                File.Delete(SessionFilePath);
        }
        catch
        {
        }
    }
}