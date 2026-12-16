// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Retains the first dependent value inline for the common single-subquery case.</summary>
/// <typeparam name="T">Outer row type.</typeparam>
/// <param name="Row">Outer row.</param>
/// <param name="Count">Number of dependent operands.</param>
internal record struct SqlApplied<T>(T Row, int Count)
{
    /// <summary>Additional results needed when multiple operands are correlated.</summary>
    private readonly object?[]? _additional = Count > 1 ? new object?[Count - 1] : null;

    /// <summary>First result.</summary>
    private object? _first;

    /// <summary>Gets or sets an operand by binding position.</summary>
    /// <param name="index">Zero-based position.</param>
    internal object? this[int index]
    {
        readonly get => index == 0 ? _first : _additional![index - 1];
        set
        {
            if (index == 0)
            {
                _first = value;
            }
            else
            {
                _additional![index - 1] = value;
            }
        }
    }
}
