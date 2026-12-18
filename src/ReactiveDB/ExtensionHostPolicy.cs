// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Immutable explicit grants for trusted bundled extension callbacks.</summary>
internal sealed class ExtensionHostPolicy
{
    /// <summary>Granted named operations.</summary>
    private readonly ImmutableHashSet<string> _capabilities;

    /// <summary>Initializes a new instance of the <see cref="ExtensionHostPolicy"/> class.</summary>
    /// <param name="capabilities">Explicit operation grants.</param>
    /// <param name="configuration">Scope-specific configuration, copied at construction.</param>
    /// <param name="memoryLimit">Maximum simultaneously reserved bytes.</param>
    /// <param name="concurrencyLimit">Maximum simultaneous leases.</param>
    internal ExtensionHostPolicy(IEnumerable<string> capabilities, IReadOnlyDictionary<string, string> configuration, long memoryLimit, int concurrencyLimit)
    {
        ArgumentNullException.ThrowIfNull(capabilities);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentOutOfRangeException.ThrowIfNegative(memoryLimit);
        ArgumentOutOfRangeException.ThrowIfNegative(concurrencyLimit);
        var grants = ImmutableHashSet.CreateBuilder<string>(StringComparer.Ordinal);
        foreach (var capability in capabilities)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(capability);
            _ = grants.Add(capability);
        }

        var settings = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        foreach (var pair in configuration)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(pair.Key);
            ArgumentNullException.ThrowIfNull(pair.Value);
            settings.Add(pair.Key, pair.Value);
        }

        _capabilities = grants.ToImmutable();
        Configuration = settings.ToImmutable();
        Budget = new(memoryLimit, concurrencyLimit);
    }

    /// <summary>Gets immutable scope configuration; callers must not serialize secrets into this map.</summary>
    internal ImmutableDictionary<string, string> Configuration { get; }

    /// <summary>Gets the shared account for this scope.</summary>
    internal ExtensionResourceBudget Budget { get; }

    /// <summary>Checks all declared operations before executing application code.</summary>
    /// <param name="requiredCapabilities">Declared named operations.</param>
    /// <exception cref="InvalidOperationException">An operation is not granted.</exception>
    internal void Demand(IEnumerable<string> requiredCapabilities)
    {
        ArgumentNullException.ThrowIfNull(requiredCapabilities);
        foreach (var capability in requiredCapabilities)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(capability);
            if (!_capabilities.Contains(capability))
            {
                throw new InvalidOperationException("ExtensionCapabilityDenied");
            }
        }
    }

    /// <summary>Awaits activation while retaining its reservation through callback cleanup.</summary>
    /// <typeparam name="T">Factory result.</typeparam>
    /// <param name="requiredCapabilities">Declared capabilities.</param>
    /// <param name="configurationKeys">Declared visible configuration keys.</param>
    /// <param name="memoryBytes">Reserved bytes.</param>
    /// <param name="factory">Cooperatively cancellable factory, including asynchronous rollback.</param>
    /// <param name="cancellationToken">Explicit cancellation signal.</param>
    /// <returns>The activated service.</returns>
    internal async ValueTask<T> ActivateAsync<T>(
        IEnumerable<string> requiredCapabilities,
        IEnumerable<string> configurationKeys,
        long memoryBytes,
        Func<ImmutableDictionary<string, string>, CancellationToken, ValueTask<T>> factory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(configurationKeys);
        Demand(requiredCapabilities);
        var settings = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        foreach (var key in configurationKeys)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            if (Configuration.TryGetValue(key, out var value))
            {
                settings[key] = value;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        using var lease = Budget.Reserve(memoryBytes);
        return await factory(settings.ToImmutable(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs activation with automatic reservation rollback on success or failure.</summary>
    /// <typeparam name="T">Factory result.</typeparam>
    /// <param name="requiredCapabilities">Declared capabilities.</param>
    /// <param name="memoryBytes">Activation memory reservation.</param>
    /// <param name="factory">Trusted application callback.</param>
    /// <returns>Activated service.</returns>
    internal T Activate<T>(IEnumerable<string> requiredCapabilities, long memoryBytes, Func<ImmutableDictionary<string, string>, T> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Demand(requiredCapabilities);
        using var lease = Budget.Reserve(memoryBytes);
        return factory(Configuration);
    }
}
