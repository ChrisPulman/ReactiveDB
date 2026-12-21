// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Configures bounded retries of a database write callback.</summary>
/// <remarks>Each retry replays the full callback. Callbacks must support replay, including any external effects.
/// The timeout supplies a cooperative cancellation deadline; callbacks must observe cancellation to stop promptly.</remarks>
[System.Diagnostics.DebuggerDisplay("MaximumAttempts = {MaximumAttempts}, Delay = {Delay}, Timeout = {Timeout}")]
public sealed class DatabaseWriteRetryOptions
{
    /// <summary>Largest supported number of total attempts.</summary>
    private const int AttemptLimit = 1024;

    /// <summary>Initializes a new instance of the <see cref="DatabaseWriteRetryOptions"/> class.</summary>
    /// <param name="maximumAttempts">Total attempts, including the first, from 1 through 1024.</param>
    /// <param name="delay">Delay between attempts, from zero through one day.</param>
    /// <param name="timeout">Cooperative cancellation deadline for the operation, greater than zero and at most one day.</param>
    /// <exception cref="ArgumentOutOfRangeException">An argument is outside its supported range.</exception>
    public DatabaseWriteRetryOptions(int maximumAttempts, TimeSpan delay, TimeSpan timeout)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumAttempts, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumAttempts, AttemptLimit);
        ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(delay, TimeSpan.FromDays(1));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(timeout, TimeSpan.FromDays(1));
        MaximumAttempts = maximumAttempts;
        Delay = delay;
        Timeout = timeout;
    }

    /// <summary>Gets the maximum total attempts, including the initial callback execution.</summary>
    public int MaximumAttempts { get; }

    /// <summary>Gets the delay between callback attempts.</summary>
    public TimeSpan Delay { get; }

    /// <summary>Gets the cooperative cancellation timeout for the complete retry operation.</summary>
    public TimeSpan Timeout { get; }
}
