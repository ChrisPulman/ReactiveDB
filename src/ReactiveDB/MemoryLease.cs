// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Memory of one statement in a shared budget. Statements that run while its rows are read use the same lease.</summary>
/// <param name="budget">Budget that owns the bytes.</param>
/// <param name="bytes">Leased bytes.</param>
[System.Diagnostics.DebuggerDisplay("Available = {AvailableBytes}, Bytes = {Bytes}")]
internal sealed class MemoryLease(MemoryBudget budget, long bytes)
{
    /// <summary>Protects the fields below.</summary>
    private readonly Lock _gate = new();

    /// <summary>Bytes reserved by all statements that use the lease.</summary>
    private long _reserved;

    /// <summary>Number of statements that use the lease. Zero means that it was returned.</summary>
    private int _users = 1;

    /// <summary>Gets the size of the lease.</summary>
    internal long Bytes => bytes;

    /// <summary>Gets the bytes that no statement has reserved.</summary>
    internal long AvailableBytes
    {
        get
        {
            lock (_gate)
            {
                return bytes - _reserved;
            }
        }
    }

    /// <summary>Adds a statement unless the lease was returned.</summary>
    /// <returns>Whether the caller can use the lease and must leave it later.</returns>
    internal bool TryJoin()
    {
        lock (_gate)
        {
            if (_users == 0)
            {
                return false;
            }

            _users++;
            return true;
        }
    }

    /// <summary>Removes a statement and its reservation. The last one returns the lease to the budget.</summary>
    /// <param name="reserved">Bytes that the statement still had reserved.</param>
    internal void Leave(long reserved)
    {
        lock (_gate)
        {
            _reserved -= reserved;
            _users--;
            if (_users != 0)
            {
                return;
            }
        }

        budget.Release(bytes);
    }

    /// <summary>Reserves a part of the lease.</summary>
    /// <param name="count">Requested bytes.</param>
    /// <returns>Whether the bytes were available.</returns>
    internal bool TryReserve(long count)
    {
        lock (_gate)
        {
            if (count > bytes - _reserved)
            {
                return false;
            }

            _reserved += count;
            return true;
        }
    }

    /// <summary>Returns a part that the caller had reserved.</summary>
    /// <param name="count">Reserved bytes.</param>
    internal void Release(long count)
    {
        lock (_gate)
        {
            _reserved -= count;
        }
    }
}
