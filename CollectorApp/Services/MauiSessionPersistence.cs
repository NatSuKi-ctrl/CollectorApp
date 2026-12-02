using System.Text.Json;
using Microsoft.Maui.Storage;
using Supabase.Gotrue;
using Supabase.Gotrue.Interfaces;

namespace CollectorApp.Services;

public sealed class MauiSessionPersistence : IGotrueSessionPersistence<Session>
{
    private const string SessionKey = "collectorapp_supabase_session";

    public void SaveSession(Session session)
    {
        try
        {
            if (session == null)
            {
                DestroySession();
                return;
            }

            var json = JsonSerializer.Serialize(session);
            Preferences.Default.Set(SessionKey, json);
        }
        catch
        {
            // Ignore storage errors so auth flow never crashes
        }
    }

    public Session? LoadSession()
    {
        try
        {
            var json = Preferences.Default.Get<string?>(SessionKey, null);
            if (string.IsNullOrWhiteSpace(json))
                return null;

            return JsonSerializer.Deserialize<Session>(json);
        }
        catch
        {
            DestroySession();
            return null;
        }
    }

    public void DestroySession()
    {
        try
        {
            Preferences.Default.Remove(SessionKey);
        }
        catch
        {
        }
    }
}