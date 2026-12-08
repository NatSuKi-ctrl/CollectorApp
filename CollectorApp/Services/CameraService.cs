using Microsoft.Maui.Media;
using Microsoft.Maui.Storage;

namespace CollectorApp.Services;

public class CameraService
{
    private const long MaxUploadBytes = 5 * 1024 * 1024; // keep in sync with the bucket limit

    private readonly Supabase.Client _supabaseClient;

    public CameraService(Supabase.Client supabaseClient)
    {
        _supabaseClient = supabaseClient;
    }

    public async Task<string?> CaptureAndUploadItemPhotoAsync()
    {
        if (!MediaPicker.Default.IsCaptureSupported)
            return null;

        // Storage policies only allow writes under items/<your user id>/
        var userId = _supabaseClient.Auth.CurrentUser?.Id;
        if (!Guid.TryParse(userId, out var uid))
            return null;

        FileResult photo = await MediaPicker.Default.CapturePhotoAsync();
        if (photo == null)
            return null;

        var extension = Path.GetExtension(photo.FileName)?.ToLowerInvariant();
        var contentType = extension switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            _ => null
        };
        if (contentType is null)
            return null;

        using Stream stream = await photo.OpenReadAsync();
        using MemoryStream memoryStream = new MemoryStream();
        await stream.CopyToAsync(memoryStream);
        byte[] fileBytes = memoryStream.ToArray();

        if (fileBytes.Length == 0 || fileBytes.Length > MaxUploadBytes)
            return null;

        var storagePath = $"items/{uid}/{Guid.NewGuid():N}{extension}";
        var bucket = _supabaseClient.Storage.From("item-images");

        await bucket.Upload(fileBytes, storagePath, new Supabase.Storage.FileOptions
        {
            ContentType = contentType,
            Upsert = false
        });

        return bucket.GetPublicUrl(storagePath);
    }
}