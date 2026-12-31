// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Holds the functions and the resource of one activated extension.</summary>
[System.Diagnostics.DebuggerDisplay("Scalars = {Scalars.Count}, Tables = {Tables.Count}, Aggregates = {Aggregates.Count}")]
public sealed class ApplicationExtensionServices
{
    /// <summary>Gets the scalar functions.</summary>
    public IReadOnlyList<ApplicationScalarFunction> Scalars { get; init; } = [];

    /// <summary>Gets the table functions.</summary>
    public IReadOnlyList<ApplicationTableFunction> Tables { get; init; } = [];

    /// <summary>Gets the aggregate functions.</summary>
    public IReadOnlyList<ApplicationAggregateFunction> Aggregates { get; init; } = [];

    /// <summary>Gets the resource that the database disposes once, after a failed activation or when the extension is released.</summary>
    public IAsyncDisposable? Resource { get; init; }

    /// <summary>Checks the functions against the declaration and binds them.</summary>
    /// <param name="exports">Declared names.</param>
    /// <param name="context">Owner of table scans.</param>
    /// <returns>Bound functions.</returns>
    /// <exception cref="ExtensionException">A function is missing, repeated or not declared.</exception>
    internal SqlStatementBindings Bind(IReadOnlyList<string> exports, ExtensionActivationContext context)
    {
        var pending = new HashSet<string>(exports, StringComparer.OrdinalIgnoreCase);
        var scalars = ImmutableDictionary.CreateBuilder<string, BoundScalarFunction>(StringComparer.OrdinalIgnoreCase);
        foreach (var scalar in Scalars)
        {
            Claim(pending, scalar.Name);
            scalars.Add(scalar.Name, scalar.Binding.WithOwner(context.ExtensionName));
        }

        var tables = ImmutableDictionary.CreateBuilder<string, ApplicationTableFunction>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in Tables)
        {
            Claim(pending, table.Name);
            tables.Add(table.Name, table.WithOwner(context));
        }

        var aggregates = ImmutableDictionary.CreateBuilder<string, ApplicationAggregateFunction>(StringComparer.OrdinalIgnoreCase);
        foreach (var aggregate in Aggregates)
        {
            Claim(pending, aggregate.Name);
            aggregates.Add(aggregate.Name, aggregate.WithOwner(context.ExtensionName));
        }

        return pending.Count == 0
            ? SqlStatementBindings.ForExtension(scalars.ToImmutable(), tables.ToImmutable(), aggregates.ToImmutable(), ReleaseAsync)
            : throw Mismatch("The activation did not create every declared function.");

        ValueTask ReleaseAsync() => CloseAsync(context);
    }

    /// <summary>Ends the reservations and disposes the resource.</summary>
    /// <param name="context">Owner of the reservations.</param>
    /// <returns>Completion of the release.</returns>
    internal async ValueTask CloseAsync(ExtensionActivationContext context)
    {
        context.Release();
        if (Resource is { } resource)
        {
            await resource.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Removes one declared name.</summary>
    /// <param name="pending">Declared names without a function.</param>
    /// <param name="name">Function name.</param>
    /// <exception cref="ExtensionException">The name is repeated or not declared.</exception>
    private static void Claim(HashSet<string> pending, string name)
    {
        if (!pending.Remove(name))
        {
            throw Mismatch($"The function '{name}' is repeated or not declared as an export.");
        }
    }

    /// <summary>Creates the mismatch failure.</summary>
    /// <param name="detail">Difference.</param>
    /// <returns>Failure without an identity.</returns>
    private static ExtensionException Mismatch(string detail) => new(ExtensionErrorCode.ExportMismatch, null, ExtensionPhase.Activation, detail);
}
