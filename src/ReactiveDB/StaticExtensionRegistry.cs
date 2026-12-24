// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Validates a statically selected descriptor graph without activating factories.</summary>
/// <typeparam name="TContext">Scoped host services.</typeparam>
/// <typeparam name="TService">Implementation contract.</typeparam>
internal sealed class StaticExtensionRegistry<TContext, TService>
{
    /// <summary>Immutable selected descriptors.</summary>
    private readonly ImmutableArray<StaticExtensionDescriptor<TContext, TService>> _descriptors;

    /// <summary>Exact number of signatures to validate for a conflict-free plan.</summary>
    private readonly int _exportCount;

    /// <summary>Initializes a new instance of the <see cref="StaticExtensionRegistry{TContext, TService}"/> class.</summary>
    /// <param name="descriptors">Selected descriptors.</param>
    internal StaticExtensionRegistry(IEnumerable<StaticExtensionDescriptor<TContext, TService>> descriptors)
    {
        ArgumentNullException.ThrowIfNull(descriptors);
        _descriptors = descriptors.ToImmutableArray();
        foreach (var descriptor in _descriptors)
        {
            ArgumentNullException.ThrowIfNull(descriptor);
            _exportCount = checked(_exportCount + descriptor.Exports.Length);
        }
    }

    /// <summary>Validates the entire graph and returns dependency-first deterministic metadata.</summary>
    /// <param name="engineVersion">Current semantic engine contract version.</param>
    /// <returns>A plan whose factories have not been invoked.</returns>
    /// <exception cref="InvalidOperationException">The graph cannot be activated.</exception>
    internal ImmutableArray<StaticExtensionDescriptor<TContext, TService>> CreatePlan(string engineVersion)
    {
        var version = ExtensionSemanticVersion.Parse(engineVersion);
        var remaining = new SortedDictionary<string, StaticExtensionDescriptor<TContext, TService>>(StringComparer.Ordinal);
        ValidateGraph(version, remaining);

        var plan = ImmutableArray.CreateBuilder<StaticExtensionDescriptor<TContext, TService>>();
        var completed = new HashSet<string>(StringComparer.Ordinal);
        while (remaining.Count != 0)
        {
            var next = FindNext(remaining, completed) ?? throw new InvalidOperationException("Extension dependency cycle.");

            plan.Add(next);
            _ = completed.Add(next.Id);
            _ = remaining.Remove(next.Id);
        }

        return plan.ToImmutable();
    }

    /// <summary>Finds the first descriptor with completed dependencies.</summary>
    /// <param name="remaining">Remaining descriptors.</param>
    /// <param name="completed">Completed identifiers.</param>
    /// <returns>Next descriptor or null for a cycle.</returns>
    private static StaticExtensionDescriptor<TContext, TService>? FindNext(
        SortedDictionary<string, StaticExtensionDescriptor<TContext, TService>> remaining,
        HashSet<string> completed)
    {
        foreach (var descriptor in remaining.Values)
        {
            var ready = true;
            foreach (var dependency in descriptor.Dependencies)
            {
                if (completed.Contains(dependency))
                {
                    continue;
                }

                ready = false;
                break;
            }

            if (ready)
            {
                return descriptor;
            }
        }

        return null;
    }

    /// <summary>Validates complete SQL export signatures.</summary>
    /// <param name="descriptor">Descriptor.</param>
    /// <param name="exports">Previously registered signatures.</param>
    /// <exception cref="InvalidOperationException">A signature conflicts.</exception>
    private static void ValidateExports(StaticExtensionDescriptor<TContext, TService> descriptor, HashSet<string> exports)
    {
        foreach (var export in descriptor.Exports)
        {
            if (!exports.Add(export))
            {
                throw new InvalidOperationException($"Conflicting exported signature: {export}.");
            }
        }
    }

    /// <summary>Validates descriptor identities, exports and dependencies.</summary>
    /// <param name="version">Engine contract version.</param>
    /// <param name="remaining">Validated descriptors.</param>
    /// <exception cref="InvalidOperationException">The graph is invalid.</exception>
    private void ValidateGraph(ExtensionSemanticVersion version, SortedDictionary<string, StaticExtensionDescriptor<TContext, TService>> remaining)
    {
        var exports = new HashSet<string>(_exportCount, StringComparer.OrdinalIgnoreCase);
        foreach (var descriptor in _descriptors)
        {
            if (!remaining.TryAdd(descriptor.Id, descriptor))
            {
                throw new InvalidOperationException($"Duplicate extension identity: {descriptor.Id}.");
            }

            if (version.CompareTo(descriptor.MinimumEngineVersion) < 0 || version.CompareTo(descriptor.MaximumEngineVersion) > 0)
            {
                throw new InvalidOperationException($"Incompatible engine contract: {descriptor.Id}.");
            }

            ValidateExports(descriptor, exports);
        }

        foreach (var descriptor in _descriptors)
        {
            foreach (var dependency in descriptor.Dependencies)
            {
                if (!remaining.ContainsKey(dependency))
                {
                    throw new InvalidOperationException($"Missing dependency: {dependency} required by {descriptor.Id}.");
                }
            }
        }
    }
}
