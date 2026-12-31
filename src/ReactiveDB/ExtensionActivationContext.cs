// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Supplies the services that the host granted to one active extension.</summary>
/// <remarks>The context stays valid until the extension is released. Its services never give more access than the host policy.</remarks>
[System.Diagnostics.DebuggerDisplay("{ExtensionName}")]
public sealed class ExtensionActivationContext
{
    /// <summary>Protects the outstanding reservations.</summary>
    private readonly Lock _gate = new();

    /// <summary>Reservations released with the extension.</summary>
    private readonly HashSet<Reservation> _reservations = [];

    /// <summary>Shared account of the host policy.</summary>
    private readonly ExtensionResourceBudget _budget;

    /// <summary>Reads the latest committed catalog.</summary>
    private readonly Func<DatabaseSnapshot> _catalog;

    /// <summary>Newest object version that the extension reads.</summary>
    private readonly int _storageVersion;

    /// <summary>Whether the extension was released.</summary>
    private bool _released;

    /// <summary>Initializes a new instance of the <see cref="ExtensionActivationContext"/> class.</summary>
    /// <param name="extension">Activated extension.</param>
    /// <param name="policy">Host grants.</param>
    /// <param name="configuration">Declared configuration values.</param>
    /// <param name="catalog">Reads the latest committed catalog.</param>
    internal ExtensionActivationContext(ApplicationExtension extension, ExtensionHostPolicy policy, ImmutableDictionary<string, string> configuration, Func<DatabaseSnapshot> catalog)
    {
        ExtensionName = extension.Name;
        Configuration = configuration;
        Files = new(extension.Name, policy);
        Endpoints = new(extension.Name, policy);
        Secrets = new(extension.Name, extension.SecretNames, policy);
        _budget = policy.Budget;
        _catalog = catalog;
        _storageVersion = extension.StorageVersion;
    }

    /// <summary>Gets the extension identity.</summary>
    public string ExtensionName { get; }

    /// <summary>Gets the configuration values whose keys the extension declares.</summary>
    public IReadOnlyDictionary<string, string> Configuration { get; }

    /// <summary>Gets the granted file access.</summary>
    public ExtensionFileAccess Files { get; }

    /// <summary>Gets the granted network addresses.</summary>
    public ExtensionEndpointAccess Endpoints { get; }

    /// <summary>Gets the granted secrets.</summary>
    public ExtensionSecretAccess Secrets { get; }

    /// <summary>Gets the latest committed catalog.</summary>
    public DatabaseSnapshot Catalog => _catalog();

    /// <summary>Gets or sets the functions produced by the activation.</summary>
    internal SqlStatementBindings? Services { get; set; }

    /// <summary>Reads an object that belongs to this extension, also before the activation is complete.</summary>
    /// <param name="name">Object name.</param>
    /// <returns>The latest committed object, or null.</returns>
    /// <exception cref="ExtensionException">A newer version of the extension wrote the object.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ExtensionObject? ReadObject(string name) => ExtensionObjectStore.Find(Catalog.Definitions, ExtensionName, name, _storageVersion);

    /// <summary>Counts memory that the extension keeps, such as an index or a buffer.</summary>
    /// <param name="bytes">Nonnegative byte count.</param>
    /// <returns>Reservation. It ends when it is disposed or when the extension is released.</returns>
    /// <exception cref="ExtensionException">The memory limit of the host policy is exhausted.</exception>
    /// <exception cref="ObjectDisposedException">The extension was released.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IDisposable ReserveMemory(long bytes) => Reserve(bytes, 0);

    /// <summary>Counts one running operation and its memory against the host policy.</summary>
    /// <param name="bytes">Nonnegative byte count.</param>
    /// <returns>Reservation. Dispose it when the operation ends.</returns>
    /// <exception cref="ExtensionException">The memory or concurrency limit of the host policy is exhausted.</exception>
    /// <exception cref="ObjectDisposedException">The extension was released.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IDisposable BeginWork(long bytes) => Reserve(bytes, 1);

    /// <summary>Ends all reservations and refuses new ones.</summary>
    internal void Release()
    {
        Reservation[] pending;
        lock (_gate)
        {
            _released = true;
            pending = [.. _reservations];
        }

        foreach (var reservation in pending)
        {
            reservation.Dispose();
        }
    }

    /// <summary>Reserves resources and records their owner.</summary>
    /// <param name="bytes">Byte count.</param>
    /// <param name="slots">Running operations.</param>
    /// <returns>Tracked reservation.</returns>
    private Reservation Reserve(long bytes, int slots)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_released, this);
            var reservation = new Reservation(this, _budget.Reserve(bytes, slots));
            _ = _reservations.Add(reservation);
            return reservation;
        }
    }

    /// <summary>Removes a reservation from its owner before releasing it.</summary>
    /// <param name="owner">Owning context.</param>
    /// <param name="lease">Budget lease, which releases once.</param>
    private sealed class Reservation(ExtensionActivationContext owner, IDisposable lease) : IDisposable
    {
        /// <inheritdoc/>
        public void Dispose()
        {
            lock (owner._gate)
            {
                _ = owner._reservations.Remove(this);
            }

            lease.Dispose();
        }
    }
}
