// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>An immutable application aggregate bundle selected when constructing a database.</summary>
[System.Diagnostics.DebuggerDisplay("{Descriptor.Id}")]
public sealed class ApplicationAggregateExtension
{
    /// <summary>Initializes a new instance of the <see cref="ApplicationAggregateExtension"/> class.</summary>
    /// <param name="name">Lowercase ASCII extension identifier.</param>
    /// <param name="version">Semantic version of the application bundle.</param>
    /// <param name="functions">Functions to snapshot; duplicate names are rejected.</param>
    /// <exception cref="ArgumentException">Metadata or functions are invalid.</exception>
    /// <exception cref="ArgumentNullException">Functions or an entry are null.</exception>
    public ApplicationAggregateExtension(string name, string version, IEnumerable<ApplicationAggregateFunction> functions)
    {
        ArgumentNullException.ThrowIfNull(functions);
        var bindings = ImmutableDictionary.CreateBuilder<string, ApplicationAggregateFunction>(StringComparer.OrdinalIgnoreCase);
        foreach (var function in functions)
        {
            ArgumentNullException.ThrowIfNull(function);
            if (!bindings.TryAdd(function.Name, function))
            {
                throw new ArgumentException("Application aggregate names must be unique.", nameof(functions));
            }
        }

        var service = SqlStatementBindings.ForAggregates(bindings.ToImmutable());
        Descriptor = new(name, version, ("1.0.0", "1.0.0"), [], bindings.Keys, ([], [], ["application-aggregate"]), _ => service);
    }

    /// <summary>Gets validated immutable metadata and rooted implementations.</summary>
    internal StaticExtensionDescriptor<object, SqlStatementBindings> Descriptor { get; }
}
