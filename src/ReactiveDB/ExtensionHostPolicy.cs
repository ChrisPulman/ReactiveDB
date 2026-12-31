// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Immutable grants and limits of a host for the extensions in its image.</summary>
/// <remarks>
/// Files, endpoints, secrets and named capabilities are denied unless they are granted here. SQL cannot change a policy.
/// The policy limits access through the services of <see cref="ExtensionActivationContext"/>. It does not isolate application code,
/// which runs in the process of the host with its rights.
/// </remarks>
[System.Diagnostics.DebuggerDisplay("Capabilities = {_capabilities.Count}")]
public sealed class ExtensionHostPolicy
{
    /// <summary>Granted named operations.</summary>
    private readonly ImmutableHashSet<string> _capabilities;

    /// <summary>Initializes a new instance of the <see cref="ExtensionHostPolicy"/> class.</summary>
    /// <param name="capabilities">Explicit operation grants.</param>
    /// <param name="configuration">Scope-specific configuration, copied at construction.</param>
    /// <param name="memoryLimit">Maximum simultaneously reserved bytes.</param>
    /// <param name="concurrencyLimit">Maximum simultaneous leases.</param>
    public ExtensionHostPolicy(IEnumerable<string> capabilities, IReadOnlyDictionary<string, string> configuration, long memoryLimit, int concurrencyLimit)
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

    /// <summary>Gets the existing directories that extensions can read. The default is none.</summary>
    /// <exception cref="ArgumentException">A directory is a file-system root.</exception>
    /// <exception cref="DirectoryNotFoundException">A directory does not exist.</exception>
    public IReadOnlyList<string> FileRoots
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            var roots = ImmutableArray.CreateBuilder<SqlFileAccess>(value.Count);
            foreach (var root in value)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(root);
                roots.Add(SqlFileAccess.Grant(root)!);
            }

            Files = roots.ToImmutable();
            field = [.. value];
        }
    } = [];

    /// <summary>Gets a value indicating whether extensions can create and replace files in the granted directories. The default is false.</summary>
    public bool AllowFileWrites { get; init; }

    /// <summary>Gets the network addresses that extensions can use, such as <c>https://*.example.com/v1/</c>. The default is none.</summary>
    /// <exception cref="ArgumentException">A pattern is invalid.</exception>
    /// <remarks>A pattern has a scheme and a host. A port and a path prefix are optional. <c>*.</c> before the host covers its subdomains only.</remarks>
    public IReadOnlyList<string> EndpointPatterns
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            var patterns = ImmutableArray.CreateBuilder<ExtensionEndpointPattern>(value.Count);
            foreach (var pattern in value)
            {
                patterns.Add(ExtensionEndpointPattern.Parse(pattern));
            }

            Endpoints = patterns.ToImmutable();
            field = [.. value];
        }
    } = [];

    /// <summary>Gets the granted secret names and their resolvers. The default is none.</summary>
    /// <remarks>A resolver runs each time an extension asks for the secret. The engine never stores or reports its result.</remarks>
    public IReadOnlyDictionary<string, ExtensionSecretResolver> Secrets
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value.ToImmutableDictionary(StringComparer.Ordinal);
        }
    } = ImmutableDictionary<string, ExtensionSecretResolver>.Empty;

    /// <summary>Gets a value indicating whether experimental extensions can be activated. The default is true.</summary>
    public bool AllowExperimental { get; init; } = true;

    /// <summary>Gets the granted directories.</summary>
    internal ImmutableArray<SqlFileAccess> Files { get; private init; } = [];

    /// <summary>Gets the granted address patterns.</summary>
    internal ImmutableArray<ExtensionEndpointPattern> Endpoints { get; private init; } = [];

    /// <summary>Gets immutable scope configuration; callers must not serialize secrets into this map.</summary>
    internal ImmutableDictionary<string, string> Configuration { get; }

    /// <summary>Gets the shared account for this scope.</summary>
    internal ExtensionResourceBudget Budget { get; }

    /// <summary>Creates the policy of a host that sets none: no external resources and no limits.</summary>
    /// <returns>Independent policy.</returns>
    internal static ExtensionHostPolicy CreateDefault() => new([], ImmutableDictionary<string, string>.Empty, long.MaxValue, int.MaxValue);

    /// <summary>Checks all declared operations before executing application code.</summary>
    /// <param name="requiredCapabilities">Declared named operations.</param>
    /// <exception cref="ExtensionException">An operation is not granted.</exception>
    internal void Demand(IEnumerable<string> requiredCapabilities)
    {
        ArgumentNullException.ThrowIfNull(requiredCapabilities);
        foreach (var capability in requiredCapabilities)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(capability);
            if (!_capabilities.Contains(capability))
            {
                throw new ExtensionException(ExtensionErrorCode.CapabilityDenied, null, ExtensionPhase.Activation, $"The host policy does not grant capability '{capability}'.");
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
