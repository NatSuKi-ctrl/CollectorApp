using Supabase.Gotrue;

namespace CollectorApp.Services;

public class AuthService
{
    private readonly Supabase.Client _supabaseClient;
    private readonly WishlistService _wishlist;
    private readonly SemaphoreSlim _restoreLock = new(1, 1);

    public string? LastRestoreError { get; private set; }

    public AuthService(Supabase.Client supabaseClient, WishlistService wishlist)
    {
        _supabaseClient = supabaseClient;
        _wishlist = wishlist;
    }

    public async Task<(bool Success, string ErrorMessage)> RegisterAsync(
        string email, string password, string username, string location, string role = "buyer")
    {
        try
        {
            var safeRole = string.Equals(role?.Trim(), "seller", StringComparison.OrdinalIgnoreCase)
                ? "seller"
                : "buyer";

            var options = new SignUpOptions
            {
                Data = new Dictionary<string, object>
                {
                    { "username", username.Trim() },
                    { "location", location.Trim() },
                    { "role", safeRole }
                }
            };

            var session = await _supabaseClient.Auth.SignUp(email, password, options);
            if (session?.User == null)
                return (false, "Registration failed. User could not be created.");

            PersistSessionTokens(session);
            await TryConnectRealtimeAsync(session.AccessToken);
            _wishlist.Refresh();
            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<(bool Success, string ErrorMessage)> LoginAsync(string email, string password)
    {
        try
        {
            LastRestoreError = null;
            var session = await _supabaseClient.Auth.SignIn(email, password);
            if (session?.User != null)
            {
                PersistSessionTokens(session);
                await TryConnectRealtimeAsync(session.AccessToken);
                _wishlist.Refresh();
                return (true, string.Empty);
            }
            return (false, "Invalid credentials.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<(bool Success, string ErrorMessage)> ChangePasswordAsync(string newPassword)
    {
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            return (false, "New password must be at least 6 characters.");

        if (_supabaseClient.Auth.CurrentUser == null)
            return (false, "You must be signed in to change your password.");

        try
        {
            var updatedUser = await _supabaseClient.Auth.Update(new UserAttributes
            {
                Password = newPassword
            });

            if (updatedUser == null)
                return (false, "Could not update password.");

            if (_supabaseClient.Auth.CurrentSession != null)
            {
                PersistSessionTokens(_supabaseClient.Auth.CurrentSession);
            }

            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, string.IsNullOrWhiteSpace(ex.Message)
                ? "Failed to update password."
                : ex.Message);
        }
    }

    public async Task<(bool Success, string ErrorMessage)> SendPasswordResetAsync(string email)
    {
        var trimmedEmail = email?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedEmail))
            return (false, "Please enter your email address first.");

        try
        {
            await _supabaseClient.Auth.ResetPasswordForEmail(trimmedEmail);
            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, string.IsNullOrWhiteSpace(ex.Message)
                ? "Could not send password reset email."
                : ex.Message);
        }
    }

    public async Task<bool> TryRestoreSessionAsync()
    {
        await _restoreLock.WaitAsync();
        try
        {
            LastRestoreError = null;

            try
            {
                await _supabaseClient.InitializeAsync();
            }
            catch
            {
                // Ignore non-auth initialization errors (e.g., Realtime handshake)
            }

            if (_supabaseClient.Auth.CurrentUser != null)
            {
                if (_supabaseClient.Auth.CurrentSession != null)
                {
                    PersistSessionTokens(_supabaseClient.Auth.CurrentSession);
                    await TryConnectRealtimeAsync(_supabaseClient.Auth.CurrentSession.AccessToken);
                    _wishlist.Refresh();
                }
                return true;
            }

            var saved = MauiSessionPersistence.LoadTokens();
            if (saved == null)
            {
                LastRestoreError = "No saved tokens on disk.";
                return false;
            }

            string? setError = null;
            try
            {
                await _supabaseClient.Auth.SetSession(saved.AccessToken, saved.RefreshToken);
            }
            catch (Exception ex)
            {
                setError = ex.Message;
            }

            if (_supabaseClient.Auth.CurrentUser == null)
            {
                try
                {
                    await _supabaseClient.Auth.RefreshSession();
                }
                catch (Exception ex)
                {
                    try
                    {
                        await _supabaseClient.Auth.RefreshToken(saved.AccessToken, saved.RefreshToken);
                    }
                    catch (Exception ex2)
                    {
                        LastRestoreError = $"Set: {setError ?? "null"} | Refresh: {ex.Message} | RefreshToken: {ex2.Message}";
                        return false;
                    }
                }
            }

            var activeSession = _supabaseClient.Auth.CurrentSession;
            if (_supabaseClient.Auth.CurrentUser != null)
            {
                if (activeSession != null)
                {
                    PersistSessionTokens(activeSession);
                    await TryConnectRealtimeAsync(activeSession.AccessToken);
                    _wishlist.Refresh();
                }
                return true;
            }

            LastRestoreError = $"User still null. Set err: {setError ?? "none"}";
            return false;
        }
        catch (Exception ex)
        {
            LastRestoreError = ex.Message;
            return false;
        }
        finally
        {
            _restoreLock.Release();
        }
    }

    public async Task SignOutAsync()
    {
        MauiSessionPersistence.ClearTokens();
        try
        {
            _supabaseClient.Realtime.Disconnect();
        }
        catch
        {
        }

        try
        {
            await _supabaseClient.Auth.SignOut();
        }
        catch
        {
        }

        // Drop the signed-out user's wishlist from memory immediately.
        _wishlist.Refresh();
    }

    private async Task TryConnectRealtimeAsync(string? accessToken)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(accessToken))
            {
                _supabaseClient.Realtime.SetAuth(accessToken);
            }
            _supabaseClient.Realtime.ConnectAsync();
        }
        catch
        {
            // Don't fail auth restoration if Realtime WebSocket isn't reachable
        }
        await Task.CompletedTask;
    }

    private static void PersistSessionTokens(Session session)
    {
        var accessToken = !string.IsNullOrWhiteSpace(session.AccessToken)
            ? session.AccessToken
            : MauiSessionPersistence.LoadTokens()?.AccessToken;

        var refreshToken = !string.IsNullOrWhiteSpace(session.RefreshToken)
            ? session.RefreshToken
            : MauiSessionPersistence.LoadTokens()?.RefreshToken;

        if (!string.IsNullOrWhiteSpace(accessToken) && !string.IsNullOrWhiteSpace(refreshToken))
        {
            MauiSessionPersistence.SaveTokens(accessToken, refreshToken);
        }
    }
}