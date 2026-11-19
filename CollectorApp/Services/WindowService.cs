#if WINDOWS
using Microsoft.UI;
using Microsoft.UI.Windowing;
using WinRT.Interop;
#endif

namespace CollectorApp.Services;

public class WindowService
{
    public int Width { get; set; }
    public int Height { get; set; }
    public event Action? OnResize;
    public event Action? OnWindowRestored;

    public bool IsWindows =>
#if WINDOWS
        true;
#else
        false;
#endif

    public void UpdateDimensions(int width, int height)
    {
        Width = width;
        Height = height;
        OnResize?.Invoke();
    }

    public void NotifyRestored()
    {
        OnWindowRestored?.Invoke();
    }

    public async Task MinimizeWindowAsync()
    {
#if WINDOWS
        await Task.Delay(140);

        var appWindow = GetCurrentAppWindow();
        if (appWindow?.Presenter is OverlappedPresenter presenter)
        {
            presenter.Minimize();
        }
#endif
    }

    public async Task CloseWindowAsync()
    {
#if WINDOWS
        await Task.Delay(160);
        Application.Current?.Quit();
#endif
    }

#if WINDOWS
    private AppWindow? GetCurrentAppWindow()
    {
        var window = Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView as Microsoft.UI.Xaml.Window;
        if (window == null) return null;

        IntPtr hWnd = WindowNative.GetWindowHandle(window);
        WindowId windowId = Win32Interop.GetWindowIdFromWindow(hWnd);
        return AppWindow.GetFromWindowId(windowId);
    }
#endif
}