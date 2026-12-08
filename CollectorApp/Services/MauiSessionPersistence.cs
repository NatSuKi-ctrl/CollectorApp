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
    private const string SecureKey = "collectorapp_session_v2";

    // Old plaintext location (v1). Migrated once, then deleted.
    private static string LegacyFilePath =>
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
            var json = JsonSerializer.Serialize(new PersistedAuthTokens
            {
                AccessToken = accessToken,
                RefreshToken = refreshToken
            });

            RunSyncVoid(() => SecureStorage.Default.SetAsync(SecureKey, json));
            DeleteLegacyFile();
        }
        catch
        {
            // Fail closed: if the secure store is unavailable the user simply signs in again
            // next launch. Never fall back to writing tokens in plaintext.
        }
    }

    public static PersistedAuthTokens? LoadTokens()
    {
        try
        {
            var json = RunSync(() => SecureStorage.Default.GetAsync(SecureKey));
            if (string.IsNullOrWhiteSpace(json))
                json = MigrateLegacyFile();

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
            SecureStorage.Default.Remove(SecureKey);
        }
        catch
        {
        }

        DeleteLegacyFile();
    }

    /// One-time upgrade path so people who were signed in with v1 stay signed in.
    private static string? MigrateLegacyFile()
    {
        try
        {
            if (!File.Exists(LegacyFilePath))
                return null;

            var json = File.ReadAllText(LegacyFilePath);
            if (!string.IsNullOrWhiteSpace(json))
            {
                try
                {
                    RunSyncVoid(() => SecureStorage.Default.SetAsync(SecureKey, json));
                }
                catch
                {
                    // Secure store unavailable: use the session for this run only.
                }
            }

            DeleteLegacyFile();
            return string.IsNullOrWhiteSpace(json) ? null : json;
        }
        catch
        {
            DeleteLegacyFile();
            return null;
        }
    }

    private static void DeleteLegacyFile()
    {
        try
        {
            if (File.Exists(LegacyFilePath))
                File.Delete(LegacyFilePath);
        }
        catch
        {
        }
    }
    
    private static T RunSync<T>(Func<Task<T>> action) => Task.Run(action).GetAwaiter().GetResult();
    private static void RunSyncVoid(Func<Task> action) => Task.Run(action).GetAwaiter().GetResult();
}