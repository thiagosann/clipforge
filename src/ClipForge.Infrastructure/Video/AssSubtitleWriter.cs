using System.Globalization;
using System.Text;
using ClipForge.Core.Models;

namespace ClipForge.Infrastructure.Video;

/// <summary>
/// Writes an Advanced SubStation (.ass) file: unlike .srt it carries its own styling, so the burned-in
/// captions look the same on every machine (big bold text, thick outline, placed in the lower-middle third).
/// </summary>
internal static class AssSubtitleWriter
{
    public static async Task WriteAsync(string path, IReadOnlyList<SubtitleCue> cues, FfmpegOptions options, CancellationToken cancellationToken)
    {
        var sb = new StringBuilder();
        sb.AppendLine("[Script Info]");
        sb.AppendLine("ScriptType: v4.00+");
        sb.AppendLine(CultureInfo.InvariantCulture, $"PlayResX: {options.OutputWidth}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"PlayResY: {options.OutputHeight}");
        sb.AppendLine("WrapStyle: 0");
        sb.AppendLine();
        sb.AppendLine("[V4+ Styles]");
        sb.AppendLine("Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding");
        // White text, black outline, bottom-center (2) raised to ~30% from the bottom, above platform UI overlays.
        sb.AppendLine(CultureInfo.InvariantCulture,
            $"Style: Default,{options.SubtitleFont},{options.SubtitleFontSize},&H00FFFFFF,&H0000FFFF,&H00000000,&H64000000,-1,0,0,0,100,100,0,0,1,6,2,2,60,60,{options.OutputHeight * 3 / 10},1");
        sb.AppendLine();
        sb.AppendLine("[Events]");
        sb.AppendLine("Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text");

        foreach (var cue in cues)
        {
            // Small pop-in animation: scale 80% -> 100% in 80 ms.
            var text = @"{\fscx80\fscy80\t(0,80,\fscx100\fscy100)}" + Escape(cue.Text.ToUpperInvariant());
            sb.AppendLine(CultureInfo.InvariantCulture, $"Dialogue: 0,{Format(cue.Start)},{Format(cue.End)},Default,,0,0,0,,{text}");
        }

        await File.WriteAllTextAsync(path, sb.ToString(), new UTF8Encoding(false), cancellationToken);
    }

    // ASS uses H:MM:SS.cc (centiseconds).
    private static string Format(TimeSpan t) =>
        string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}.{t.Milliseconds / 10:00}");

    private static string Escape(string text) =>
        text.Replace("\\", "\\\\").Replace("{", "(").Replace("}", ")").Replace("\r", "").Replace("\n", "\\N");
}
