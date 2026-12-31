// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes one extension that is compiled into the application.</summary>
/// <remarks>The description is complete before activation, so the registry can check identities, dependencies and exports without running any callback.</remarks>
[System.Diagnostics.DebuggerDisplay("{Name} {Version}")]
public sealed class ApplicationExtension
{
    /// <summary>Contract version of this engine.</summary>
    internal const string Contract = "1.0.0";

    /// <summary>Host callback.</summary>
    private readonly ApplicationExtensionActivator _activate;

    /// <summary>Initializes a new instance of the <see cref="ApplicationExtension"/> class.</summary>
    /// <param name="name">Lowercase ASCII identifier used by INSTALL and LOAD.</param>
    /// <param name="version">Semantic version of the extension.</param>
    /// <param name="exports">Names of all functions that the activation creates. Each name starts with <c>app_</c>.</param>
    /// <param name="activate">Creates the functions.</param>
    /// <exception cref="ArgumentException">An export is not a valid function name.</exception>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public ApplicationExtension(string name, string version, IEnumerable<string> exports, ApplicationExtensionActivator activate)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(exports);
        ArgumentNullException.ThrowIfNull(activate);
        Name = name;
        Version = version;
        Exports = [.. exports];
        foreach (var export in Exports)
        {
            ArgumentNullException.ThrowIfNull(export);
            if (!SqlExtensionTypes.IsName(export))
            {
                throw new ArgumentException("Exports require app_ followed by ASCII letters, digits or underscores.", nameof(exports));
            }
        }

        _activate = activate;
    }

    /// <summary>Gets the extension contract version of this engine.</summary>
    public static string EngineContractVersion => Contract;

    /// <summary>Gets the identifier.</summary>
    public string Name { get; }

    /// <summary>Gets the semantic version.</summary>
    public string Version { get; }

    /// <summary>Gets the names of the functions.</summary>
    public IReadOnlyList<string> Exports { get; }

    /// <summary>Gets the lowest supported engine contract version.</summary>
    public string MinimumEngineVersion { get; init; } = Contract;

    /// <summary>Gets the highest supported engine contract version.</summary>
    public string MaximumEngineVersion { get; init; } = Contract;

    /// <summary>Gets the extensions that are activated first.</summary>
    public IReadOnlyList<string> Dependencies { get; init => field = [.. value]; } = [];

    /// <summary>Gets the configuration keys that the activation can read.</summary>
    public IReadOnlyList<string> ConfigurationKeys { get; init => field = [.. value]; } = [];

    /// <summary>Gets the operations that the host policy must grant.</summary>
    public IReadOnlyList<string> RequiredCapabilities { get; init => field = [.. value]; } = [];

    /// <summary>Gets the secrets that the host policy must grant.</summary>
    public IReadOnlyList<string> SecretNames { get; init => field = [.. value]; } = [];

    /// <summary>Gets the features shown in the extension catalog.</summary>
    public IReadOnlyList<string> Capabilities { get; init => field = [.. value]; } = [];

    /// <summary>Gets the name of the experimental feature that this extension provides, or null for a stable extension.</summary>
    /// <remarks>A host can disable experimental features with <see cref="ExtensionHostPolicy.AllowExperimental"/>.</remarks>
    public string? ExperimentalCapability { get; init; }

    /// <summary>Gets the bytes reserved while the activation runs.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public long ActivationMemoryBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    }

    /// <summary>Gets the version of the objects that this extension stores in a database, or zero when it stores none.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    /// <remarks>Increase the version when the payload format changes. The extension must read every earlier version.</remarks>
    public int StorageVersion
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    }

    /// <summary>Creates the registry entry.</summary>
    /// <returns>Validated immutable metadata.</returns>
    /// <exception cref="ArgumentException">An identifier, version or repeated name is invalid.</exception>
    internal StaticExtensionDescriptor<object, SqlStatementBindings> Describe()
    {
        string[] capabilities = ExperimentalCapability is { } experimental ? [.. Capabilities, experimental] : [.. Capabilities];
        return new(
            Name,
            Version,
            (MinimumEngineVersion, MaximumEngineVersion),
            Dependencies,
            Exports,
            (ConfigurationKeys, RequiredCapabilities, capabilities),
            static context => ((ExtensionActivationContext)context).Services!) { Application = this };
    }

    /// <summary>Runs the activation and releases everything it acquired when it fails.</summary>
    /// <param name="context">Granted services.</param>
    /// <param name="token">Activation cancellation.</param>
    /// <returns>Completion after the functions are stored in the context.</returns>
    /// <exception cref="ExtensionException">The activation failed.</exception>
    internal async ValueTask StartAsync(ExtensionActivationContext context, CancellationToken token)
    {
        var services = new ApplicationExtensionServices();
        try
        {
            services = await _activate(context, token).ConfigureAwait(false)
                ?? throw new ExtensionException(ExtensionErrorCode.ActivationFailed, Name, ExtensionPhase.Activation, "The activation returned no services.");
            token.ThrowIfCancellationRequested();
            context.Services = services.Bind(Exports, context);
        }
        catch (Exception error)
        {
            // The activation error explains the failure. A second error from the cleanup would hide it.
            await services.CloseAsync(context).AsTask().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            token.ThrowIfCancellationRequested();
            throw ExtensionException.Sanitize(error, Name, ExtensionPhase.Activation);
        }
    }
}
