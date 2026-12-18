// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Immutable exact scalar overload dispatch for binder snapshots.</summary>
internal sealed class ScalarDispatchRegistry
{
    /// <summary>Published overload entries.</summary>
    private readonly Entry[] _entries;

    /// <summary>Reserved signatures supplied by the binder.</summary>
    private readonly Entry[] _reserved;

    /// <summary>Initializes a new instance of the <see cref="ScalarDispatchRegistry"/> class.</summary>
    /// <param name="reserved">Built-in signatures that extensions cannot replace.</param>
    /// <exception cref="ArgumentNullException">Reserved signatures are null.</exception>
    /// <exception cref="ArgumentException">A reserved entry is null.</exception>
    internal ScalarDispatchRegistry(Entry[] reserved)
        : this([], reserved)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ScalarDispatchRegistry"/> class.</summary>
    /// <param name="entries">Published entries.</param>
    /// <param name="reserved">Reserved entries.</param>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">Arguments or signatures are invalid.</exception>
    private ScalarDispatchRegistry(Entry[] entries, Entry[] reserved)
    {
        ArgumentNullException.ThrowIfNull(reserved);
        if (Array.Exists(reserved, static entry => entry is null))
        {
            throw new ArgumentException("Null reserved signature.", nameof(reserved));
        }

        _entries = entries;
        _reserved = (Entry[])reserved.Clone();
    }

    /// <summary>Creates a new snapshot after validating a complete publication batch.</summary>
    /// <param name="entries">New overloads.</param>
    /// <param name="replace">Whether existing matching signatures may be replaced.</param>
    /// <returns>A new registry preserving all existing snapshots.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">Arguments or signatures are invalid.</exception>
    internal ScalarDispatchRegistry Register(Entry[] entries, bool replace)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var additions = new List<Entry>();
        foreach (var entry in entries)
        {
            ArgumentNullException.ThrowIfNull(entry);
            if (Array.Exists(_reserved, entry.SameSignature) || additions.Exists(entry.SameSignature)
                || (!replace && Array.Exists(_entries, entry.SameSignature)))
            {
                throw new ArgumentException("Duplicate or reserved scalar signature.", nameof(entries));
            }

            additions.Add(entry);
        }

