// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using ReactiveDB.Sync;

namespace ReactiveDB.TwoComputers;

/// <summary>Exercises offline reconciliation and transferable durable database files.</summary>
internal static partial class StorageCases
{
    /// <summary>Number of independently imported second-wave changes.</summary>
    private const int ImportedChanges = 2;

    /// <summary>Number of transferred integer rows.</summary>
    private const int TransferRows = 128;

    /// <summary>First checker row, distinct from host rows.</summary>
    private const int CheckerStart = 1001;

    /// <summary>Host-owned application key.</summary>
    private const string HostKey = "host-only";

    /// <summary>Checker-owned application key.</summary>
    private const string CheckerKey = "check-only";

    /// <summary>Deleted application key.</summary>
    private const string RemovedKey = "removed";

    /// <summary>Schema of the transferable file.</summary>
    private static readonly TableDefinition<int, int> Rows = new TableDefinition<int, int>("transfer_rows", static row => row).WithColumn("id", static row => row);

    /// <summary>Adds both storage acceptance scenarios.</summary>
    /// <param name="cases">Scenario collection.</param>
    internal static void Register(List<AcceptanceCase> cases)
    {
        cases.Add(new("05-offline-sync", static (context, token) => SyncAsync(context, true, token), static (context, token) => SyncAsync(context, false, token)));
        cases.Add(new("06-database-file-transfer", static (context, token) => FileAsync(context, true, token), static (context, token) => FileAsync(context, false, token)));
    }

    /// <summary>Reconciles independent files through native links and explicit retry batches.</summary>
    /// <param name="context">Context.</param>
    /// <param name="host">Host.</param>
    /// <param name="token">Token.</param>
    /// <returns>Measured convergence evidence.</returns>
    /// <exception cref="InvalidOperationException">Observed peer data or protocol evidence differs from the expected acceptance result.</exception>
    private static async Task<string> SyncAsync(CaseContext context, bool host, CancellationToken token)
    {
        var replica = Guid.Parse(host ? "00000000-0000-0000-0000-000000000001" : "00000000-0000-0000-0000-000000000002");
        var path = Path.Combine(context.WorkDirectory, host ? "sync-host.dbrx" : "sync-check.dbrx");
        string hash;
        await using (var store = await SyncStore.OpenAsync(path, replica, token))
        {
            _ = await store.SetAsync("conflict", host ? "host" : "check", token);
            _ = await store.SetAsync(host ? HostKey : CheckerKey, "offline", token);
            _ = await store.SetAsync(RemovedKey, "old", token);
            _ = await store.SetAsync(RemovedKey, null, token);

            // Both files have independent mutations before either native database link opens.
            await NativePullAsync(context, store, host, true, token);
            await NativePullAsync(context, store, host, false, token);
            VerifyNativeConvergence(store);

            _ = await store.SetAsync("later-conflict", host ? "host-later" : "check-later", token);
            _ = await store.SetAsync(host ? CheckerKey : HostKey, null, token);
            await ReplayAsync(context, store, token);

            hash = SyncHash(store);
        }

        await using var recovered = await SyncStore.OpenAsync(path, replica, token);
        VerifyRecovery(recovered, hash);

        await context.Control.SendAsync(hash, token);
        var peer = await context.Control.ReceiveAsync<string>(token);
        if (!HashEqual(hash, peer))
        {
            throw new InvalidOperationException($"SyncStore canonical content/history hashes differ: local={hash}, peer={peer}.");
        }

        return $"native pulls both directions; reversed delivery/replay; 12 changes; restart; SHA256={hash}";
    }

