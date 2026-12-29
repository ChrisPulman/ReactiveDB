// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks trusted external lifecycle ownership, cleanup and irreversible teardown policy.</summary>
public sealed class ExternalResourceRegistryTests
{
    /// <summary>Trusted test provider.</summary>
    private const string ProviderName = "files";

    /// <summary>First resource owner.</summary>
    private const string Alice = "alice";

    /// <summary>Opaque provider payload.</summary>
    private const string Payload = "payload";

    /// <summary>Resource owner.</summary>
    private const string Owner = "owner";

    /// <summary>Shared binding name.</summary>
    private const string BindingName = "current";

    /// <summary>Expected provider teardown attempts.</summary>
    private const int AttemptCount = 2;

    /// <summary>Provisioning, binding and deregistration have independent effects.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LifecycleKeepsProvisioningSeparate()
    {
        var creates = 0;
        var destroys = 0;
        var registry = new ExternalResourceRegistry(static _ => true);
        string? actualOwner = null;
        string? actualPayload = null;
        Guid actualGeneration = default;
        Guid actualOperation = default;
        registry.RegisterExternalResourceType(
            ProviderName,
            owner =>
            {
                creates++;
                return $"{owner}/payload";
            },
            (owner, payload, generation, operation) =>
            {
                destroys++;
                actualOwner = owner;
                actualPayload = payload;
                actualGeneration = generation;
                actualOperation = operation;
            });
        var handle = registry.CreateExternalResource(ProviderName, Alice);
        await Assert.That(handle.Type).IsEqualTo(ProviderName);
        await Assert.That(handle.Owner).IsEqualTo(Alice);
        registry.RegisterExternalResource("FILES", "first", handle);
        registry.RegisterExternalResource(ProviderName, "second", handle);
        await Assert.That(creates).IsEqualTo(1);
        await Assert.That(() => registry.DestroyExternalResource(handle)).Throws<InvalidOperationException>();
        await Assert.That(registry.DeregisterExternalResource("FIRST")).IsTrue();
        await Assert.That(() => registry.DestroyExternalResource(handle)).Throws<InvalidOperationException>();
        await Assert.That(registry.DeregisterExternalResource("second")).IsTrue();
        await Assert.That(registry.DeregisterExternalResource("absent")).IsFalse();
        await Assert.That(destroys).IsEqualTo(0);
        registry.DestroyExternalResource(handle);
        await Assert.That(destroys).IsEqualTo(1);
        await Assert.That(actualOwner).IsEqualTo(Alice);
        await Assert.That(actualPayload).IsEqualTo("alice/payload");
        await Assert.That(actualGeneration).IsEqualTo(handle.Generation);
        await Assert.That(actualOperation).IsEqualTo(handle.OperationId);
        await Assert.That(registry.GetPendingCleanup().Count).IsEqualTo(0);
        await Assert.That(() => registry.DestroyExternalResource(handle)).Throws<ArgumentException>();
    }

    /// <summary>Duplicate publication preserves the previous binding and gives an actionable cleanup handle.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedPublicationCanRetryWithoutDestroyingReplacement()
    {
        var destroyed = new List<Guid>();
        var registry = new ExternalResourceRegistry(static _ => true);
        registry.RegisterExternalResourceType(ProviderName, static _ => Payload, (_, _, generation, _) => destroyed.Add(generation));
        var old = registry.CreateExternalResource(ProviderName, Owner);
        var replacement = registry.CreateExternalResource(ProviderName, Owner);
        registry.RegisterExternalResource(ProviderName, BindingName, replacement);
        await Assert.That(() => registry.RegisterExternalResource(ProviderName, BindingName, old)).Throws<ArgumentException>();
        await Assert.That(registry.GetPendingCleanup()[0]).IsEqualTo(old);
        registry.DestroyExternalResource(old);
        await Assert.That(destroyed[0]).IsEqualTo(old.Generation);
        await Assert.That(() => registry.DestroyExternalResource(replacement)).Throws<InvalidOperationException>();
        await Assert.That(() => registry.RegisterExternalResource(ProviderName, "stale", old)).Throws<ArgumentException>();
        await Assert.That(registry.DeregisterExternalResource(BindingName)).IsTrue();
        await Assert.That(() => registry.RegisterExternalResource("other", "wrong", replacement)).Throws<ArgumentException>();
        await Assert.That(registry.GetPendingCleanup()[0]).IsEqualTo(replacement);
        registry.RegisterExternalResource(ProviderName, "retry", replacement);
        await Assert.That(registry.GetPendingCleanup().Count).IsEqualTo(0);
    }

