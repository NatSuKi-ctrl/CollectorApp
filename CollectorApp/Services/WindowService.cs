namespace CollectorApp.Services;

public class WindowService
{
    public int Width { get; set; }
    public int Height { get; set; }
    public event Action? OnResize;

    public void UpdateDimensions(int width, int height)
    {
        Width = width;
        Height = height;
        OnResize?.Invoke();
    }
}