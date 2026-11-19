using CollectorApp.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.LifecycleEvents;
using MudBlazor.Services;
using Supabase;

#if WINDOWS
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using WinRT.Interop;
#endif

namespace CollectorApp;

public static class MauiProgram
{
#if WINDOWS
    private static bool _titleBarConfigured = false;
#endif

    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            })
            .ConfigureLifecycleEvents(events =>
            {
#if WINDOWS
                events.AddWindows(windows => windows.OnWindowCreated(window =>
                {
                    if (window is Microsoft.UI.Xaml.Window nativeWindow)
                    {
                        nativeWindow.ExtendsContentIntoTitleBar = true;
                        nativeWindow.Activated += OnWindowActivated;
                    }
                }));
#endif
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
            _ = Task.Run(async () =>
            {
                try
                {
                    await client.InitializeAsync();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Supabase init error: {ex.Message}");
                }
            });
            return client;
        });

        builder.Services.AddScoped<AuthService>();
        builder.Services.AddScoped<CameraService>();
        builder.Services.AddScoped<PortfolioService>();
        builder.Services.AddSingleton<WindowService>();
        builder.Services.AddSingleton<WishlistService>();

        return builder.Build();
    }

#if WINDOWS
    private static void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (sender is not Microsoft.UI.Xaml.Window nativeWindow)
            return;

        if (args.WindowActivationState != WindowActivationState.Deactivated)
        {
            var windowService = IPlatformApplication.Current?.Services.GetService<WindowService>();
            windowService?.NotifyRestored();
        }

        if (_titleBarConfigured)
            return;

        _titleBarConfigured = true;

        IntPtr hWnd = WindowNative.GetWindowHandle(nativeWindow);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hWnd);
        AppWindow appWindow = AppWindow.GetFromWindowId(windowId);

        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.Maximize();
        }

        if (AppWindowTitleBar.IsCustomizationSupported())
        {
            appWindow.TitleBar.ExtendsContentIntoTitleBar = true;
            appWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Collapsed;
        }
    }
#endif
}