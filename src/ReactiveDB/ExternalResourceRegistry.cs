// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>
/// Host-scoped external resource lifecycle bindings. Registration is separate from provisioning;
/// these bindings are not persistent database catalog objects. Callbacks must implement idempotent
/// teardown using the generation and operation identities, including after a partial failure.
/// </summary>
[System.Diagnostics.DebuggerDisplay("Resources = {_resources.Count}, Bindings = {_bindings.Count}")]
public sealed class ExternalResourceRegistry
{
    /// <summary>Trusted providers by name.</summary>
    private readonly Dictionary<string, Provider> _providers = SqlSession.CreateRegistry<Provider>();

    /// <summary>Published host bindings.</summary>
    private readonly Dictionary<string, ExternalResourceHandle> _bindings = SqlSession.CreateRegistry<ExternalResourceHandle>();

    /// <summary>Live owned generations.</summary>
    private readonly HashSet<ExternalResourceHandle> _resources = [];

    /// <summary>Generations requiring remediation.</summary>
    private readonly HashSet<ExternalResourceHandle> _cleanup = [];

    /// <summary>Explicit host teardown authorization.</summary>
    private readonly Func<ExternalResourceHandle, bool> _approveTeardown;

    /// <summary>Serializes registry changes.</summary>
    private readonly Lock _gate = new();

    /// <summary>Initializes a new instance of the <see cref="ExternalResourceRegistry"/> class.</summary>
    /// <param name="approveTeardown">Host policy explicitly approving each irreversible teardown attempt.</param>
    public ExternalResourceRegistry(Func<ExternalResourceHandle, bool> approveTeardown)
    {
        ArgumentNullException.ThrowIfNull(approveTeardown);
        _approveTeardown = approveTeardown;
    }

    /// <summary>Gets a snapshot of resources requiring cleanup after registration or teardown failure.</summary>
    /// <returns>Resources requiring remediation with stable teardown identities.</returns>
    public IReadOnlyList<ExternalResourceHandle> GetPendingCleanup()
    {
        lock (_gate)
        {
            var result = new ExternalResourceHandle[_cleanup.Count];
            _cleanup.CopyTo(result);
            return result;
        }
    }

    /// <summary>Registers trusted host callbacks; SQL text can never supply executable deleter code.</summary>
    /// <param name="name">Provider identifier.</param>
    /// <param name="create">Creates or adopts a resource for an owner and returns its opaque provider payload.</param>
    /// <param name="destroy">Validates the owner and payload and tears down precisely the supplied generation.</param>
    public void RegisterExternalResourceType(string name, Func<string, string> create, Action<string, string, Guid, Guid> destroy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(create);
        ArgumentNullException.ThrowIfNull(destroy);
        lock (_gate)
        {
            _providers.Add(name, new(create, destroy));
        }
    }

    /// <summary>Provisions a resource without creating a named binding.</summary>
    /// <param name="type">Previously registered provider.</param>
    /// <param name="owner">Authorized host owner.</param>
    /// <returns>An unforgeable handle belonging to this registry.</returns>
    /// <exception cref="ArgumentException">The provider name or owner is null or blank.</exception>
    /// <exception cref="KeyNotFoundException">No provider has this name.</exception>
    public ExternalResourceHandle CreateExternalResource(string type, string owner)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        lock (_gate)
        {
            var handle = new ExternalResourceHandle(type, owner, _providers[type].Create(owner));
            _ = _resources.Add(handle);
            return handle;
        }
    }

    /// <summary>Publishes a binding without another allocation; failed publication records pending cleanup.</summary>
    /// <param name="type">Provider expected by the binding.</param>
    /// <param name="name">Binding name.</param>
    /// <param name="handle">Live resource generation provisioned by this registry.</param>
    /// <exception cref="ArgumentException">The binding is invalid or belongs to another provider.</exception>
    public void RegisterExternalResource(string type, string name, ExternalResourceHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        lock (_gate)
        {
            RequireOwned(handle);
            try
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(type);
                ArgumentException.ThrowIfNullOrWhiteSpace(name);
                if (!StringComparer.OrdinalIgnoreCase.Equals(type, handle.Type))
                {
                    throw new ArgumentException("The resource provider does not match the binding.", nameof(type));
                }

                _bindings.Add(name, handle);
                _ = _cleanup.Remove(handle);
            }
            catch
            {
                _ = _cleanup.Add(handle);
                throw;
            }
        }
    }

    /// <summary>Removes only a named binding, without releasing the physical resource.</summary>
    /// <param name="name">Binding name.</param>
    /// <returns>Whether a binding was removed.</returns>
    /// <exception cref="ArgumentException">The binding name is null or blank.</exception>
    public bool DeregisterExternalResource(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        lock (_gate)
        {
            return _bindings.Remove(name);
        }
    }

    /// <summary>Invokes only the trusted provider after explicit host approval; failure remains retryable.</summary>
    /// <param name="handle">Exact resource generation and teardown operation to retry.</param>
    /// <exception cref="InvalidOperationException">The resource still has published bindings.</exception>
    /// <exception cref="UnauthorizedAccessException">The host denied irreversible teardown.</exception>
    public void DestroyExternalResource(ExternalResourceHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        lock (_gate)
        {
            RequireOwned(handle);
            if (_bindings.ContainsValue(handle))
            {
                throw new InvalidOperationException("Deregister all resource bindings before teardown.");
            }

            _ = _cleanup.Add(handle);
            if (!_approveTeardown(handle))
            {
                throw new UnauthorizedAccessException("The host policy did not approve irreversible teardown.");
            }

            _providers[handle.Type].Destroy(handle.Owner, handle.Payload, handle.Generation, handle.OperationId);
            _ = _resources.Remove(handle);
            _ = _cleanup.Remove(handle);
        }
    }

    /// <summary>Validates exact generation ownership.</summary>
    /// <param name="handle">Requested resource generation.</param>
    /// <exception cref="ArgumentException">The handle is foreign or no longer live.</exception>
    private void RequireOwned(ExternalResourceHandle handle)
    {
        if (!_resources.Contains(handle))
        {
            throw new ArgumentException("The resource generation is not live in this registry.", nameof(handle));
        }
    }

    /// <summary>Trusted lifecycle callbacks.</summary>
    /// <param name="Create">Provisioning callback.</param>
    /// <param name="Destroy">Idempotent teardown callback.</param>
    private sealed record Provider(Func<string, string> Create, Action<string, string, Guid, Guid> Destroy);
}
