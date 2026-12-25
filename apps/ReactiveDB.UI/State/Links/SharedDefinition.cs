// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Links;

namespace ReactiveDB.UI.State.Links;

/// <summary>What the owner of a database shares, with whom, and where. It is stored beside the preferences and never in the database.</summary>
/// <param name="Location">Path of the database, which finds the definition again.</param>
internal sealed record SharedDefinition(string Location)
{
    /// <summary>Gets a value indicating whether only programs on this computer can connect.</summary>
    public bool OnlyThisComputer { get; init; } = true;

    /// <summary>Gets the TCP port, or 0 when none was chosen yet.</summary>
    public int Port { get; init; }

    /// <summary>Gets a value indicating whether sharing starts as soon as the database is opened.</summary>
    public bool StartsWithDatabase { get; init; }

    /// <summary>Gets the operations in the order of the owner.</summary>
    public IReadOnlyList<SharedOperation> Operations { get; init; } = [];

    /// <summary>Gets the invited clients, including those whose access was withdrawn.</summary>
    public IReadOnlyList<SharedClient> Clients { get; init; } = [];

    /// <summary>Gets a value indicating whether the owner has set up sharing.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal bool IsSetUp => Port != 0;

    /// <summary>Adds an operation, or replaces the one with the same name.</summary>
    /// <param name="previous">Name before a change, or null for a new operation.</param>
    /// <param name="operation">Operation.</param>
    /// <returns>The changed definition. Clients that were allowed to run the previous name can run the new one.</returns>
    internal SharedDefinition With(string? previous, SharedOperation operation)
    {
        var operations = new List<SharedOperation>(Operations);
        var index = operations.FindIndex(existing => existing.Name == previous);
        if (index < 0)
        {
            operations.Add(operation);
        }
        else
        {
            operations[index] = operation;
        }

        return this with { Operations = operations, Clients = previous is null || previous == operation.Name ? Clients : Renamed(previous, operation.Name) };
    }

    /// <summary>Adds a client, or replaces the one with the same certificate.</summary>
    /// <param name="client">Client.</param>
    /// <returns>The changed definition.</returns>
    internal SharedDefinition With(SharedClient client)
    {
        var clients = new List<SharedClient>(Clients);
        var index = clients.FindIndex(existing => existing.Fingerprint == client.Fingerprint);
        if (index < 0)
        {
            clients.Add(client);
        }
        else
        {
            clients[index] = client;
        }

        return this with { Clients = clients };
    }

    /// <summary>Removes an operation, also from the clients that could run it.</summary>
    /// <param name="name">Operation name.</param>
    /// <returns>The changed definition.</returns>
    internal SharedDefinition Without(string name)
    {
        var operations = new List<SharedOperation>(Operations);
        _ = operations.RemoveAll(operation => operation.Name == name);
        return this with { Operations = operations, Clients = Renamed(name, null) };
    }

    /// <summary>Forgets a client, which also withdraws its access.</summary>
    /// <param name="client">Client.</param>
    /// <returns>The changed definition.</returns>
    internal SharedDefinition Without(SharedClient client)
    {
        var clients = new List<SharedClient>(Clients);
        _ = clients.RemoveAll(existing => existing.Fingerprint == client.Fingerprint);
        return this with { Clients = clients };
    }

    /// <summary>Applies a new operation name to the lists of allowed operations.</summary>
    /// <param name="previous">Earlier name.</param>
    /// <param name="name">New name, or null when the operation was removed.</param>
    /// <returns>Changed clients.</returns>
    private List<SharedClient> Renamed(string previous, string? name)
    {
        var clients = new List<SharedClient>(Clients.Count);
        foreach (var client in Clients)
        {
            var allowed = client.Allowed is null ? null : new List<string>(client.Allowed);
            if (allowed?.Remove(previous) is true && name is not null)
            {
                allowed.Add(name);
            }

            clients.Add(client with { Allowed = allowed });
        }

        return clients;
    }
}
