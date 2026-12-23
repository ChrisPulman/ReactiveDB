// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Records transaction completion, cancellation and disposal.</summary>
/// <param name="owner">Connection owning the transaction.</param>
/// <param name="isolation">Requested isolation level.</param>
internal sealed class RecordingTransaction(RecordingConnection owner, IsolationLevel isolation) : DbTransaction
{
    /// <inheritdoc />
    public override IsolationLevel IsolationLevel => isolation;

    /// <inheritdoc />
    public override bool SupportsSavepoints => SavepointsEnabled;

    /// <summary>Gets or sets whether the provider supports savepoints.</summary>
    internal bool SavepointsEnabled { get; set; } = true;

    /// <summary>Gets or sets the failure injected when creating a savepoint.</summary>
    internal Exception? SaveFailure { get; set; }

    /// <summary>Gets or sets the failure injected when restoring a savepoint.</summary>
    internal Exception? RestoreFailure { get; set; }

    /// <summary>Gets or sets the failure injected when releasing a savepoint.</summary>
    internal Exception? ReleaseFailure { get; set; }

    /// <summary>Gets the cancellation token supplied to savepoint creation.</summary>
    internal CancellationToken SaveToken { get; private set; }

    /// <summary>Gets the cancellation token supplied to savepoint restoration.</summary>
    internal CancellationToken RestoreToken { get; private set; }

    /// <summary>Gets the cancellation token supplied to savepoint release.</summary>
    internal CancellationToken ReleaseToken { get; private set; }

    /// <summary>Gets a value indicating whether the transaction committed.</summary>
    internal bool Committed { get; private set; }

    /// <summary>Gets a value indicating whether the transaction rolled back.</summary>
    internal bool RolledBack { get; private set; }

    /// <summary>Gets a value indicating whether the transaction was disposed.</summary>
    internal bool Disposed { get; private set; }

    /// <summary>Gets the cancellation token supplied to asynchronous rollback.</summary>
    internal CancellationToken RollbackToken { get; private set; }

    /// <inheritdoc />
    protected override DbConnection DbConnection => owner;

    /// <inheritdoc />
    public override void Commit()
    {
        owner.Events.Add("Commit");
        if (owner.CommitFailure is { } failure)
        {
            throw failure;
        }

        Committed = true;
    }

    /// <inheritdoc />
    public override void Rollback()
    {
        owner.Events.Add("Rollback");
        if (owner.RollbackFailure is { } failure)
        {
            throw failure;
        }

        RolledBack = true;
    }

    /// <inheritdoc />
    public override Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        RollbackToken = cancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        Rollback();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task RollbackAsync(string savepointName, CancellationToken cancellationToken = default)
    {
        RestoreToken = cancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        owner.Events.Add($"Restore:{savepointName}");
        if (RestoreFailure is { } failure)
        {
            throw failure;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task SaveAsync(string savepointName, CancellationToken cancellationToken = default)
    {
        SaveToken = cancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        owner.Events.Add($"Save:{savepointName}");
        if (SaveFailure is { } failure)
        {
            throw failure;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task ReleaseAsync(string savepointName, CancellationToken cancellationToken = default)
    {
        ReleaseToken = cancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        owner.Events.Add($"Release:{savepointName}");
        if (ReleaseFailure is { } failure)
        {
            throw failure;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing && !Disposed)
        {
            Disposed = true;
            owner.Events.Add("DisposeTransaction");
        }

        base.Dispose(disposing);
    }
}
