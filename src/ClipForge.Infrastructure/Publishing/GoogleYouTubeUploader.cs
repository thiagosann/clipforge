using ClipForge.Core.Abstractions;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Services;
using Google.Apis.Upload;
using Google.Apis.Util.Store;
using Google.Apis.YouTube.v3;
using Google.Apis.YouTube.v3.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClipForge.Infrastructure.Publishing;

/// <summary>
/// YouTube Data API v3 with the person's own OAuth login (scope youtube.upload only). The first run opens the browser
/// to log in; the refresh token is saved in <see cref="YouTubeOptions.TokenFolder"/>. Privacy is hard-coded to private.
/// </summary>
public sealed class GoogleYouTubeUploader(IOptions<YouTubeOptions> options, ILogger<GoogleYouTubeUploader> logger) : IYouTubeUploader
{
    internal const string Privacy = "private";
    private readonly YouTubeOptions _options = options.Value;
    private YouTubeService? _service;

    public async Task<string> UploadPrivateAsync(string videoPath, string title, string description, IReadOnlyList<string> tags, CancellationToken cancellationToken)
    {
        var service = _service ??= await CreateServiceAsync(cancellationToken);

        var video = new Google.Apis.YouTube.v3.Data.Video
        {
            Snippet = new VideoSnippet { Title = title, Description = description, Tags = tags.ToList(), CategoryId = _options.CategoryId },
            Status = new VideoStatus { PrivacyStatus = Privacy, SelfDeclaredMadeForKids = false }
        };

        await using var stream = File.OpenRead(videoPath);
        var insert = service.Videos.Insert(video, "snippet,status", stream, "video/*");
        var progress = await insert.UploadAsync(cancellationToken);
        if (progress.Status != UploadStatus.Completed)
            throw new PipelineException($"YouTube upload failed for {Path.GetFileName(videoPath)}: {progress.Exception?.Message ?? progress.Status.ToString()}");

        logger.LogInformation("Uploaded {File} to YouTube as private video {Id}", Path.GetFileName(videoPath), insert.ResponseBody.Id);
        return insert.ResponseBody.Id;
    }

    private async Task<YouTubeService> CreateServiceAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_options.ClientSecretsPath))
            throw new PipelineException(
                $"YouTube: arquivo do cliente OAuth não encontrado em {_options.ClientSecretsPath}. Baixe o JSON de um cliente 'App para computador' no Google Cloud Console e salve nesse caminho.");

        await using var secrets = File.OpenRead(_options.ClientSecretsPath);
        var credential = await GoogleWebAuthorizationBroker.AuthorizeAsync(
            (await GoogleClientSecrets.FromStreamAsync(secrets, cancellationToken)).Secrets,
            [YouTubeService.Scope.YoutubeUpload],
            "clipforge",
            cancellationToken,
            new FileDataStore(_options.TokenFolder, fullPath: true));

        return new YouTubeService(new BaseClientService.Initializer { HttpClientInitializer = credential, ApplicationName = "ClipForge" });
    }
}
