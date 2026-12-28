// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Updates;

namespace ReactiveDB.UI.Tests.Updates;

/// <summary>Exercises the handoff between a window, a download and the installation lock.</summary>
public sealed class DesktopUpdatesTests
{
    /// <summary>Background failure message.</summary>
    private const string BackgroundFailure = "Background request failed.";

    /// <summary>Newer fixture version.</summary>
    private const string AvailableVersion = "2.0.0";

    /// <summary>Fixture version.</summary>
    private const string InstalledVersion = "1.0.0";

    /// <summary>Fixture runtime.</summary>
    private const string RuntimeId = "win-x64";

    /// <summary>Confirmation and queue failures survive until a manual check consumes them.</summary>
    /// <param name="confirm">Whether confirmation rather than queueing fails.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task InstallationFailuresPersist(bool confirm)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var storage = Path.Combine(folder.FullName, "state");
            using var installation = new UpdateInstallation(Path.Combine(folder.FullName, "missing-app"), InstalledVersion, RuntimeId, storage, new UpdateLauncher());
            if (confirm)
            {
                _ = installation.Confirm();
            }
            else
            {
                installation.Queue(new(AvailableVersion, "archive", "hash"), false);
            }

            await Assert.That(installation.TakeFailure()).IsNotNull();
            await Assert.That(installation.TakeFailure()).IsNull();
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>A manual request joins a background request and receives its failure.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ManualRequestJoinsBackgroundCheck() => Interface.RunAsync(static async view =>
    {
        var pending = new TaskCompletionSource<UpdatePackage?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fixture = new Fixture { Pending = pending.Task };
        using var updates = new DesktopUpdates(fixture, fixture, new Schedule());
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        updates.Changed += (_, _) =>
        {
            if (updates.Message == BackgroundFailure)
            {
                _ = finished.TrySetResult();
            }
        };
        updates.Start(true);
        updates.Check();
        pending.SetException(new IOException(BackgroundFailure));
        const int timeoutSeconds = TestHangGuard.Seconds;
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(timeoutSeconds));
        await Assert.That(updates.Message).IsEqualTo(BackgroundFailure);
    });

    /// <summary>Only manual checks surface download and write failures.</summary>
    /// <param name="manual">Whether the user requested the check.</param>
    /// <param name="failure">Whether fetching the release fails.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true, true)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(false, false)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task CheckFailuresRespectManualIntent(bool manual, bool failure) => Interface.RunAsync(async view =>
    {
        var fixture = new Fixture { Failure = failure, Writable = false };
        using var updates = new DesktopUpdates(fixture, fixture, new Schedule());
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        updates.Changed += (_, _) =>
        {
            if (fixture.Requested)
            {
                _ = finished.TrySetResult();
            }
        };
        if (manual)
        {
            updates.Check();
        }
        else
        {
            updates.Start(true);
        }

        const int timeoutSeconds = TestHangGuard.Seconds;
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(timeoutSeconds));
        var expected = failure
            ? "Update download failed."
            : "This location cannot be updated. Move the app to a writable folder or use the download page.";
        await Assert.That(updates.Message).IsEqualTo(manual ? expected : null);
        await Assert.That(updates.Ready).IsFalse();
    });

    /// <summary>Startup initiates a check and schedules one daily repeat until disabled.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task AutomaticSchedule() => Interface.RunAsync(static async view =>
    {
        var clock = new Schedule();
        var fixture = new Fixture();
        using var updates = new DesktopUpdates(fixture, fixture, clock);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        updates.Changed += (_, _) => _ = finished.TrySetResult();
        updates.Start(true);
        await finished.Task;
        await Assert.That(fixture.Requested).IsTrue();
        await Assert.That(clock.Time.Due).IsEqualTo(TimeSpan.FromDays(1));
        finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        clock.Time.Advance((int)TimeSpan.FromDays(1).TotalSeconds);
        await finished.Task;
        await Assert.That(clock.Time.Due).IsEqualTo(TimeSpan.FromDays(1));
        updates.SetAutomatic(false);
        await Assert.That(clock.Time.Due).IsNull();
    });

    /// <summary>Development and malformed versions cannot apply updates.</summary>
    /// <param name="version">Embedded version.</param>
    /// <param name="expected">Expected eligibility.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("0.0.0-local", false)]
    [Arguments("1.2.3-alpha.1", false)]
    [Arguments("1.2.3", true)]
    [Arguments("1.2", false)]
    public async Task ReleaseEligibility(string version, bool expected) =>
        await Assert.That(UpdateInstallation.Stable(version)).IsEqualTo(expected);

    /// <summary>A missing download must not strand the user after closing for an explicit restart.</summary>
    /// <param name="restart">Whether the user requested a restart.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task MissingDownloadRetainsRestartIntent(bool restart)
    {
        using var directory = new TemporaryDirectory();
        var storage = Directory.CreateDirectory(directory.File("state")).FullName;
        var root = Directory.CreateDirectory(directory.File("ReactiveDB.app/Contents/MacOS")).FullName;
        var program = Path.Combine(root, "ReactiveDB.UI");
        await File.WriteAllTextAsync(program, "original");
        var launcher = new RecordingLauncher();
        using var installation = new UpdateInstallation(program, InstalledVersion, "osx-arm64", storage, launcher);
        _ = Directory.CreateDirectory(installation.Cache);
        var helper = Path.Combine(installation.Cache, "helper");
        File.Copy(program, helper);
        await Assert.That(() => installation.Install(helper, installation.Cache, AvailableVersion, restart)).Throws<FileNotFoundException>();
        await Assert.That(launcher.Started).IsEqualTo(restart ? program : null);
        await Assert.That(await File.ReadAllTextAsync(program)).IsEqualTo("original");
    }

    /// <summary>Replacement cannot begin until both leases have closed.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LastInstanceOwnsReplacement()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var installation = new UpdateInstallation(Path.Combine(folder.FullName, "app"), InstalledVersion, RuntimeId, folder.FullName, new UpdateLauncher());
            const string running = "running";
            await using (var first = installation.Join())
            {
                await using (var second = installation.Join())
                {
                    await using var blocked = installation.TryExclusive(running);
                    await Assert.That(blocked).IsNull();
                }

                await using var stillBlocked = installation.TryExclusive(running);
                await Assert.That(stillBlocked).IsNull();
            }

            await using var exclusive = installation.TryExclusive(running);
            await Assert.That(exclusive).IsNotNull();
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>A cancelled close cannot install or leave restart intent behind.</summary>
    /// <param name="cancel">Whether the user cancels Install and later exits normally.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task InstallRequiresClosure(bool cancel) => Interface.RunAsync(async view =>
    {
        var fixture = new Fixture();
        using var updates = new DesktopUpdates(fixture, fixture, TimeProvider.System);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        updates.Changed += (_, _) =>
        {
            if (updates.Ready)
            {
                _ = ready.TrySetResult();
            }
        };
        updates.Start(false);
        await Assert.That(fixture.Requested).IsFalse();
        updates.Check();
        const int timeoutSeconds = TestHangGuard.Seconds;
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(timeoutSeconds));
        updates.RequestInstall();
        if (cancel)
        {
            updates.CancelInstall();
        }

        await Assert.That(fixture.Restart).IsNull();
        updates.OnClosed();
        await Assert.That(fixture.Restart).IsEqualTo(!cancel);
    });

    /// <summary>Records a restart without executing a fixture file.</summary>
    private sealed class RecordingLauncher : IUpdateLauncher
    {
        /// <summary>Gets the last launch path.</summary>
        internal string? Started { get; private set; }

        /// <inheritdoc/>
        public void Start(string executable, params string[] arguments) => Started = executable;
    }

    /// <summary>Applies the initial schedule to the shared manual timer.</summary>
    private sealed class Schedule : TimeProvider
    {
        /// <summary>Gets the clock controlled by the test.</summary>
        internal State.ManualTime Time { get; } = new();

        /// <inheritdoc/>
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = Time.CreateTimer(callback, state, dueTime, period);
            _ = timer.Change(dueTime, period);
            return timer;
        }
    }

    /// <summary>Records requests without touching the network, disk or process table.</summary>
    private sealed class Fixture : IUpdateInstallation, IUpdateSource
    {
        /// <inheritdoc/>
        public string Version => InstalledVersion;

        /// <inheritdoc/>
        public string Rid => RuntimeId;

        /// <inheritdoc/>
        public string Cache => string.Empty;

        /// <summary>Gets the last restart request.</summary>
        internal bool? Restart { get; private set; }

        /// <summary>Gets a value indicating whether a check occurred.</summary>
        internal bool Requested { get; private set; }

        /// <summary>Gets or sets a value indicating whether fetching fails.</summary>
        internal bool Failure { get; set; }

        /// <summary>Gets or sets a value indicating whether replacement is writable.</summary>
        internal bool Writable { get; set; } = true;

        /// <summary>Gets or sets a controlled release request.</summary>
        internal Task<UpdatePackage?>? Pending { get; set; }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool CanReplace() => Writable;

        /// <inheritdoc/>
        public void Queue(UpdatePackage package, bool restart) => Restart = restart;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public string? Confirm() => null;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public string? TakeFailure() => null;

        /// <inheritdoc/>
        public Task<UpdatePackage?> FetchAsync(string currentVersion, string rid, string cache, Action<string, int> progress, CancellationToken cancellationToken)
        {
            Requested = true;
            return Failure
                ? Task.FromException<UpdatePackage?>(new IOException("Update download failed."))
                : Pending ?? Task.FromResult<UpdatePackage?>(new(AvailableVersion, "archive", "hash"));
        }
    }
}
