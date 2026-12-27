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

    /// <summary>Replacement cannot begin until both leases have closed.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LastInstanceOwnsReplacement()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var installation = new UpdateInstallation(Path.Combine(folder.FullName, "app"), "1.0.0", "win-x64", folder.FullName, new UpdateLauncher());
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
        const int timeoutSeconds = 30;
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
        public string Version => "1.0.0";

        /// <inheritdoc/>
        public string Rid => "win-x64";

        /// <inheritdoc/>
        public string Cache => string.Empty;

        /// <summary>Gets the last restart request.</summary>
        internal bool? Restart { get; private set; }

        /// <summary>Gets a value indicating whether a check occurred.</summary>
        internal bool Requested { get; private set; }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool CanReplace() => true;

        /// <inheritdoc/>
        public void Queue(UpdatePackage package, bool restart) => Restart = restart;

        /// <inheritdoc/>
        public void Confirm()
        {
        }

        /// <inheritdoc/>
        public Task<UpdatePackage?> FetchAsync(string currentVersion, string rid, string cache, Action<string, int> progress, CancellationToken cancellationToken)
        {
            Requested = true;
            return Task.FromResult<UpdatePackage?>(new("2.0.0", "archive", "hash"));
        }
    }
}
