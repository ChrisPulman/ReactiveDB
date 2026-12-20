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
