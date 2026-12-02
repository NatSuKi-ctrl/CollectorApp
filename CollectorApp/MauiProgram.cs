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

    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;

    private const long WS_BORDER = 0x00800000L;
    private const long WS_DLGFRAME = 0x00400000L;
    private const long WS_EX_WINDOWEDGE = 0x00000100L;
    private const long WS_EX_CLIENTEDGE = 0x00000200L;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;

    private const int DWMWA_BORDER_COLOR = 34;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int attr,
        ref uint attrValue,
        int attrSize);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int X,
        int Y,
        int cx,
        int cy,
        uint uFlags);

    private static void RemoveWhiteWindowBorder(IntPtr hWnd)
    {
        try
        {
            long style = GetWindowLongPtr(hWnd, GWL_STYLE).ToInt64();
            style &= ~(WS_BORDER | WS_DLGFRAME);
            SetWindowLongPtr(hWnd, GWL_STYLE, new IntPtr(style));

            long exStyle = GetWindowLongPtr(hWnd, GWL_EXSTYLE).ToInt64();
            exStyle &= ~(WS_EX_WINDOWEDGE | WS_EX_CLIENTEDGE);
            SetWindowLongPtr(hWnd, GWL_EXSTYLE, new IntPtr(exStyle));

            SetWindowPos(
                hWnd,
                IntPtr.Zero,
                0,
                0,
                0,
                0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);

            // COLORREF format: 0x00BBGGRR for #0A0A0A
            uint darkColorRef = 0x000A0A0A;
            _ = DwmSetWindowAttribute(hWnd, DWMWA_BORDER_COLOR, ref darkColorRef, sizeof(uint));
        }
        catch
        {
            // Ignore on unsupported OS versions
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
        
        builder.Services.AddSingleton(provider =>
        {
            var options = new SupabaseOptions
            {
                AutoRefreshToken = true,
                AutoConnectRealtime = true,
                SessionHandler = new MauiSessionPersistence()
            };

            var client = new Supabase.Client(supabaseUrl, supabaseAnonKey, options);
            client.Auth.LoadSession();
            return client;
        });

        builder.Services.AddScoped<AuthService>();
        builder.Services.AddScoped<CameraService>();
        builder.Services.AddScoped<PortfolioService>();
        builder.Services.AddSingleton<WindowService>();
        builder.Services.AddSingleton<WishlistService>();
        builder.Services.AddScoped<CollectorApp.Services.ProfileService>();
        builder.Services.AddSingleton<CurrencyService>();
        builder.Services.AddSingleton<PriceAutoRefreshService>();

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

        RemoveWhiteWindowBorder(hWnd);
    }
#endif
}