    /// <summary>Denied and failed teardown retain the same generation and operation on retry.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TeardownRequiresApprovalAndRetriesExactOperation()
    {
        var approved = false;
        var fail = true;
        var operations = new List<Guid>();
        var registry = new ExternalResourceRegistry(_ => approved);
        registry.RegisterExternalResourceType(ProviderName, static _ => Payload, (_, _, _, operation) =>
        {
            operations.Add(operation);
            if (fail)
            {
                throw new IOException("Provider unavailable.");
            }
        });
        var handle = registry.CreateExternalResource(ProviderName, Owner);
        await Assert.That(() => registry.DestroyExternalResource(handle)).Throws<UnauthorizedAccessException>();
        await Assert.That(operations.Count).IsEqualTo(0);
        await Assert.That(registry.GetPendingCleanup()[0]).IsEqualTo(handle);
        approved = true;
        await Assert.That(() => registry.DestroyExternalResource(handle)).Throws<IOException>();
        await Assert.That(registry.GetPendingCleanup()[0]).IsEqualTo(handle);
        fail = false;
        registry.DestroyExternalResource(handle);
        await Assert.That(operations.Count).IsEqualTo(AttemptCount);
        await Assert.That(operations.TrueForAll(operation => operation == handle.OperationId)).IsTrue();
        await Assert.That(registry.GetPendingCleanup().Count).IsEqualTo(0);
    }

    /// <summary>Rejects invalid providers, arguments, foreign handles and failed provisioning.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidRegistrationAndOwnership()
    {
        await Assert.That(static () => new ExternalResourceRegistry(null!)).Throws<ArgumentNullException>();
        var registry = new ExternalResourceRegistry(static _ => true);
        await Assert.That(() => registry.RegisterExternalResourceType(" ", static _ => string.Empty, static (_, _, _, _) => { })).Throws<ArgumentException>();
        await Assert.That(() => registry.RegisterExternalResourceType(ProviderName, null!, static (_, _, _, _) => { })).Throws<ArgumentNullException>();
        await Assert.That(() => registry.RegisterExternalResourceType(ProviderName, static _ => string.Empty, null!)).Throws<ArgumentNullException>();
        registry.RegisterExternalResourceType(ProviderName, static _ => Payload, static (_, _, _, _) => { });
        await Assert.That(() => registry.RegisterExternalResourceType("FILES", static _ => string.Empty, static (_, _, _, _) => { })).Throws<ArgumentException>();
        await Assert.That(() => registry.CreateExternalResource("missing", Owner)).Throws<KeyNotFoundException>();
        await Assert.That(() => registry.CreateExternalResource(null!, Owner)).Throws<ArgumentNullException>();
        await Assert.That(() => registry.CreateExternalResource(" ", Owner)).Throws<ArgumentException>();
        await Assert.That(() => registry.DeregisterExternalResource(" ")).Throws<ArgumentException>();
        await Assert.That(() => registry.CreateExternalResource(ProviderName, " ")).Throws<ArgumentException>();
        registry.RegisterExternalResourceType("failure", static _ => throw new IOException(), static (_, _, _, _) => { });
        await Assert.That(() => registry.CreateExternalResource("failure", Owner)).Throws<IOException>();
        var handle = registry.CreateExternalResource(ProviderName, Owner);
        await Assert.That(() => registry.RegisterExternalResource(null!, BindingName, handle)).Throws<ArgumentNullException>();
        await Assert.That(registry.GetPendingCleanup()[0]).IsEqualTo(handle);
        await Assert.That(() => registry.RegisterExternalResource(ProviderName, " ", handle)).Throws<ArgumentException>();
        await Assert.That(registry.GetPendingCleanup()[0]).IsEqualTo(handle);
        await Assert.That(() => registry.RegisterExternalResource(ProviderName, "name", null!)).Throws<ArgumentNullException>();
        await Assert.That(() => registry.DestroyExternalResource(null!)).Throws<ArgumentNullException>();
        var foreign = new ExternalResourceRegistry(static _ => true);
        await Assert.That(() => foreign.RegisterExternalResource(ProviderName, "name", handle)).Throws<ArgumentException>();
        await Assert.That(() => foreign.DestroyExternalResource(handle)).Throws<ArgumentException>();
        await Assert.That(foreign.GetPendingCleanup().Count).IsEqualTo(0);
    }
}
