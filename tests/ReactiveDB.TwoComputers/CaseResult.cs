// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json.Serialization;

namespace ReactiveDB.TwoComputers;

/// <summary>Records a case outcome, duration and measurements.</summary>
/// <param name="Name">Case identifier and title.</param>
/// <param name="Status">Passed, failed or not run.</param>
/// <param name="DurationMs">Case duration in milliseconds.</param>
/// <param name="Evidence">Observations or error details.</param>
/// <param name="Measurements">Named numeric observations.</param>
internal sealed record CaseResult(string Name, string Status, double DurationMs, string Evidence, Dictionary<string, double> Measurements)
{
    /// <summary>Outcome when both participants finish the scenario successfully.</summary>
    internal const string Passed = "passed";

    /// <summary>Outcome when at least one participant detects a failure.</summary>
    internal const string Failed = "failed";

    /// <summary>Outcome when the scenario cannot be exercised.</summary>
    internal const string NotRun = "not run";

    /// <summary>Gets whether either participant must end the run after this result.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AbortRun { get; init; }

    /// <summary>Combines evidence from the checker and host.</summary>
    /// <param name="check">Checker case result.</param>
    /// <param name="host">Host participant.</param>
    /// <returns>The combined outcome.</returns>
    /// <exception cref="InvalidDataException">The host reported a different case.</exception>
    internal static CaseResult Combine(CaseResult check, CaseResult host)
    {
        if (check.Name != host.Name)
        {
            throw new InvalidDataException($"Expected host result for {check.Name}, received {host.Name}.");
        }

        var abort = check.AbortRun || host.AbortRun;
        var status = check.Status == Passed && host.Status == Passed ? Passed : NotRun;
        if (abort || !IsKnownNonFailure(check.Status) || !IsKnownNonFailure(host.Status))
        {
            status = Failed;
        }

        var measurements = new Dictionary<string, double>(check.Measurements, StringComparer.Ordinal);
        foreach (var (key, value) in host.Measurements)
        {
            measurements.Add($"host.{key}", value);
        }

        var evidence = $"Checker: {check.Evidence} | Host: {host.Evidence}";
        return new(check.Name, status, Math.Max(check.DurationMs, host.DurationMs), evidence, measurements) { AbortRun = abort };
    }

    /// <summary>Recognizes the two statuses that do not report a failure.</summary>
    /// <param name="status">Status received from the participant.</param>
    /// <returns>Whether the status is passed or not run.</returns>
    private static bool IsKnownNonFailure(string status) => status is Passed or NotRun;
}