    /// <summary>Imports reversed immutable changes and verifies exact retry deduplication.</summary>
    /// <param name="context">Peer coordination channel.</param>
    /// <param name="store">Destination history.</param>
    /// <param name="token">Deadline.</param>
    /// <returns>Completion after retained history validation.</returns>
    /// <exception cref="InvalidOperationException">Observed peer data or protocol evidence differs from the expected acceptance result.</exception>
    private static async Task ReplayAsync(CaseContext context, SyncStore store, CancellationToken token)
    {
        var local = store.Export().ToArray();
        await context.Control.SendAsync(local, token);
        var remote = await context.Control.ReceiveAsync<SyncChange[]>(token);
        var imported = 0;
        for (var index = remote.Length - 1; index >= 0; index--)
        {
            imported += await store.ApplyAsync([remote[index]], token);
        }

        if (imported != ImportedChanges || await store.ApplyAsync(remote, token) != 0 || store.Export().Length != 12)
        {
            throw new InvalidOperationException($"Reordered sync/replay expected two imports, zero retries and twelve changes; imported={imported}, retained={store.Export().Length}.");
        }
    }

    /// <summary>Runs one native snapshot pull over a connected duplex stream.</summary>
    /// <param name="context">Context.</param>
    /// <param name="store">Store.</param>
    /// <param name="host">Host.</param>
    /// <param name="hostServes">Hostserves.</param>
    /// <param name="token">Token.</param>
    /// <returns>Completion after both peers close the session.</returns>
    /// <exception cref="InvalidOperationException">Observed peer data or protocol evidence differs from the expected acceptance result.</exception>
    private static async Task NativePullAsync(CaseContext context, SyncStore store, bool host, bool hostServes, CancellationToken token)
    {
        using var listener = host ? new TcpListener(context.BindAddress, context.Port) : null;
        if (host)
        {
            listener!.Start();
            await context.Control.SendAsync("sync-listening", token);
        }
        else if (await context.Control.ReceiveAsync<string>(token) != "sync-listening")
        {
            throw new InvalidOperationException("Missing native sync listener readiness marker.");
        }

        using var socket = host ? await listener!.AcceptTcpClientAsync(token) : new TcpClient();
        if (!host)
        {
            await socket.ConnectAsync(context.Control.RemoteIpAddress, context.Port, token);
        }

        if (host == hostServes)
        {
            await ServeAsync(context, store, socket, token);
        }
        else
        {
            await using var link = await DatabaseLinkClient.ConnectReactiveAsync(
                socket.GetStream(),
                context.PeerDnsName,
                context.ClientCertificate,
                [context.PeerServerCertificate],
                context.RevocationMode,
                token);
            await store.PullAsync(FirstAsync(link.WatchQueryAsync("sync", token), token), token);
            await context.Control.SendAsync("sync-pulled", token);
        }

        // Keep listener teardown and the next bind ordered across both processes.
        listener?.Stop();
        await context.Control.SendAsync("sync-session-ended", token);
        if (await context.Control.ReceiveAsync<string>(token) != "sync-session-ended")
        {
            throw new InvalidOperationException("Missing native sync session completion marker.");
        }
    }

    /// <summary>Checks winners after the native pulls complete.</summary>
    /// <param name="store">Reconciled store.</param>
    /// <exception cref="InvalidOperationException">Observed peer data or protocol evidence differs from the expected acceptance result.</exception>
    private static void VerifyNativeConvergence(SyncStore store)
    {
        if (store.Export().Length != 8 || store.Snapshot()["conflict"].Value != "check" || !store.Snapshot()[RemovedKey].Deleted)
        {
            throw new InvalidOperationException("Native sync pulls did not retain eight changes and deterministic conflict/deletion winners.");
        }
    }

    /// <summary>Checks recovered history and tombstone projection.</summary>
    /// <param name="store">Recovered store.</param>
    /// <param name="expected">Original canonical digest.</param>
    /// <exception cref="InvalidOperationException">Observed peer data or protocol evidence differs from the expected acceptance result.</exception>
    private static void VerifyRecovery(SyncStore store, string expected)
    {
        var snapshot = store.Snapshot();
        if (!HashEqual(SyncHash(store), expected) || snapshot["later-conflict"].Value != "check-later" || !snapshot[HostKey].Deleted || !snapshot[CheckerKey].Deleted)
        {
            throw new InvalidOperationException("SyncStore restart changed retained history or conflict/deletion winners.");
        }
    }

