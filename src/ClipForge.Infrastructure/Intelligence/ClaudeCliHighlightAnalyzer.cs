using System.Text;
using ClipForge.Core.Abstractions;
using ClipForge.Core.Models;
using CliWrap;
using CliWrap.Buffered;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClipForge.Infrastructure.Intelligence;

/// <summary>
/// Choosing the clips automatically with no API credit: runs the Claude Code CLI in print mode (<c>claude -p</c>),
/// which uses the login of the person's own Claude subscription (Pro/Max). The prompt is the same one the manual mode writes;
/// the raw answer is saved as <c>highlights.json</c> (so a failed run can be fixed by hand) and goes through the same validation.
/// Meant for personal use on the machine where the person is logged in to Claude Code; a multi-user product must use the API.
/// </summary>
public sealed class ClaudeCliHighlightAnalyzer(
    IOptions<ClaudeOptions> options,
    ILogger<ClaudeCliHighlightAnalyzer> logger) : IHighlightAnalyzer
{
    private const int Attempts = 2;
    private readonly ClaudeOptions _options = options.Value;

    public async Task<HighlightAnalysis> AnalyzeAsync(Transcript transcript, int highlightCount, string outputDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transcript);
        var highlightsPath = Path.Combine(outputDirectory, ManualHighlightAnalyzer.HighlightsFileName);
        var validator = new HighlightValidator(_options, logger);

        // A highlights.json that is already there (hand-fixed or from an earlier run) wins: no new call, no new usage.
        if (File.Exists(highlightsPath))
        {
            logger.LogInformation("Using the existing {File}", highlightsPath);
            return Build(validator, ManualHighlightAnalyzer.Parse(await File.ReadAllTextAsync(highlightsPath, cancellationToken)), transcript, highlightCount);
        }

        var prompt = ManualHighlightAnalyzer.BuildPromptDocument(_options, transcript, highlightCount);
        await File.WriteAllTextAsync(Path.Combine(outputDirectory, ManualHighlightAnalyzer.PromptFileName), prompt, new UTF8Encoding(false), cancellationToken);

        PipelineException? last = null;
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            var answer = await RunClaudeAsync(prompt, attempt, cancellationToken);
            await File.WriteAllTextAsync(highlightsPath, answer, new UTF8Encoding(false), cancellationToken);
            try
            {
                return Build(validator, ManualHighlightAnalyzer.Parse(answer), transcript, highlightCount);
            }
            catch (PipelineException ex)
            {
                last = ex;
                File.Delete(highlightsPath); // do not keep a bad answer around: the next run would reuse it
                logger.LogWarning("Claude answer rejected on attempt {Attempt}/{Max}: {Reason}", attempt, Attempts, ex.Message);
            }
        }
        throw new PipelineException($"Claude (CLI) did not return usable highlights after {Attempts} attempts. Last problem: {last?.Message}", last);
    }

    private HighlightAnalysis Build(HighlightValidator validator, HighlightResponseDto dto, Transcript transcript, int highlightCount)
    {
        var highlights = validator.Validate(dto, transcript.Duration, highlightCount);
        if (highlights.Count == 0)
            throw new PipelineException("No usable highlights after validation (check the log for the reasons).");
        return new HighlightAnalysis(highlights, $"claude (cli{(string.IsNullOrWhiteSpace(_options.CliModel) ? "" : ": " + _options.CliModel)})", 0, 0);
    }

    private async Task<string> RunClaudeAsync(string prompt, int attempt, CancellationToken cancellationToken)
    {
        // Neutral working folder: no project CLAUDE.md or files may leak into the answer.
        var workDir = Path.Combine(Path.GetTempPath(), "clipforge-claude");
        Directory.CreateDirectory(workDir);

        var args = new List<string> { "-p", "--no-session-persistence", "--disable-slash-commands", "--tools", "", "--output-format", "text" };
        if (!string.IsNullOrWhiteSpace(_options.CliModel)) { args.Add("--model"); args.Add(_options.CliModel); }

        logger.LogInformation("Asking Claude ({Exe} -p) to pick the clips, attempt {Attempt}/{Max}; this can take a few minutes", _options.CliExecutable, attempt, Attempts);

        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(_options.CliTimeoutMinutes));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        BufferedCommandResult result;
        try
        {
            result = await Cli.Wrap(_options.CliExecutable)
                .WithArguments(args)
                .WithWorkingDirectory(workDir)
                // An API key in the environment would make the CLI bill the API instead of the subscription (and fail here, with no credit).
                .WithEnvironmentVariables(e => e.Set("ANTHROPIC_API_KEY", null).Set("ANTHROPIC_AUTH_TOKEN", null))
                .WithStandardInputPipe(PipeSource.FromString(prompt, new UTF8Encoding(false)))
                .WithValidation(CommandResultValidation.None)
                .ExecuteBufferedAsync(Encoding.UTF8, Encoding.UTF8, linked.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new PipelineException($"Claude (CLI) took more than {_options.CliTimeoutMinutes} minutes.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new PipelineException($"Could not start '{_options.CliExecutable}'. Install Claude Code and log in with your plan (run 'claude' once), or set Claude:CliExecutable to its full path.", ex);
        }

        if (result.ExitCode != 0)
        {
            var detail = string.IsNullOrWhiteSpace(result.StandardError) ? result.StandardOutput : result.StandardError;
            throw new PipelineException($"Claude (CLI) exited with code {result.ExitCode}: {Truncate(detail, 400)}");
        }
        if (string.IsNullOrWhiteSpace(result.StandardOutput))
            throw new PipelineException("Claude (CLI) returned an empty answer.");
        return result.StandardOutput;
    }

    private static string Truncate(string text, int max) => text.Length <= max ? text.Trim() : text[..max].Trim() + "…";
}
