// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Lists the extensions that an application compiles into its image, and the policy of its host.</summary>
/// <remarks>
/// Registration is explicit and typed, so trimming and Native AOT keep only the listed implementations. A manifest is immutable
/// and can be shared by any number of databases. Each database has its own activation state.
/// </remarks>
[System.Diagnostics.DebuggerDisplay("Extensions = {Descriptors.Length}")]
public sealed class ApplicationExtensionManifest
{
    /// <summary>Initializes a new instance of the <see cref="ApplicationExtensionManifest"/> class without extensions or a policy.</summary>
    public ApplicationExtensionManifest()
        : this([], null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ApplicationExtensionManifest"/> class.</summary>
    /// <param name="descriptors">Registered entries.</param>
    /// <param name="policy">Host policy.</param>
    private ApplicationExtensionManifest(ImmutableArray<StaticExtensionDescriptor<object, SqlStatementBindings>> descriptors, ExtensionHostPolicy? policy)
    {
        Descriptors = descriptors;
        Policy = policy;
    }

    /// <summary>Gets the host policy, or null when the host grants no external resources and sets no limits.</summary>
    public ExtensionHostPolicy? Policy { get; }

    /// <summary>Gets the registered entries.</summary>
    internal ImmutableArray<StaticExtensionDescriptor<object, SqlStatementBindings>> Descriptors { get; }

    /// <summary>Adds an extension.</summary>
    /// <param name="extension">Extension description.</param>
    /// <returns>The extended manifest.</returns>
    /// <exception cref="ArgumentException">The description contains an invalid identifier, version or repeated name.</exception>
    public ApplicationExtensionManifest Register(ApplicationExtension extension)
    {
        ArgumentNullException.ThrowIfNull(extension);
        return Add(extension.Describe());
    }

    /// <summary>Adds a scalar bundle.</summary>
    /// <param name="extension">Scalar bundle.</param>
    /// <returns>The extended manifest.</returns>
    public ApplicationExtensionManifest Register(ApplicationScalarExtension extension)
    {
        ArgumentNullException.ThrowIfNull(extension);
        return Add(extension.Descriptor);
    }

    /// <summary>Adds a table bundle.</summary>
    /// <param name="extension">Table bundle.</param>
    /// <returns>The extended manifest.</returns>
    public ApplicationExtensionManifest Register(ApplicationTableExtension extension)
    {
        ArgumentNullException.ThrowIfNull(extension);
        return Add(extension.Descriptor);
    }

    /// <summary>Adds an aggregate bundle.</summary>
    /// <param name="extension">Aggregate bundle.</param>
    /// <returns>The extended manifest.</returns>
    public ApplicationExtensionManifest Register(ApplicationAggregateExtension extension)
    {
        ArgumentNullException.ThrowIfNull(extension);
        return Add(extension.Descriptor);
    }

    /// <summary>Sets the host policy.</summary>
    /// <param name="policy">Grants and limits for all registered extensions. Databases that use the same policy share its limits.</param>
    /// <returns>The changed manifest.</returns>
    public ApplicationExtensionManifest WithPolicy(ExtensionHostPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        return new(Descriptors, policy);
    }

    /// <summary>Checks all registrations together with the built-in extensions. A database performs the same check when it is created.</summary>
    /// <returns>Extension names in activation order. Dependencies come first, then names in ordinal order.</returns>
    /// <exception cref="InvalidOperationException">An identity or export is repeated, a dependency is missing or cyclic, or an engine contract is not supported.</exception>
    public IReadOnlyList<string> ResolveActivationOrder()
    {
        var names = new List<string>();
        foreach (var descriptor in DatabaseExtensionFactory.CreateRegistry(Descriptors).CreatePlan(ApplicationExtension.Contract))
        {
            names.Add(descriptor.Id);
        }

        return names.AsReadOnly();
    }

    /// <summary>Appends one entry.</summary>
    /// <param name="descriptor">Validated entry.</param>
    /// <returns>The extended manifest.</returns>
    private ApplicationExtensionManifest Add(StaticExtensionDescriptor<object, SqlStatementBindings> descriptor) => new(Descriptors.Add(descriptor), Policy);
}