    /// <summary>Serves one authenticated snapshot session and observes its teardown.</summary>
    /// <param name="context">Authenticated peer resources.</param>
    /// <param name="store">Source history.</param>
    /// <param name="socket">Connected duplex transport.</param>
    /// <param name="token">Deadline.</param>
    /// <returns>Completion after import acknowledgement.</returns>
    /// <exception cref="InvalidOperationException">Observed peer data or protocol evidence differs from the expected acceptance result.</exception>
    private static async Task ServeAsync(CaseContext context, SyncStore store, TcpClient socket, CancellationToken token)
    {
        var expected = context.PeerClientCertificate.GetCertHashString(HashAlgorithmName.SHA256);
        var endpoint = store.CreateServer("sync", (identity, operation, _) => ValueTask.FromResult(identity == expected && operation == "sync"));
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        var serving = endpoint.ServeAsync(socket.GetStream(), context.ServerCertificate, [context.PeerClientCertificate], context.RevocationMode, lifetime.Token);
        try
        {
            if (await context.Control.ReceiveAsync<string>(token) != "sync-pulled")
            {
                throw new InvalidOperationException("Missing native sync pull acknowledgement.");
            }
        }
        finally
        {
            await lifetime.CancelAsync();
            socket.Close();
            try
            {
                await serving;
            }
            catch (Exception error) when (error is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
            {
                // The serving task is observed after deliberately closing this one-shot session.
            }
        }
    }

    /// <summary>Bounds the live query to its first complete snapshot.</summary>
    /// <param name="source">Source.</param>
    /// <param name="token">Token.</param>
    /// <returns>A single complete observation.</returns>
    /// <exception cref="InvalidOperationException">Observed peer data or protocol evidence differs from the expected acceptance result.</exception>
    private static async IAsyncEnumerable<QueryObservation> FirstAsync(IAsyncEnumerable<QueryObservation> source, [EnumeratorCancellation] CancellationToken token)
    {
        await foreach (var observation in source.WithCancellation(token))
        {
            yield return observation;
            yield break;
        }

        throw new InvalidOperationException("Native sync query ended before its initial snapshot.");
    }

    /// <summary>Hashes sorted retained history and winning content.</summary>
    /// <param name="store">Store.</param>
    /// <returns>Canonical history and content hash.</returns>
    private static string SyncHash(SyncStore store)
    {
        var history = new List<SyncChange>(store.Export());
        history.Sort(static (left, right) => StringComparer.Ordinal.Compare(left.Id, right.Id));
        var content = new List<SyncChange>(store.Snapshot().Values);
        content.Sort(static (left, right) => StringComparer.Ordinal.Compare(left.Key, right.Key));
        return Hash(JsonSerializer.SerializeToUtf8Bytes(new(history, content), StorageCaseJson.Default.SyncSnapshot));
    }

    /// <summary>Exchanges and opens checkpointed database file bytes.</summary>
    /// <param name="context">Context.</param>
    /// <param name="host">Host.</param>
    /// <param name="token">Token.</param>
    /// <returns>Measured file transfer evidence.</returns>
    /// <exception cref="InvalidOperationException">Observed peer data or protocol evidence differs from the expected acceptance result.</exception>
    private static async Task<string> FileAsync(CaseContext context, bool host, CancellationToken token)
    {
        var own = Path.Combine(context.WorkDirectory, host ? "file-host.dbrx" : "file-check.dbrx");
        var incoming = Path.Combine(context.WorkDirectory, host ? "received-check.dbrx" : "received-host.dbrx");
        var values = new int[TransferRows];
        var first = host ? 1 : CheckerStart;
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = first + index;
        }

        var schema = new DatabaseSchema().Register(Rows, StorageCaseJson.Default.Int32Array);
        await using (var database = await DatabaseFile.OpenAsync(own, schema, token))
        {
            _ = await database.WriteAsync(
                async (transaction, cancellation) =>
                {
                    _ = await transaction.Create(Rows).InsertAsync(values, cancellation);
                },
                token);
            await database.CheckpointAsync(token);
        }

        var bytes = await File.ReadAllBytesAsync(own, token);
        var sent = new FilePayload(bytes, Hash(bytes), values);
        await context.Control.SendAsync(sent, token);
        var received = await context.Control.ReceiveAsync<FilePayload>(token);
        VerifyFilePayload(received, host);

        await File.WriteAllBytesAsync(incoming, received.Bytes, token);
        await using (var database = await DatabaseFile.OpenAsync(incoming, schema, token))
        {
            var actual = new List<int>(database.Current.Open(Rows).Current.Rows.Values);
            actual.Sort();
            if (!actual.SequenceEqual(received.Values))
            {
                throw new InvalidOperationException("Opening the peer's transferred DatabaseFile did not reproduce its complete 128-row content.");
            }
        }

        await context.Control.SendAsync(received.Hash, token);
        if (!HashEqual(await context.Control.ReceiveAsync<string>(token), sent.Hash))
        {
            throw new InvalidOperationException("Peer did not acknowledge the original DatabaseFile byte hash after opening it.");
        }

        return $"both directions; received/opened 128 rows; sent={bytes.Length} bytes SHA256={sent.Hash}; received={received.Bytes.Length} bytes SHA256={received.Hash}";
    }

