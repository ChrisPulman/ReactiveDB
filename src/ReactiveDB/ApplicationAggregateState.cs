// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Owns the accumulated prefix and at most one additional contiguous partition.</summary>
/// <param name="function">Validated callbacks.</param>
/// <param name="token">Scan cancellation.</param>
/// <param name="partitionSize">Accepted rows per partition.</param>
internal sealed class ApplicationAggregateState(ApplicationAggregateFunction function, CancellationToken token, int partitionSize = 1024) : IDisposable
{
    /// <summary>Combined earlier rows.</summary>
    private IDisposable? _prefix;

    /// <summary>Current partition.</summary>
    private IDisposable? _current;

    /// <summary>Accepted rows in this partition.</summary>
    private int _count;

    /// <summary>Gets reusable argument storage for this group.</summary>
    internal object?[] Arguments { get; } = new object?[function.ArgumentTypes.Count];

    /// <inheritdoc/>
    public void Dispose()
    {
        try
        {
            Release(ref _current);
        }
        finally
        {
            Release(ref _prefix);
        }
    }

    /// <summary>Validates one argument tuple and updates the current partition.</summary>
    /// <param name="arguments">Borrowed values.</param>
    /// <exception cref="ArgumentException">A non-null value has the wrong type.</exception>
    internal void Add(object?[] arguments)
    {
        var skip = false;
        for (var index = 0; index < arguments.Length; index++)
        {
            if (arguments[index] is not { } value)
            {
                skip = function.NullHandling == ScalarNullHandling.Strict;
            }
            else if (value.GetType() != function.ArgumentTypes[index])
            {
                throw new ArgumentException($"Invalid argument type for aggregate {function.Name}.", nameof(arguments));
            }
        }

        if (skip)
        {
            return;
        }

        token.ThrowIfCancellationRequested();
        if (_count == partitionSize)
        {
            Combine();
        }

        _current ??= Create();
        try
        {
            function.Accumulate(_current, arguments, token);
        }
        catch (Exception error)
        {
            throw Failure(error, "accumulate");
        }

        token.ThrowIfCancellationRequested();
        _count++;
    }

    /// <summary>Finalizes even an empty group through its declared callbacks.</summary>
    /// <returns>Detached SQL result.</returns>
    /// <exception cref="InvalidOperationException">The result type is incorrect.</exception>
    internal object? Finish()
    {
        token.ThrowIfCancellationRequested();
        _current ??= Create();
        Combine();
        object? result;
        try
        {
            result = function.Finish(_prefix!, token);
        }
        catch (Exception error)
        {
            throw Failure(error, "finish");
        }

        token.ThrowIfCancellationRequested();
        if (result is not null && result.GetType() != function.ReturnType)
        {
            throw new InvalidOperationException($"Invalid return type for aggregate {function.Name}.");
        }

        return result;
    }

    /// <summary>Allocates independent state.</summary>
    /// <returns>Engine-owned state.</returns>
    /// <exception cref="InvalidOperationException">State creation failed.</exception>
    private IDisposable Create()
    {
        try
        {
            return function.Factory() ?? throw new InvalidOperationException();
        }
        catch (Exception error)
        {
            throw Failure(error, "factory");
        }
    }

    /// <summary>Folds partitions left to right, releasing the consumed right state.</summary>
    private void Combine()
    {
        if (_prefix is null)
        {
            _prefix = _current;
            _current = null;
        }
        else
        {
            try
            {
                function.Merge(_prefix, _current!, token);
            }
            catch (Exception error)
            {
                throw Failure(error, "merge");
            }

            Release(ref _current);
            token.ThrowIfCancellationRequested();
        }

        _count = 0;
    }

    /// <summary>Relinquishes ownership before calling application code.</summary>
    /// <param name="slot">Owned state.</param>
    private void Release(ref IDisposable? slot)
    {
        var state = slot;
        slot = null;
        try
        {
            state?.Dispose();
        }
        catch (Exception error)
        {
            throw Failure(error, "dispose");
        }
    }

    /// <summary>Removes application payloads while preserving cancellation.</summary>
    /// <param name="error">Callback failure.</param>
    /// <param name="phase">Failed operation.</param>
    /// <returns>Sanitized error.</returns>
    /// <exception cref="ExtensionException">A described extension owns the aggregate.</exception>
    private InvalidOperationException Failure(Exception error, string phase)
    {
        token.ThrowIfCancellationRequested();
        return function.Owner is { } owner
            ? throw ExtensionException.Sanitize(error, owner, ExtensionPhase.Execution)
            : new InvalidOperationException($"Application aggregate {function.Name} failed during {phase}.");
    }
}
