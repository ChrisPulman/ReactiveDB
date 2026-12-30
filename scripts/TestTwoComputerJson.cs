#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:package Microsoft.Testing.Extensions.CodeCoverage
#:package TUnit
#:project ../tests/ReactiveDB.TwoComputers/ReactiveDB.TwoComputers.csproj
#:property TreatWarningsAsErrors=true

using System.Text.Json;
using ReactiveDB.Sync;
using ReactiveDB.TwoComputers;

namespace ReactiveDB.Verification;

/// <summary>Verifies the JSON formats exchanged by the managed and native acceptance runners.</summary>
public sealed class TestTwoComputerJson
{
    /// <summary>Preserves the casing and representation of a coordination message in both directions.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task PublicFileUsesTheExistingWireFormatAsync()
    {
        const string Content = "AQID";
        const string Wire = """{"Content":"AQID","Sha256":"digest"}""";
        var contract = ControlJson.Message<PublicFile>();
        var file = new PublicFile(Convert.FromBase64String(Content), "digest");
        await Assert.That(JsonSerializer.Serialize(file, contract)).IsEqualTo(Wire);
        var decoded = JsonSerializer.Deserialize(Wire, contract);
        await Assert.That(decoded?.Sha256).IsEqualTo("digest");
        await Assert.That(Convert.ToBase64String(decoded?.Content ?? [])).IsEqualTo(Content);
    }

    /// <summary>Preserves the bytes hashed to compare the two replicas.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SyncSnapshotUsesTheExistingHashInputAsync()
    {
        const int Clock = 2;
        const string Wire = """{"History":[{"Replica":"00000000-0000-0000-0000-000000000000","Sequence":1,"Clock":2,"""
            + "\"Key\":\"part\",\"Value\":null,\"Deleted\":true,\"Id\":\"00000000000000000000000000000000:1\"}],\"Content\":[]}";
        var snapshot = new StorageCases.SyncSnapshot([new SyncChange(Guid.Empty, 1, Clock, "part", null, true)], []);
        await Assert.That(JsonSerializer.Serialize(snapshot, StorageCases.StorageCaseJson.Default.SyncSnapshot)).IsEqualTo(Wire);
    }

    /// <summary>Preserves the casing and indentation of the checker report.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ReportUsesTheExistingJsonFormatAsync()
    {
        var report = new AcceptanceReport(DateTimeOffset.UnixEpoch, true);
        var json = JsonSerializer.Serialize(report, AcceptanceReport.ReportJson.Default.AcceptanceReport);
        const string Expected = """
            {
              "startedUtc": "1970-01-01T00:00:00+00:00",
              "sameComputerAllowed": true,
              "isSameComputer": false,
              "checker": null,
              "host": null,
              "error": null,
              "cases": []
            }
            """;
        await Assert.That(json).IsEqualTo(Expected.ReplaceLineEndings());
    }

    /// <summary>Verifies that a canceled case retains control until its cleanup finishes.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task DeadlineWaitsForCleanupAsync()
    {
        using var deadline = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cleanup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var time = new CleanupClock();

        async Task<CaseResult> RunCaseAsync()
        {
            started.SetResult();
            await cleanup.Task;
            return new("case", CaseResult.Passed, 0, "late result", []);
        }

        var run = Program.RunWithDeadlineAsync("case", RunCaseAsync, new(), TimeSpan.FromSeconds(1), time, deadline.Token);

        await started.Task;
        await deadline.CancelAsync();
        var first = await Task.WhenAny(time.TimerCreated.Task, run);
        var completedBeforeCleanup = run.IsCompleted;
        cleanup.SetResult();
        var result = await run;

        await Assert.That(first == time.TimerCreated.Task).IsTrue();
        await Assert.That(completedBeforeCleanup).IsFalse();
        await Assert.That(result.Status).IsEqualTo(CaseResult.Failed);
        await Assert.That(result.AbortRun).IsFalse();
    }

    /// <summary>Verifies that an unfinished operation beyond its cleanup budget ends the run.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ExhaustedCleanupBudgetAbortsRunAsync()
    {
        using var deadline = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cleanup = new TaskCompletionSource<CaseResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var processes = new CaseProcesses();
        Task<CaseResult> RunCaseAsync()
        {
            started.SetResult();
            return cleanup.Task;
        }

        var run = Program.RunWithDeadlineAsync("case", RunCaseAsync, processes, TimeSpan.Zero, TimeProvider.System, deadline.Token);

        await started.Task;
        await deadline.CancelAsync();
        CaseResult result;
        try
        {
            result = await run;
        }
        finally
        {
            cleanup.SetResult(new("case", CaseResult.Passed, 0, "late result", []));
        }

        await Assert.That(result.Status).IsEqualTo(CaseResult.Failed);
        await Assert.That(result.AbortRun).IsTrue();
        var combined = CaseResult.Combine(new("case", CaseResult.Passed, 0, "finished", []), result);
        await Assert.That(combined.Status).IsEqualTo(CaseResult.Failed);
        await Assert.That(combined.AbortRun).IsTrue();
    }

    /// <summary>Verifies the checker success decision for missing, failed and disallowed evidence.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SuccessRequiresEveryCaseAndAllowedParticipantsAsync()
    {
        var checker = new Participant("checker", "OS", ".NET", "revision", "local", "remote");
        var report = new AcceptanceReport(DateTimeOffset.UnixEpoch, false) { Checker = checker, Host = checker with { Machine = "host" } };
        CaseResult passed = new("case", CaseResult.Passed, 0, "finished", []);

        await Assert.That(report.Succeeded(1)).IsFalse();
        report.Cases.Add(passed with { Status = CaseResult.NotRun });
        await Assert.That(report.Succeeded(1)).IsFalse();
        report.Cases[0] = passed with { Status = CaseResult.Failed };
        await Assert.That(report.Succeeded(1)).IsFalse();
        report.Cases[0] = passed;
        await Assert.That(report.Succeeded(1)).IsTrue();
        report.Host = checker with { Machine = "CHECKER" };
        await Assert.That(report.Succeeded(1)).IsFalse();
    }

    /// <summary>Signals when the cleanup wait begins and keeps its timer paused.</summary>
    private sealed class CleanupClock : TimeProvider
    {
        /// <summary>Gets the notification that the cleanup timer was requested.</summary>
        public TaskCompletionSource TimerCreated { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc />
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = System.CreateTimer(callback, state, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            TimerCreated.SetResult();
            return timer;
        }
    }
}
