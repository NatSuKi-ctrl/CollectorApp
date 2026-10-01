using Microsoft.Maui.Media;
using Microsoft.Maui.Storage;

namespace CollectorApp.Services;

public class CameraService
{
    private readonly Supabase.Client _supabaseClient;

    public CameraService(Supabase.Client supabaseClient)
    {
        _supabaseClient = supabaseClient;
    }

    public async Task<string?> CaptureAndUploadItemPhotoAsync()
    {
        if (!MediaPicker.Default.IsCaptureSupported)
            return null;

        FileResult photo = await MediaPicker.Default.CapturePhotoAsync();
        if (photo == null) 
            return null;

        string fileName = $"{Guid.NewGuid()}{Path.GetExtension(photo.FileName)}";

        using Stream stream = await photo.OpenReadAsync();
        using MemoryStream memoryStream = new MemoryStream();
        await stream.CopyToAsync(memoryStream);
        byte[] fileBytes = memoryStream.ToArray();

        // Upload directly to Supabase storage bucket 'item-images'
        await _supabaseClient.Storage
            .From("item-images")
            .Upload(fileBytes, fileName);

        // Get public URL
        return _supabaseClient.Storage
            .From("item-images")
            .GetPublicUrl(fileName);
    }
}