    /// <summary>Verifies the received byte digest and peer row range.</summary>
    /// <param name="received">Peer file payload.</param>
    /// <param name="host">Whether this process is the host.</param>
    /// <exception cref="InvalidOperationException">The file bytes or row range differ from the peer manifest.</exception>
    private static void VerifyFilePayload(FilePayload received, bool host)
    {
        if (!HashEqual(Hash(received.Bytes), received.Hash) || received.Values.Length != TransferRows || received.Values[0] != (host ? CheckerStart : 1))
        {
            throw new InvalidOperationException("Transferred DatabaseFile bytes failed SHA256 verification or peer row manifest validation.");
        }
    }

    /// <summary>Computes the canonical SHA256 text.</summary>
    /// <param name="value">Input bytes.</param>
    /// <returns>Uppercase SHA256 text.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string Hash(byte[] value) => Convert.ToHexString(SHA256.HashData(value));

    /// <summary>Compares digest text without exposing prefix-dependent timing.</summary>
    /// <param name="first">First digest.</param>
    /// <param name="second">Second digest.</param>
    /// <returns>Whether digests match.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool HashEqual(string first, string second) => CryptographicOperations.FixedTimeEquals(Convert.FromHexString(first), Convert.FromHexString(second));

    /// <summary>Generated serialization contracts for durable integer rows and ordered sync state.</summary>
    [JsonSerializable(typeof(int[]))]
    [JsonSerializable(typeof(SyncSnapshot))]
    internal sealed partial class StorageCaseJson : JsonSerializerContext;

    /// <summary>Contains the sorted history and winning rows used to calculate a sync hash.</summary>
    /// <param name="History">Changes sorted by identifier.</param>
    /// <param name="Content">Winning rows sorted by key.</param>
    internal sealed record SyncSnapshot(List<SyncChange> History, List<SyncChange> Content);

    /// <summary>Contains a checkpointed file and its row manifest.</summary>
    /// <param name="Bytes">Complete file bytes.</param>
    /// <param name="Hash">Byte digest.</param>
    /// <param name="Values">Expected ordered rows.</param>
    internal sealed record FilePayload(byte[] Bytes, string Hash, int[] Values);
}
