using ClipForge.Core.Abstractions;
using ClipForge.Core.Pipeline;
using Microsoft.Extensions.Options;

namespace ClipForge.Infrastructure.Video;

/// <summary>
/// Fixed-camera podcasts: the speaker always sits at the same place, so the crop center comes from
/// <c>Pipeline:SubjectCenterX</c>. Real face detection is a separate locator (needs a vision package; not added yet).
/// </summary>
public sealed class FixedSubjectLocator(IOptions<PipelineOptions> options) : ISubjectLocator
{
    public Task<double?> LocateAsync(string sourcePath, TimeSpan start, TimeSpan end, CancellationToken cancellationToken) =>
        Task.FromResult(options.Value.SubjectCenterX is { } x && double.IsFinite(x) ? Math.Clamp(x, 0, 1) : (double?)null);
}
