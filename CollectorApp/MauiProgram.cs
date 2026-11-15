using CollectorApp.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.Hosting;
using MudBlazor.Services;
using Supabase;

namespace CollectorApp;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        builder.Services.AddMauiBlazorWebView();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif
        builder.Services.AddMudServices(config =>
        {
            config.SnackbarConfiguration.PositionClass = MudBlazor.Defaults.Classes.Position.BottomRight;
            config.SnackbarConfiguration.PreventDuplicates = true;
            config.SnackbarConfiguration.ShowCloseIcon = true;
            config.SnackbarConfiguration.VisibleStateDuration = 4000;
        });
        
        string supabaseUrl = "https://wvpeugmyentdcemmubpp.supabase.co";
        string supabaseAnonKey = "sb_publishable_Z87cbeULQI61x-epLrdBIA_Z26sLGxp";
        
        builder.Services.AddSingleton(sp =>
        {
            var options = new SupabaseOptions
            {
                AutoRefreshToken = true,
                AutoConnectRealtime = true
            };
            
            var client = new Supabase.Client(supabaseUrl, supabaseAnonKey, options);
            Task.Run(async () => await client.InitializeAsync()).Wait();
            return client;
        });

        builder.Services.AddScoped<AuthService>();
        builder.Services.AddScoped<CameraService>();
        builder.Services.AddScoped<PortfolioService>(); // HaoCame Added this Yurr, dis for portfolio duhhh
        builder.Services.AddSingleton<WindowService>();
        builder.Services.AddSingleton<WishlistService>(); // for wishlist service

        return builder.Build();
    }
}