        return new(
            [.. Array.FindAll(_entries, existing => !additions.Exists(existing.SameSignature)), .. additions],
            _reserved);
    }

    /// <summary>Resolves exactly one overload, aligns arguments and invokes its captured binding.</summary>
    /// <param name="name">Exported function name.</param>
    /// <param name="values">Positional arguments followed by named arguments.</param>
    /// <param name="names">One name per argument, or null for a positional argument.</param>
    /// <param name="cancellationToken">Execution cancellation.</param>
    /// <returns>The materialized scalar result.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">Arguments or signatures are invalid.</exception>
    internal object? Invoke(string name, object?[] values, string?[] names, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(names);
        cancellationToken.ThrowIfCancellationRequested();
        if (values.Length != names.Length)
        {
            throw new ArgumentException("Argument names and values must align.", nameof(names));
        }

        Entry? match = null;
        object?[]? aligned = null;
        foreach (var entry in _entries)
        {
            if (!string.Equals(name, entry.Name, StringComparison.OrdinalIgnoreCase)
                || !entry.TryAlign(values, names, out var candidate))
            {
                continue;
            }

            if (match is not null)
            {
                throw new ArgumentException("Ambiguous scalar overload.", nameof(name));
            }

            match = entry;
            aligned = candidate;
        }

        return match is null
            ? throw new ArgumentException("No exact scalar overload.", nameof(name))
            : match.Function.Invoke(aligned!, cancellationToken);
    }

    /// <summary>Immutable exported signature, parameter names and trailing defaults.</summary>
    internal sealed class Entry
    {
        /// <summary>Parameter identifiers.</summary>
        private readonly string[] _parameters;

        /// <summary>Trailing default values.</summary>
        private readonly object?[] _defaults;

        /// <summary>Initializes a new instance of the <see cref="Entry"/> class.</summary>
        /// <param name="name">Exported name.</param>
        /// <param name="function">Captured implementation.</param>
        /// <param name="parameters">Unique parameter identifiers.</param>
        /// <param name="defaults">Trailing exact typed default values.</param>
        /// <exception cref="ArgumentNullException">A required argument is null.</exception>
        /// <exception cref="ArgumentException">Arguments or signatures are invalid.</exception>
        internal Entry(string name, BoundScalarFunction function, string[] parameters, object?[] defaults)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(function);
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentNullException.ThrowIfNull(defaults);
            if (parameters.Length != function.ArgumentTypes.Count || defaults.Length > parameters.Length
                || !ValidNames(parameters))
            {
                throw new ArgumentException("Invalid scalar parameter declarations.", nameof(parameters));
            }

            for (var index = 0; index < defaults.Length; index++)
            {
                if (defaults[index] is { } value && value.GetType() != function.ArgumentTypes[parameters.Length - defaults.Length + index])
                {
                    throw new ArgumentException("Invalid scalar default type.", nameof(defaults));
                }
            }

            Name = name;
            Function = function;
            _parameters = (string[])parameters.Clone();
            _defaults = (object?[])defaults.Clone();
        }

        /// <summary>Gets the exported name.</summary>
        internal string Name { get; }

        /// <summary>Gets the captured binding.</summary>
        internal BoundScalarFunction Function { get; }

        /// <summary>Compares SQL identity without parameter names or return type.</summary>
        /// <param name="other">Other signature.</param>
        /// <returns>Whether the exact argument signatures match.</returns>
        internal bool SameSignature(Entry other) =>
            string.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase)
            && Function.ArgumentTypes.SequenceEqual(other.Function.ArgumentTypes);

        /// <summary>Aligns positional, named and default values using exact boxed types.</summary>
        /// <param name="values">Supplied values.</param>
        /// <param name="names">Supplied names.</param>
        /// <param name="aligned">Aligned values.</param>
        /// <returns>Whether this overload accepts the arguments.</returns>
        internal bool TryAlign(object?[] values, string?[] names, out object?[] aligned)
        {
            aligned = new object?[_parameters.Length];
            var assigned = new bool[_parameters.Length];
            var named = false;
            for (var index = 0; index < values.Length; index++)
            {
                var position = index;
                if (names[index] is { } parameter)
                {
                    named = true;
                    position = Array.FindIndex(_parameters, value => string.Equals(value, parameter, StringComparison.OrdinalIgnoreCase));
                }
                else if (named)
                {
                    return false;
                }

                if (position < 0 || position >= assigned.Length
                    || !Accept(position, values[index], assigned))
                {
                    return false;
                }

                assigned[position] = true;
                aligned[position] = values[index];
            }

            for (var index = 0; index < assigned.Length; index++)
            {
                if (assigned[index])
                {
                    continue;
                }

                var defaultIndex = index - (_parameters.Length - _defaults.Length);
                if (defaultIndex < 0)
                {
                    return false;
                }

                aligned[index] = _defaults[defaultIndex];
            }

            return true;
        }

        /// <summary>Validates unique nonempty parameter names.</summary>
        /// <param name="parameters">Parameter names.</param>
        /// <returns>Whether all identifiers are valid.</returns>
        private static bool ValidNames(string[] parameters)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var parameter in parameters)
            {
                if (string.IsNullOrWhiteSpace(parameter) || !seen.Add(parameter))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Checks assignment uniqueness and exact type.</summary>
        /// <param name="position">Parameter index.</param>
        /// <param name="value">Argument value.</param>
        /// <param name="assigned">Assignment flags.</param>
        /// <returns>Whether the assignment is valid.</returns>
        private bool Accept(int position, object? value, bool[] assigned) =>
            !assigned[position] && (value is null || value.GetType() == Function.ArgumentTypes[position]);
    }
}
