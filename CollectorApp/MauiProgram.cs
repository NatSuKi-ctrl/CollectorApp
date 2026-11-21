using CollectorApp.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.LifecycleEvents;
using MudBlazor.Services;
using Supabase;

#if WINDOWS
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using WinRT.Interop;
#endif

namespace CollectorApp;

public static class MauiProgram
{
#if WINDOWS
    private static bool _titleBarConfigured = false;

    private const int DWMWA_BORDER_COLOR = 34;
    private const uint DWMWA_COLOR_NONE = 0xFFFFFFFE;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int attr,
        ref uint attrValue,
        int attrSize);

    private static void ApplyDarkWindowBorder(IntPtr hWnd)
    {
        try
        {
            // Option A: Hide the DWM window border completely
            uint none = DWMWA_COLOR_NONE;
            _ = DwmSetWindowAttribute(hWnd, DWMWA_BORDER_COLOR, ref none, sizeof(uint));

            // Option B (fallback if needed): Dark #0A0A0A in COLORREF (0x00BBGGRR)
            // uint darkColorRef = 0x000A0A0A;
            // _ = DwmSetWindowAttribute(hWnd, DWMWA_BORDER_COLOR, ref darkColorRef, sizeof(uint));
        }
        catch
        {
            // Ignore on older Windows versions that don't support DWMWA_BORDER_COLOR
        }
    }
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
        ApplyDarkWindowBorder(hWnd);

        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hWnd);
        AppWindow appWindow = AppWindow.GetFromWindowId(windowId);

        if (AppWindowTitleBar.IsCustomizationSupported())
        {
            var titleBar = appWindow.TitleBar;
            titleBar.ExtendsContentIntoTitleBar = true;
            titleBar.PreferredHeightOption = TitleBarHeightOption.Collapsed;

            var darkBg = Windows.UI.Color.FromArgb(255, 10, 10, 10);
            var lightFg = Windows.UI.Color.FromArgb(255, 255, 255, 255);
            var hoverBg = Windows.UI.Color.FromArgb(255, 35, 35, 35);

            titleBar.BackgroundColor = darkBg;
            titleBar.InactiveBackgroundColor = darkBg;
            titleBar.ButtonBackgroundColor = darkBg;
            titleBar.ButtonInactiveBackgroundColor = darkBg;
            titleBar.ButtonHoverBackgroundColor = hoverBg;

            titleBar.ForegroundColor = lightFg;
            titleBar.ButtonForegroundColor = lightFg;
            titleBar.ButtonInactiveForegroundColor = lightFg;
            titleBar.ButtonHoverForegroundColor = lightFg;
        }

        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = true;

            var displayArea = DisplayArea.GetFromWindowId(windowId, DisplayAreaFallback.Primary);
            var workArea = displayArea.WorkArea;

            appWindow.MoveAndResize(new RectInt32(
                workArea.X,
                workArea.Y,
                workArea.Width,
                workArea.Height
            ));
        }
    }
#endif
}