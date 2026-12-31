// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Dispatches static extension SQL within one database scope.</summary>
/// <typeparam name="TContext">Statically registered host context.</typeparam>
/// <typeparam name="TService">Published service contract.</typeparam>
internal sealed class StaticExtensionCommandDispatcher<TContext, TService> : IAsyncDisposable
    where TService : class
{
    /// <summary>Validated immutable descriptor metadata.</summary>
    private readonly ImmutableArray<StaticExtensionDescriptor<TContext, TService>> _plan;

    /// <summary>Owns activation and publication for the validated registry plan.</summary>
    private readonly StaticExtensionLifecycle<StaticExtensionDescriptor<TContext, TService>, TService> _lifecycle;

    /// <summary>Initializes a new instance of the <see cref="StaticExtensionCommandDispatcher{TContext,TService}"/> class.</summary>
    /// <param name="registry">Database selected static registry.</param>
    /// <param name="engineVersion">Current engine contract version.</param>
    /// <param name="activate">Asynchronously stages services before publication.</param>
    /// <param name="dispose">Releases staged and published services.</param>
    internal StaticExtensionCommandDispatcher(
        StaticExtensionRegistry<TContext, TService> registry,
        string engineVersion,
        Func<StaticExtensionDescriptor<TContext, TService>, CancellationToken, ValueTask<TService>> activate,
        Func<TService, ValueTask> dispose)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _plan = registry.CreatePlan(engineVersion);
        _lifecycle = new(_plan, static entry => entry.Id, static entry => entry.Dependencies, activate, dispose);
    }

    /// <summary>Gets services published after completed activation.</summary>
    internal ImmutableDictionary<string, TService> Loaded => _lifecycle.Loaded;

    /// <summary>Gets installed static identifiers.</summary>
    internal ImmutableHashSet<string> Installed => _lifecycle.Installed;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => _lifecycle.DisposeAsync();

    /// <summary>Captures catalog metadata and one coherent published lifecycle state.</summary>
    /// <returns>Immutable rows in validated dependency order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ImmutableArray<ExtensionCatalogRow> CaptureCatalog() => CaptureCatalog(CaptureStatement());

    /// <summary>Projects metadata from a previously captured publication.</summary>
    /// <param name="snapshot">Publication shared with statement service dispatch.</param>
    /// <returns>Immutable catalog rows in validated plan order.</returns>
    internal ImmutableArray<ExtensionCatalogRow> CaptureCatalog(StaticExtensionLifecycle<StaticExtensionDescriptor<TContext, TService>, TService>.LifecycleSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return _plan.CaptureCatalog(snapshot.Installed, snapshot.Loaded.Keys, snapshot.Failures);
    }

    /// <summary>Finds a registered extension.</summary>
    /// <param name="id">Stable identifier.</param>
    /// <returns>Descriptor, or null when the build does not contain it.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal StaticExtensionDescriptor<TContext, TService>? Find(string id) => _plan.FirstOrDefault(entry => entry.Id == id);

    /// <summary>Captures an existing immutable lifecycle publication without allocation.</summary>
    /// <returns>One coherent service and installation snapshot.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal StaticExtensionLifecycle<StaticExtensionDescriptor<TContext, TService>, TService>.LifecycleSnapshot CaptureStatement() => _lifecycle.CaptureSnapshot();

    /// <summary>Executes recognized extension SQL and leaves unrelated SQL to its caller.</summary>
    /// <param name="sql">One SQL statement.</param>
    /// <param name="cancellationToken">Cancels activation before publication.</param>
    /// <returns>Whether the statement was an extension command.</returns>
    internal async ValueTask<bool> TryExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        if (!SqlExtensionCommand.TryParse(sql, out var command))
        {
            return false;
        }

        await _lifecycle.ExecuteAsync(command!.Name.ToLowerInvariant(), command.Install, command.Load, cancellationToken).ConfigureAwait(false);
        return true;
    }
}
