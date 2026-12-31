// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Projects selected descriptors into captured catalog metadata.</summary>
internal static class ExtensionCatalogExtensions
{
    /// <summary>Extends selected static descriptor plans.</summary>
    /// <typeparam name="TContext">Host context.</typeparam>
    /// <typeparam name="TService">Service contract.</typeparam>
    /// <param name="plan">Selected descriptors.</param>
    extension<TContext, TService>(IEnumerable<StaticExtensionDescriptor<TContext, TService>> plan)
    {
        /// <summary>Captures rows in plan order without invoking extension factories.</summary>
        /// <param name="installed">Installed identities.</param>
        /// <param name="loaded">Loaded identities.</param>
        /// <param name="failures">Safe activation outcomes.</param>
        /// <returns>Immutable catalog rows.</returns>
        /// <exception cref="ArgumentException">A failure code is invalid.</exception>
        internal ImmutableArray<ExtensionCatalogRow> CaptureCatalog(
            IEnumerable<string> installed,
            IEnumerable<string> loaded,
            IReadOnlyDictionary<string, ExtensionCatalogFailure> failures)
        {
            ArgumentNullException.ThrowIfNull(plan);
            ArgumentNullException.ThrowIfNull(installed);
            ArgumentNullException.ThrowIfNull(loaded);
            ArgumentNullException.ThrowIfNull(failures);
            var installedSnapshot = installed.ToImmutableHashSet(StringComparer.Ordinal);
            var loadedSnapshot = loaded.ToImmutableHashSet(StringComparer.Ordinal);
            var result = ImmutableArray.CreateBuilder<ExtensionCatalogRow>();
            foreach (var descriptor in plan)
            {
                ArgumentNullException.ThrowIfNull(descriptor);
                var failure = failures.GetValueOrDefault(descriptor.Id);
                if (!Enum.IsDefined(failure))
                {
                    throw new ArgumentException("Unknown catalog failure code.", nameof(failures));
                }

                result.Add(new(
                    descriptor.Id,
                    descriptor.Version.Text,
                    true,
                    installedSnapshot.Contains(descriptor.Id),
                    loadedSnapshot.Contains(descriptor.Id),
                    descriptor.Dependencies,
                    descriptor.Capabilities,
                    descriptor.MinimumEngineVersion.Text,
                    descriptor.MaximumEngineVersion.Text,
                    failure) { Experimental = descriptor.Application is { ExperimentalCapability: not null }, StorageVersion = descriptor.Application?.StorageVersion ?? 0 });
            }

            return result.ToImmutable();
        }
    }
}
