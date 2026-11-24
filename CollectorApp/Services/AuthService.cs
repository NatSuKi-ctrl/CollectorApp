using Supabase.Gotrue;

namespace CollectorApp.Services;

public class AuthService
{
    private readonly Supabase.Client _supabaseClient;

    public AuthService(Supabase.Client supabaseClient)
    {
        _supabaseClient = supabaseClient;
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
            var session = await _supabaseClient.Auth.SignIn(email, password);
            if (session?.User != null)
            {
                return (true, string.Empty);
            }
            return (false, "Invalid credentials.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task SignOutAsync()
    {
        await _supabaseClient.Auth.SignOut();
    }
}