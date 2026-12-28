// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Explicit, flow-local environment capability for a trusted SQL shell.</summary>
public static class SqlShellEnvironment
{
    /// <summary>Non-credential names that the shell may explicitly expose.</summary>
    private static readonly FrozenSet<string> Allowed = new[] { "PATH", "HOME", "USERPROFILE", "TMP", "TEMP", "TERM", "LANG", "LC_ALL", "TZ" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Caller-supplied snapshot, never a live process environment reader.</summary>
    private static readonly AsyncLocal<IReadOnlyDictionary<string, string?>?> Ambient = new();

    /// <summary>Checks whether a name can be granted before reading the process environment.</summary>
    /// <param name="name">Variable name.</param>
    /// <returns>Whether the name is a supported non-credential variable.</returns>
    /// <exception cref="ArgumentNullException">The name is null.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static bool IsAllowed(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Allowed.Contains(name);
    }

    /// <summary>Grants only the supplied safe variable snapshot for the current asynchronous flow.</summary>
    /// <param name="variables">Explicitly enabled variable names and values.</param>
    /// <returns>A scope that restores the preceding capability on disposal.</returns>
    /// <exception cref="UnauthorizedAccessException">A variable is outside the safe allowlist.</exception>
    public static IDisposable Enable(IReadOnlyDictionary<string, string?> variables)
    {
        ArgumentNullException.ThrowIfNull(variables);
        var snapshot = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in variables)
        {
            if (!IsAllowed(name))
            {
                throw new UnauthorizedAccessException("The environment variable is not permitted for SQL shell access.");
            }

            snapshot.Add(name, value);
        }

        var previous = Ambient.Value;
        Ambient.Value = snapshot.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        return new Scope(previous);
    }

    /// <summary>Reads an explicitly granted variable without probing the process environment.</summary>
    /// <param name="name">SQL argument.</param>
    /// <returns>Snapshot value, or SQL null.</returns>
    /// <exception cref="UnauthorizedAccessException">No shell capability or no grant for this name.</exception>
    /// <exception cref="FormatException">The argument is not text or null.</exception>
    internal static string? Read(object? name)
    {
        var variables = Ambient.Value ?? throw new UnauthorizedAccessException("GETENV is available only to an explicitly enabled shell, not to database sessions.");
        if (name is null)
        {
            return null;
        }

        if (name is not string text)
        {
            throw new FormatException("GETENV requires a text variable name or NULL.");
        }

        return variables.TryGetValue(text, out var value)
            ? value
            : throw new UnauthorizedAccessException("The environment variable was not explicitly enabled for SQL shell access.");
    }

    /// <summary>Restores the preceding capability exactly once.</summary>
    /// <param name="previous">Preceding snapshot.</param>
    private sealed class Scope(IReadOnlyDictionary<string, string?>? previous) : IDisposable
    {
        /// <summary>Whether restoration already occurred.</summary>
        private int _disposed;

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            Ambient.Value = previous;
        }
    }
}
