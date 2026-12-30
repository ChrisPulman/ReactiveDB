// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReactiveDB.TwoComputers;

/// <summary>Writes companion JSON and Markdown evidence for a checker run.</summary>
/// <param name="startedUtc">Checker start time.</param>
/// <param name="sameComputerAllowed">Whether the development override is enabled.</param>
internal sealed partial class AcceptanceReport(DateTimeOffset startedUtc, bool sameComputerAllowed)
{
    /// <summary>Time allowed for both report writes.</summary>
    private static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Gets the time at which the checker started.</summary>
    public DateTimeOffset StartedUtc { get; } = startedUtc;

    /// <summary>Gets whether the command allowed a development run.</summary>
    public bool SameComputerAllowed { get; } = sameComputerAllowed;

    /// <summary>Gets whether both endpoints reported the same machine name.</summary>
    public bool IsSameComputer => Checker is not null && Host is not null
        && StringComparer.OrdinalIgnoreCase.Compare(Checker.Machine, Host.Machine) == 0;

    /// <summary>Gets or sets the checker metadata.</summary>
    public Participant? Checker { get; set; }

    /// <summary>Gets or sets the host metadata.</summary>
    public Participant? Host { get; set; }

    /// <summary>Gets or sets any error that stopped the overall run.</summary>
    public string? Error { get; set; }

    /// <summary>Gets the accumulated case results in execution order.</summary>
    public List<CaseResult> Cases { get; } = [];

    /// <summary>Formats evidence for a single console or Markdown line.</summary>
    /// <param name="value">Value being processed.</param>
    /// <returns>The one-line text.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string OneLine(string value) => value.Replace('\r', ' ').Replace('\n', ' ');

    /// <summary>Checks whether the report contains a successful, complete run.</summary>
    /// <param name="expectedCases">Number of registered cases.</param>
    /// <returns>Whether the checker may return success.</returns>
    internal bool Succeeded(int expectedCases) => Error is null && Checker is not null && Host is not null
        && (SameComputerAllowed || !IsSameComputer) && expectedCases > 0 && Cases.Count == expectedCases
        && Cases.TrueForAll(static result => result.Status == CaseResult.Passed && !result.AbortRun);

    /// <summary>Writes both reports using the requested base path.</summary>
    /// <param name="reportPath">Requested path for the evidence files.</param>
    /// <returns>A task that completes after writing both reports.</returns>
    internal async Task WriteAsync(string reportPath)
    {
        var markdownPath = Path.ChangeExtension(reportPath, ".md");

        if (string.Equals(markdownPath, reportPath, StringComparison.OrdinalIgnoreCase))
        {
            reportPath = Path.ChangeExtension(reportPath, ".json");
        }

        _ = Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath))!);
        using var deadline = new CancellationTokenSource(WriteTimeout);
        await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(this, ReportJson.Default.AcceptanceReport), deadline.Token).ConfigureAwait(false);
        await File.WriteAllTextAsync(markdownPath, BuildMarkdown(), deadline.Token).ConfigureAwait(false);
    }

    /// <summary>Writes an endpoint row when peer metadata is available.</summary>
    /// <param name="markdown">Destination builder.</param>
    /// <param name="role">Participant role label.</param>
    /// <param name="participant">Participant metadata, when available.</param>
    private static void AppendParticipant(StringBuilder markdown, string role, Participant? participant)
    {
        if (participant is not null)
        {
            _ = markdown.Append($"| {role} | {Cell(participant.Machine)} | {Cell(participant.OperatingSystem)} | {Cell(participant.Runtime)} | ")
                .AppendLine($"{Cell(participant.GitRevision)} | {Cell(participant.LocalAddress)} | {Cell(participant.RemoteAddress)} |");
        }
    }

    /// <summary>Escapes Markdown table separators in a single cell.</summary>
    /// <param name="value">Value being processed.</param>
    /// <returns>The escaped cell text.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string Cell(string value) => OneLine(value).Replace("|", "\\|", StringComparison.Ordinal);

    /// <summary>Builds the human-readable companion report.</summary>
    /// <returns>The rendered Markdown report.</returns>
    private string BuildMarkdown()
    {
        var markdown = new StringBuilder();
        _ = markdown.AppendLine("# ReactiveDB two-computer acceptance")
            .AppendLine()
            .AppendLine(CultureInfo.InvariantCulture, $"Started {StartedUtc:O}.")
            .AppendLine($"Same computer: **{IsSameComputer}**. Development override: **{SameComputerAllowed}**.");

        if (Error is not null)
        {
            _ = markdown.AppendLine($"Run error: {Cell(Error)}");
        }

        _ = markdown.AppendLine()
            .AppendLine("| Role | Machine | Operating system | Runtime | Git revision | Local address | Remote address |")
            .AppendLine("| --- | --- | --- | --- | --- | --- | --- |");
        AppendParticipant(markdown, "Checker", Checker);
        AppendParticipant(markdown, "Host", Host);
        _ = markdown.AppendLine()
            .AppendLine("| Case | Result | Duration (ms) | Measurements and evidence |")
            .AppendLine("| --- | --- | ---: | --- |");

        foreach (var result in Cases)
        {
            var values = new List<string>(result.Measurements.Count);
            foreach (var (name, value) in result.Measurements)
            {
                values.Add(string.Create(CultureInfo.InvariantCulture, $"{name}={value:G6}"));
            }

            var evidence = Cell($"{result.Evidence} {string.Join(", ", values)}");
            _ = markdown.AppendLine(CultureInfo.InvariantCulture, $"| {Cell(result.Name)} | {result.Status} | {result.DurationMs:F1} | {evidence} |");
        }

        return markdown.ToString();
    }

    /// <summary>Generated JSON contract for the report's web-style property names and indentation.</summary>
    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true)]
    [JsonSerializable(typeof(AcceptanceReport))]
    internal sealed partial class ReportJson : JsonSerializerContext;
}
