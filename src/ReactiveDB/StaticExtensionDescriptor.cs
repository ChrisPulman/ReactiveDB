// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Describes an application-rooted extension without dynamic discovery.</summary>
/// <typeparam name="TContext">Scoped services supplied by the host.</typeparam>
/// <typeparam name="TService">The statically rooted implementation contract.</typeparam>
internal sealed class StaticExtensionDescriptor<TContext, TService>
{
    /// <summary>Initializes a new instance of the <see cref="StaticExtensionDescriptor{TContext, TService}"/> class.</summary>
    /// <param name="id">Stable ordinal identifier.</param>
    /// <param name="version">Semantic extension version.</param>
    /// <param name="engineRange">Inclusive engine contract bounds.</param>
    /// <param name="dependencies">Required extension identifiers.</param>
    /// <param name="exports">Complete SQL signature identities, including argument types.</param>
    /// <param name="metadata">Configuration, resource and capability declarations.</param>
    /// <param name="factory">A statically rooted factory.</param>
    /// <exception cref="ArgumentException">An identity or engine range is invalid.</exception>
    internal StaticExtensionDescriptor(
        string id,
        string version,
        (string Minimum, string Maximum) engineRange,
        IEnumerable<string> dependencies,
        IEnumerable<string> exports,
        (IEnumerable<string> ConfigurationKeys, IEnumerable<string> Resources, IEnumerable<string> Capabilities) metadata,
        Func<TContext, TService> factory)
    {
        ValidateId(id);
        ArgumentNullException.ThrowIfNull(factory);
        Id = id;
        Version = ExtensionSemanticVersion.Parse(version);
        MinimumEngineVersion = ExtensionSemanticVersion.Parse(engineRange.Minimum);
        MaximumEngineVersion = ExtensionSemanticVersion.Parse(engineRange.Maximum);
        if (MinimumEngineVersion.CompareTo(MaximumEngineVersion) > 0)
        {
            throw new ArgumentException("Engine contract range is inverted.", nameof(engineRange));
        }

        Dependencies = Snapshot(dependencies);
        foreach (var dependency in Dependencies)
        {
            ValidateId(dependency);
        }

        Exports = Snapshot(exports);
        ConfigurationKeys = Snapshot(metadata.ConfigurationKeys);
        Resources = Snapshot(metadata.Resources);
        Capabilities = Snapshot(metadata.Capabilities);
        Factory = factory;
    }

    /// <summary>Gets the stable identifier.</summary>
    internal string Id { get; }

    /// <summary>Gets the extension version.</summary>
    internal ExtensionSemanticVersion Version { get; }

    /// <summary>Gets the inclusive contract minimum.</summary>
    internal ExtensionSemanticVersion MinimumEngineVersion { get; }

    /// <summary>Gets the inclusive contract maximum.</summary>
    internal ExtensionSemanticVersion MaximumEngineVersion { get; }

    /// <summary>Gets dependency identifiers.</summary>
    internal ImmutableArray<string> Dependencies { get; }

    /// <summary>Gets complete exported signature identities.</summary>
    internal ImmutableArray<string> Exports { get; }

    /// <summary>Gets configuration keys.</summary>
    internal ImmutableArray<string> ConfigurationKeys { get; }

    /// <summary>Gets resource requirements.</summary>
    internal ImmutableArray<string> Resources { get; }

    /// <summary>Gets capability metadata.</summary>
    internal ImmutableArray<string> Capabilities { get; }

    /// <summary>Gets the application description, or null for a built-in or function bundle.</summary>
    internal ApplicationExtension? Application { get; init; }

    /// <summary>Gets the statically rooted factory.</summary>
    internal Func<TContext, TService> Factory { get; }

    /// <summary>Validates a stable identifier.</summary>
    /// <param name="id">Identifier to validate.</param>
    /// <exception cref="ArgumentException">The identifier is invalid.</exception>
    private static void ValidateId(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        if (!char.IsAsciiLetterLower(id[0]) || !ValidCharacters(id))
        {
            throw new ArgumentException("Identifiers require a lowercase ASCII letter followed by lowercase letters, digits, dots, underscores or hyphens.", nameof(id));
        }
    }

    /// <summary>Copies and validates declared names.</summary>
    /// <param name="values">Names to snapshot.</param>
    /// <returns>Immutable names.</returns>
    /// <exception cref="ArgumentException">Names are invalid or duplicated.</exception>
    private static ImmutableArray<string> Snapshot(IEnumerable<string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var result = values.ToImmutableArray();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in result)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            if (!seen.Add(value))
            {
                throw new ArgumentException("Duplicate metadata identities.", nameof(values));
            }
        }

        return result;
    }

    /// <summary>Checks identifier characters.</summary>
    /// <param name="id">Identifier.</param>
    /// <returns>Whether all characters are supported.</returns>
    private static bool ValidCharacters(string id)
    {
        foreach (var c in id)
        {
            if (!char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c != '_' && c != '-' && c != '.')
            {
                return false;
            }
        }

        return true;
    }
}
