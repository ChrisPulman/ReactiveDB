// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Runtime.ExceptionServices;

namespace ReactiveDB;

/// <summary>Owns one database's statically rooted extension instances.</summary>
/// <typeparam name="TEntry">Immutable catalog entry.</typeparam>
/// <typeparam name="TService">Published service contract.</typeparam>
internal sealed class StaticExtensionLifecycle<TEntry, TService> : IAsyncDisposable
    where TService : class
{
    /// <summary>Stores lifecycle state or its immutable adapter.</summary>
    private readonly Lock _sync = new();

    /// <summary>Stores lifecycle state or its immutable adapter.</summary>
    private readonly ImmutableArray<TEntry> _plan;

    /// <summary>Stores lifecycle state or its immutable adapter.</summary>
    private readonly Func<TEntry, string> _name;

    /// <summary>Stores lifecycle state or its immutable adapter.</summary>
    private readonly Func<TEntry, ImmutableArray<string>> _dependencies;

    /// <summary>Stores lifecycle state or its immutable adapter.</summary>
    private readonly Func<TEntry, CancellationToken, ValueTask<TService>> _activate;

    /// <summary>Stores lifecycle state or its immutable adapter.</summary>
    private readonly Func<TService, ValueTask> _dispose;

    /// <summary>Completion of the last queued operation.</summary>
    private Task _tail = Task.CompletedTask;

    /// <summary>Stores lifecycle state or its immutable adapter.</summary>
    private LifecycleSnapshot _snapshot = new(
        ImmutableDictionary.Create<string, TService>(StringComparer.Ordinal),
        ImmutableHashSet.Create<string>(StringComparer.Ordinal));

    /// <summary>Stores lifecycle state or its immutable adapter.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="StaticExtensionLifecycle{TEntry,TService}"/> class.</summary>
    /// <param name="plan">Dependency ordered catalog snapshot.</param>
    /// <param name="name">Selects an entry identifier.</param>
    /// <param name="dependencies">Selects explicit dependencies.</param>
    /// <param name="activate">Stages one service without external publication.</param>
    /// <param name="dispose">Releases a staged or published service.</param>
    /// <exception cref="ArgumentException">The plan is uninitialized.</exception>
    /// <exception cref="ArgumentNullException">An adapter is null.</exception>
    internal StaticExtensionLifecycle(
        ImmutableArray<TEntry> plan,
        Func<TEntry, string> name,
        Func<TEntry, ImmutableArray<string>> dependencies,
        Func<TEntry, CancellationToken, ValueTask<TService>> activate,
        Func<TService, ValueTask> dispose)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(dependencies);
        ArgumentNullException.ThrowIfNull(activate);
        ArgumentNullException.ThrowIfNull(dispose);
        if (plan.IsDefault)
        {
            throw new ArgumentException("A catalog snapshot is required.", nameof(plan));
        }

        _plan = plan;
        _name = name;
        _dependencies = dependencies;
        _activate = activate;
        _dispose = dispose;
    }

    /// <summary>Gets the atomically published immutable dispatch snapshot.</summary>
    internal ImmutableDictionary<string, TService> Loaded => Volatile.Read(ref _snapshot).Loaded;

    /// <summary>Gets successfully installed static identifiers.</summary>
    internal ImmutableHashSet<string> Installed => Volatile.Read(ref _snapshot).Installed;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        var lease = Queue();
        await lease.Previous.ConfigureAwait(false);
        try
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            var services = new List<TService>();
            foreach (var entry in _plan)
            {
                if (Loaded.TryGetValue(_name(entry), out var service))
                {
                    services.Add(service);
                }
            }

            Volatile.Write(ref _snapshot, new(Loaded.Clear(), Installed.Clear()));
            await ReleaseAsync(services).ConfigureAwait(false);
        }
        finally
        {
            lease.Completion.SetResult();
        }
    }

    /// <summary>Captures both lifecycle collections from one atomic publication.</summary>
    /// <returns>The immutable published lifecycle state.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal LifecycleSnapshot CaptureSnapshot() => Volatile.Read(ref _snapshot);

    /// <summary>Executes static installation or loading for one explicit identifier.</summary>
    /// <param name="name">Catalog identifier.</param>
    /// <param name="install">Whether installation was requested.</param>
    /// <param name="load">Whether loading was requested.</param>
    /// <param name="cancellationToken">Cancels staging before publication.</param>
    /// <returns>Completion of the operation.</returns>
    /// <exception cref="ArgumentException">The command or identifier is invalid.</exception>
    /// <exception cref="ObjectDisposedException">The database scope has ended.</exception>
    internal async ValueTask ExecuteAsync(string name, bool install, bool load, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var lease = Queue();
        await lease.Previous.ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            cancellationToken.ThrowIfCancellationRequested();
            var required = new HashSet<string>(StringComparer.Ordinal) { name };
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in _plan)
            {
                _ = known.Add(_name(entry));
            }

            if (!known.Contains(name))
            {
                throw new ArgumentException(
                    $"ExtensionNotBundled: the build does not contain a registered extension named '{name}'; publish an application image that includes its static descriptor.",
                    nameof(name));
            }

            if (!install && !load)
            {
                throw new ArgumentException("An installation or load operation is required.", nameof(load));
            }

            if (!load)
            {
                Volatile.Write(ref _snapshot, CaptureSnapshot() with { Installed = Installed.Add(name) });
                return;
            }

            for (var index = _plan.Length - 1; index >= 0; index--)
            {
                var entry = _plan[index];
                if (required.Contains(_name(entry)))
                {
                    required.UnionWith(_dependencies(entry));
                }
            }

            await ActivateAsync(required, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lease.Completion.SetResult();
        }
    }

    /// <summary>Reduces a failed activation to a code without its message.</summary>
    /// <param name="exception">Activation failure.</param>
    /// <returns>Catalog code.</returns>
    private static ExtensionCatalogFailure Classify(Exception exception) => exception switch
    {
        ExtensionException { IsDenied: true } => ExtensionCatalogFailure.PolicyDenied,
        ExtensionException { Code: ExtensionErrorCode.ResourceLimit } => ExtensionCatalogFailure.ResourceLimit,
        _ => ExtensionCatalogFailure.ActivationFailed,
    };

    /// <summary>Queues an operation without owning disposable synchronization resources.</summary>
    /// <returns>Predecessor completion and the current release signal.</returns>
    private (Task Previous, TaskCompletionSource Completion) Queue()
    {
        lock (_sync)
        {
            var previous = _tail;
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _tail = completion.Task;
            return (previous, completion);
        }
    }

    /// <summary>Stages and publishes required entries.</summary>
    /// <param name="required">Required identifiers.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>Completion of activation.</returns>
    /// <exception cref="InvalidOperationException">A dependency is unavailable.</exception>
    /// <exception cref="ArgumentNullException">A factory returned null.</exception>
    private async ValueTask ActivateAsync(HashSet<string> required, CancellationToken cancellationToken)
    {
        var staged = Loaded.ToBuilder();
        var created = new List<TService>();
        ExceptionDispatchInfo? failure = null;
        var current = string.Empty;
        try
        {
            foreach (var entry in _plan)
            {
                var id = _name(entry);
                if (!required.Contains(id) || staged.ContainsKey(id))
                {
                    continue;
                }

                current = id;
                if (_dependencies(entry).Any(dependency => !staged.ContainsKey(dependency)))
                {
                    throw new InvalidOperationException("Dependencies must precede their dependent in the catalog plan.");
                }

                var service = await _activate(entry, cancellationToken).ConfigureAwait(false);
                ArgumentNullException.ThrowIfNull(service);
                created.Add(service);
                staged.Add(id, service);
            }

            cancellationToken.ThrowIfCancellationRequested();
            Volatile.Write(ref _snapshot, new(staged.ToImmutable(), Installed.Union(required)) { Failures = CaptureSnapshot().Failures.RemoveRange(required) });
        }
        catch (Exception exception)
        {
            failure = ExceptionDispatchInfo.Capture(exception);
            if (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                var snapshot = CaptureSnapshot();
                Volatile.Write(ref _snapshot, snapshot with { Failures = snapshot.Failures.SetItem(current, Classify(exception)) });
            }
        }

        if (failure is not null)
        {
            await ReleaseAsync(created).ConfigureAwait(false);
        }

        failure?.Throw();
    }

    /// <summary>Releases all instances in reverse dependency order.</summary>
    /// <param name="services">Owned instances in creation order.</param>
    /// <returns>Completion of cleanup.</returns>
    /// <exception cref="AggregateException">One or more releases failed.</exception>
    private async ValueTask ReleaseAsync(List<TService> services)
    {
        List<Exception>? failures = null;
        for (var index = services.Count - 1; index >= 0; index--)
        {
            try
            {
                await _dispose(services[index]).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                (failures ??= []).Add(exception);
            }
        }

        if (failures is not null)
        {
            throw new AggregateException(failures);
        }
    }

    /// <summary>One atomic database extension state.</summary>
    /// <param name="Loaded">Published services.</param>
    /// <param name="Installed">Successfully installed identifiers.</param>
    internal sealed record LifecycleSnapshot(ImmutableDictionary<string, TService> Loaded, ImmutableHashSet<string> Installed)
    {
        /// <summary>Gets the outcome of the last failed activation by identifier. A successful activation removes it.</summary>
        internal ImmutableDictionary<string, ExtensionCatalogFailure> Failures { get; init; } =
            ImmutableDictionary.Create<string, ExtensionCatalogFailure>(StringComparer.Ordinal);
    }
}
