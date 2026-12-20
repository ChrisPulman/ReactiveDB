// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures a real named query over an established loopback mutual TLS connection.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Loopback mutual TLS query")]
public class DatabaseLinkLoopbackBenchmarks : IAsyncDisposable
{
    /// <summary>Certificate key size.</summary>
    private const int KeySize = 2048;

    /// <summary>Certificate serial byte count.</summary>
    private const int SerialBytes = 16;

    /// <summary>Benchmark cancellation lifetime.</summary>
    private readonly CancellationTokenSource _lifetime = new();

    /// <summary>Benchmark listener.</summary>
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    /// <summary>Outgoing transport.</summary>
    private readonly TcpClient _socket = new();

    /// <summary>Accepted transport.</summary>
    private TcpClient? _accepted;

    /// <summary>Server lifetime task.</summary>
    private Task? _serving;

    /// <summary>Client connection.</summary>
    private DatabaseLinkClient? _link;

    /// <summary>Private test root.</summary>
    private X509Certificate2? _root;

    /// <summary>Local certificate with both endpoint usages for this isolated benchmark.</summary>
    private X509Certificate2? _certificate;

    /// <summary>Creates an isolated ephemeral PKI and a loopback connection.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        using var rootKey = RSA.Create(KeySize);
        var rootRequest = new CertificateRequest("CN=Link benchmark root", rootKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        rootRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        rootRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        using var root = rootRequest.CreateSelfSigned(TimeProvider.System.GetUtcNow().AddDays(-1), TimeProvider.System.GetUtcNow().AddDays(1));
        _root = ImportForTls(root);
        using var leafKey = RSA.Create(KeySize);
        var leafRequest = new CertificateRequest("CN=localhost", leafKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        leafRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        leafRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        leafRequest.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1"), new("1.3.6.1.5.5.7.3.2") }, true));
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        leafRequest.CertificateExtensions.Add(names.Build());
        using var issued = leafRequest.Create(_root, TimeProvider.System.GetUtcNow().AddHours(-1), TimeProvider.System.GetUtcNow().AddHours(1), RandomNumberGenerator.GetBytes(SerialBytes));
        using var leaf = issued.CopyWithPrivateKey(leafKey);
        _certificate = ImportForTls(leaf);
        var endpoint = new DatabaseLinkServer(
            new Database(),
            new Dictionary<string, string> { ["answer"] = "SELECT 42 AS answer" },
            new Dictionary<string, string>(),
            static (_, _, _) => ValueTask.FromResult(true));
        _listener.Start();
        await _socket.ConnectAsync((IPEndPoint)_listener.LocalEndpoint, _lifetime.Token).ConfigureAwait(false);
        _accepted = await _listener.AcceptTcpClientAsync(_lifetime.Token).ConfigureAwait(false);
        _serving = endpoint.ServeAsync(_accepted.GetStream(), _certificate, [_root], X509RevocationMode.NoCheck, _lifetime.Token);
        _link = await DatabaseLinkClient.ConnectAsync(_socket.GetStream(), "localhost", _certificate, [_root], X509RevocationMode.NoCheck, _lifetime.Token).ConfigureAwait(false);
    }

    /// <summary>Executes and serializes one real query on an established authenticated connection.</summary>
    /// <returns>UTF-8 query result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<byte[]> NamedQuery() => _link!.ExecuteAsync("answer", _lifetime.Token);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await Cleanup().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases transports and all ephemeral private keys.</summary>
    /// <returns>Cleanup completion.</returns>
    [GlobalCleanup]
    public async Task Cleanup()
    {
        await _link!.DisposeAsync().ConfigureAwait(false);
        try
        {
            await _serving!.ConfigureAwait(false);
        }
        catch (EndOfStreamException)
        {
            // Closing the client ends the framed server read.
        }

        await _lifetime.CancelAsync().ConfigureAwait(false);
        _accepted!.Dispose();
        _socket.Dispose();
        _listener.Dispose();
        _certificate!.Dispose();
        _root!.Dispose();
        _lifetime.Dispose();
    }

    /// <summary>Imports generated keys into platform-compatible temporary key storage.</summary>
    /// <param name="certificate">Generated fixture certificate.</param>
    /// <returns>Separately owned certificate.</returns>
    private static X509Certificate2 ImportForTls(X509Certificate2 certificate)
    {
        var bytes = certificate.Export(X509ContentType.Pkcs12);
        try
        {
            return X509CertificateLoader.LoadPkcs12(bytes, null);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
