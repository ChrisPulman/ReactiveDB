// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace ReactiveDB.UI.Updates;

/// <summary>Downloads public GitHub releases and authenticates their assets.</summary>
internal sealed class ReleaseClient : IUpdateSource
{
    /// <summary>Maximum signed metadata bytes.</summary>
    private const int MetadataLimit = 1_048_576;

    /// <summary>Maximum public release metadata bytes.</summary>
    private const int ReleaseLimit = 2_097_152;

    /// <summary>Streaming copy buffer size.</summary>
    private const int BufferSize = 81_920;

    /// <summary>Maximum redirects per request.</summary>
    private const int RedirectLimit = 5;

    /// <summary>Highest progress before publishing the verified archive.</summary>
    private const int DownloadProgress = 99;

    /// <summary>Completed progress value.</summary>
    private const int CompleteProgress = 100;

    /// <summary>Maximum duration of an update operation.</summary>
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromMinutes(15);

    /// <summary>Public latest stable release endpoint.</summary>
    private static readonly Uri Latest = new("https://api.github.com/repos/ChrisPulman/ReactiveDB/releases/latest");

    /// <summary>Shared connection pool with explicit redirect handling.</summary>
    private static readonly HttpClient Shared = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, CheckCertificateRevocationList = true }) { Timeout = OperationTimeout };

    /// <summary>Transport supplied by production or a fixture.</summary>
    private readonly HttpClient _client;

    /// <summary>Initializes a new instance of the <see cref="ReleaseClient"/> class.</summary>
    internal ReleaseClient()
        : this(Shared)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ReleaseClient"/> class.</summary>
    /// <param name="client">Transport without automatic redirects.</param>
    internal ReleaseClient(HttpClient client) => _client = client;

    /// <summary>Downloads the latest newer stable release.</summary>
    /// <param name="currentVersion">Installed semantic version.</param>
    /// <param name="rid">Runtime identifier.</param>
    /// <param name="cache">Private process cache.</param>
    /// <param name="progress">Progress observer.</param>
    /// <param name="cancellationToken">Cancellation request.</param>
    /// <returns>Verified package, or null when no newer release exists.</returns>
    /// <exception cref="IOException">Network or verification failed.</exception>
    public async Task<UpdatePackage?> FetchAsync(string currentVersion, string rid, string cache, Action<string, int> progress, CancellationToken cancellationToken)
    {
        ReleaseManifest.ValidateRuntime(rid);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(OperationTimeout);
        try
        {
            var bytes = await ReadAsync(_client, Latest, ReleaseLimit, timeout.Token).ConfigureAwait(false);
            using var release = JsonDocument.Parse(bytes);
            var version = NewVersion(release.RootElement, currentVersion);
            return version is null
                ? null
                : await FetchPackageAsync(_client, release.RootElement.GetProperty("assets"), version, rid, cache, progress, timeout.Token).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            throw new IOException("The update service could not be reached.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IOException("The update request timed out.", exception);
        }
        catch (JsonException exception)
        {
            throw new IOException("The update metadata is invalid.", exception);
        }
    }

    /// <summary>Tests strict semantic version precedence.</summary>
    /// <param name="candidate">Available version.</param>
    /// <param name="current">Installed version.</param>
    /// <returns>Whether the candidate is valid and newer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsNewer(string candidate, string current) => ReleaseVersion.IsNewer(candidate, current);

    /// <summary>Reauthenticates cached metadata and archive before replacement.</summary>
    /// <param name="currentVersion">Installed version.</param>
    /// <param name="rid">Runtime identifier.</param>
    /// <param name="cache">Private cache directory.</param>
    /// <param name="version">Expected update version.</param>
    /// <returns>Reverified package.</returns>
    /// <exception cref="IOException">The cached update is invalid.</exception>
    internal static UpdatePackage VerifyCached(string currentVersion, string rid, string cache, string version)
    {
        ReleaseManifest.ValidateRuntime(rid);
        if (!IsNewer(version, currentVersion))
        {
            throw new IOException("Cached update is not newer than the installed version.");
        }

        var name = ReleaseManifest.ArchiveName(version, rid);
        var manifestPath = Path.Combine(cache, $"ReactiveDB.UI-{version}-manifest.json");
        var manifest = ReadCachedMetadata(manifestPath);
        ManifestTrust.Verify(manifest, ReadCachedMetadata($"{manifestPath}.p7s"));
        var (size, hash) = ReleaseManifest.Read(manifest, version, rid, name);
        var archive = Path.Combine(cache, name);
        using var input = File.OpenRead(archive);
        VerifyDigest(input.Length, size, SHA256.HashData(input), hash);
        return new(version, archive, hash);
    }

    /// <summary>Checks length and digest in fixed time.</summary>
    /// <param name="length">Observed length.</param>
    /// <param name="size">Signed length.</param>
    /// <param name="digest">Observed digest.</param>
    /// <param name="hash">Signed digest.</param>
    /// <exception cref="IOException">Verification failed.</exception>
    internal static void VerifyDigest(long length, long size, byte[] digest, string hash)
    {
        if (length != size || !CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(hash)))
        {
            throw new IOException("Archive verification failed.");
        }
    }

    /// <summary>Reads bounded cached metadata.</summary>
    /// <param name="path">Metadata path.</param>
    /// <returns>Metadata bytes.</returns>
    /// <exception cref="IOException">The file exceeds its size limit.</exception>
    private static byte[] ReadCachedMetadata(string path)
    {
        using var input = File.OpenRead(path);
        if (input.Length > MetadataLimit)
        {
            throw new IOException("Cached manifest exceeds its size limit.");
        }

        var bytes = new byte[checked((int)input.Length)];
        input.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>Authenticates metadata and downloads its archive.</summary>
    /// <param name="client">HTTP client.</param>
    /// <param name="assets">Release assets.</param>
    /// <param name="version">Selected version.</param>
    /// <param name="rid">Runtime identifier.</param>
    /// <param name="cache">Private cache.</param>
    /// <param name="progress">Progress observer.</param>
    /// <param name="token">Cancellation request.</param>
    /// <returns>Verified package.</returns>
    private static async Task<UpdatePackage> FetchPackageAsync(HttpClient client, JsonElement assets, string version, string rid, string cache, Action<string, int> progress, CancellationToken token)
    {
        var name = ReleaseManifest.ArchiveName(version, rid);
        var manifestName = $"ReactiveDB.UI-{version}-manifest.json";
        var manifestUri = Asset(assets, manifestName);
        var signatureUri = Asset(assets, $"{manifestName}.p7s");
        var archiveUri = Asset(assets, name);
        var manifest = await ReadAsync(client, manifestUri, MetadataLimit, token).ConfigureAwait(false);
        var signature = await ReadAsync(client, signatureUri, MetadataLimit, token).ConfigureAwait(false);
        ManifestTrust.Verify(manifest, signature);
        var (size, hash) = ReleaseManifest.Read(manifest, version, rid, name);
        _ = Directory.CreateDirectory(cache);
        var archive = Path.Combine(cache, name);
        var partial = Path.Combine(cache, Path.GetRandomFileName());
        try
        {
            progress(version, 0);
            await DownloadAsync(client, archiveUri, partial, size, hash, value => progress(version, value), token).ConfigureAwait(false);
            await PublishMetadataAsync(Path.Combine(cache, manifestName), manifest, token).ConfigureAwait(false);
            await PublishMetadataAsync(Path.Combine(cache, $"{manifestName}.p7s"), signature, token).ConfigureAwait(false);
            File.Move(partial, archive, overwrite: true);
            progress(version, CompleteProgress);
            return new(version, archive, hash);
        }
        finally
        {
            File.Delete(partial);
        }
    }

    /// <summary>Selects a newer non-draft stable release.</summary>
    /// <param name="release">Release metadata.</param>
    /// <param name="currentVersion">Installed version.</param>
    /// <returns>Selected version, or null.</returns>
    private static string? NewVersion(JsonElement release, string currentVersion)
    {
        var tag = release.GetProperty("tag_name").GetString();
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean() || tag is null || !tag.StartsWith('v'))
        {
            return null;
        }

        var version = tag[1..];
        return IsNewer(version, currentVersion) ? version : null;
    }

    /// <summary>Streams an archive and verifies the signed size and digest.</summary>
    /// <param name="client">HTTP client.</param>
    /// <param name="uri">Archive URL.</param>
    /// <param name="partial">Partial download path.</param>
    /// <param name="size">Signed length.</param>
    /// <param name="hash">Signed digest.</param>
    /// <param name="progress">Progress observer.</param>
    /// <param name="token">Cancellation request.</param>
    /// <returns>Completion of the verified download.</returns>
    /// <exception cref="IOException">Archive verification failed.</exception>
    private static async Task DownloadAsync(HttpClient client, Uri uri, string partial, long size, string hash, Action<int> progress, CancellationToken token)
    {
        using var response = await SendAsync(client, uri, token).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength is long length && length != size)
        {
            throw new IOException("Archive size does not match the signed manifest.");
        }

        await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await using var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous);
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[BufferSize];
        long total = 0;
        int count;
        while ((count = await input.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            total += count;
            if (total > size)
            {
                throw new IOException("Archive exceeds its signed size.");
            }

            digest.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            progress((int)(total * DownloadProgress / size));
        }

        VerifyDigest(total, size, digest.GetHashAndReset(), hash);
    }

    /// <summary>Resolves one uniquely named release asset.</summary>
    /// <param name="assets">Release assets.</param>
    /// <param name="assetName">Expected filename.</param>
    /// <returns>Validated URL.</returns>
    /// <exception cref="IOException">The asset is duplicated or untrusted.</exception>
    /// <exception cref="FileNotFoundException">The asset has not been published.</exception>
    private static Uri Asset(JsonElement assets, string assetName)
    {
        Uri? result = null;
        foreach (var asset in assets.EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != assetName)
            {
                continue;
            }

            if (result is not null)
            {
                throw new IOException("Duplicate release asset.");
            }

            result = new(asset.GetProperty("browser_download_url").GetString()!, UriKind.Absolute);
            ValidateUrl(result);
        }

        return result ?? throw new FileNotFoundException("The release is still being published.", assetName);
    }

    /// <summary>Enforces the HTTPS GitHub host allowlist.</summary>
    /// <param name="uri">Destination URL.</param>
    /// <exception cref="IOException">The destination is untrusted.</exception>
    private static void ValidateUrl(Uri uri)
    {
        var validOrigin = uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0;
        var validHost = uri.Host is "api.github.com" or "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com";
        if (!validOrigin || !validHost)
        {
            throw new IOException("Untrusted update URL.");
        }
    }

    /// <summary>Follows only bounded, explicitly validated redirects.</summary>
    /// <param name="client">HTTP client.</param>
    /// <param name="uri">Initial URL.</param>
    /// <param name="token">Cancellation request.</param>
    /// <returns>Successful streaming response.</returns>
    /// <exception cref="IOException">The redirect chain is invalid or too long.</exception>
    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, Uri uri, CancellationToken token)
    {
        for (var redirects = 0; redirects <= RedirectLimit; redirects++)
        {
            ValidateUrl(uri);
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("ReactiveDB-Updater");
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (!IsRedirect(response.StatusCode))
            {
                ValidateResponse(response);
                return response;
            }

            var location = response.Headers.Location;
            response.Dispose();
            if (location is null)
            {
                throw new IOException("Update redirect has no destination.");
            }

            uri = location.IsAbsoluteUri ? location : new Uri(uri, location);
        }

        throw new IOException("Too many update redirects.");
    }

    /// <summary>Identifies supported redirection statuses.</summary>
    /// <param name="status">Response status.</param>
    /// <returns>Whether the status is a redirect.</returns>
    private static bool IsRedirect(HttpStatusCode status) => status is HttpStatusCode.MovedPermanently or HttpStatusCode.Redirect
        or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    /// <summary>Rejects unsuccessful responses and releases their resources.</summary>
    /// <param name="response">Response to validate.</param>
    /// <exception cref="FileNotFoundException">The release asset is unavailable.</exception>
    /// <exception cref="IOException">The service returned an unsuccessful response.</exception>
    private static void ValidateResponse(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            response.Dispose();
            throw new FileNotFoundException("The release asset is unavailable.");
        }

        if (response.IsSuccessStatusCode)
        {
            return;
        }

        response.Dispose();
        throw new IOException("The update service returned an unsuccessful response.");
    }

    /// <summary>Reads metadata with a strict byte limit.</summary>
    /// <param name="client">HTTP client.</param>
    /// <param name="uri">Metadata URL.</param>
    /// <param name="limit">Maximum bytes.</param>
    /// <param name="token">Cancellation request.</param>
    /// <returns>Complete metadata.</returns>
    /// <exception cref="IOException">The response exceeds the limit.</exception>
    private static async Task<byte[]> ReadAsync(HttpClient client, Uri uri, int limit, CancellationToken token)
    {
        using var response = await SendAsync(client, uri, token).ConfigureAwait(false);
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await using var output = new MemoryStream();
        var buffer = new byte[BufferSize];
        int count;
        while ((count = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            if (output.Length + count > limit)
            {
                throw new IOException("Update metadata exceeds its size limit.");
            }

            await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
        }

        return output.ToArray();
    }

    /// <summary>Publishes complete metadata without truncating another instance's cached files.</summary>
    /// <param name="path">Final cache path.</param>
    /// <param name="bytes">Authenticated contents.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>The publication task.</returns>
    private static async Task PublishMetadataAsync(string path, byte[] bytes, CancellationToken token)
    {
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, Path.GetRandomFileName());
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous))
            {
                await output.WriteAsync(bytes, token).ConfigureAwait(false);
            }

            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
