namespace ClipForge.Infrastructure.Publishing;

/// <summary>Uploads one file as a PRIVATE YouTube video and returns its id. There is no way to ask for another privacy.</summary>
public interface IYouTubeUploader
{
    Task<string> UploadPrivateAsync(string videoPath, string title, string description, IReadOnlyList<string> tags, CancellationToken cancellationToken);
}
