// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Web;

/// <summary>Explains in plain words why a server did not give what was asked for. No text contains a query, because it can be a signature.</summary>
internal static class WebTrouble
{
    /// <summary>Largest file that the library accepts from a server that cannot send parts of it.</summary>
    internal const long WholeLimit = 16L * 1024 * 1024;

    /// <summary>First status of an error inside a server.</summary>
    private const int ServerErrors = 500;

    /// <summary>Way out for a file that cannot be read in pieces.</summary>
    private const string UseBrowser = "Download the file with a browser, then open it here.";

    /// <summary>Explains why a file could not be opened.</summary>
    /// <param name="address">Address of the file.</param>
    /// <param name="limit">Largest accepted size.</param>
    /// <param name="cancellationToken">Stops asking the server.</param>
    /// <returns>Sentences for the user.</returns>
    internal static async Task<string> OfFileAsync(Uri address, long limit, CancellationToken cancellationToken)
    {
        var answer = await WebProbe.AskAsync(address, cancellationToken).ConfigureAwait(false);
        return Common(answer, address) ?? OfAnswer(answer, address, limit);
    }

    /// <summary>Explains why a published file could not be opened.</summary>
    /// <param name="address">Address of the file.</param>
    /// <param name="manifest">Address of its manifest.</param>
    /// <param name="limit">Largest accepted size.</param>
    /// <param name="cancellationToken">Stops asking the server.</param>
    /// <returns>Sentences for the user.</returns>
    internal static async Task<string> OfPublicationAsync(Uri address, Uri manifest, long limit, CancellationToken cancellationToken)
    {
        var answer = await WebProbe.AskAsync(manifest, cancellationToken).ConfigureAwait(false);
        if (Common(answer, manifest) is { } problem)
        {
            return answer.IsMissing
                ? "There is no manifest at its address. The file is not published yet, or the address of the manifest is wrong."
                : $"The manifest cannot be read. {problem}";
        }

        var data = await WebProbe.AskAsync(address, cancellationToken).ConfigureAwait(false);
        return Common(data, address) ?? (data.Length > limit || !data.HasVersion
            ? OfAnswer(data, address, limit)
            : "The manifest does not belong to this file, or the file was changed after it was published. Ask for the current addresses.");
    }

    /// <summary>Explains why the files of a bucket could not be listed.</summary>
    /// <param name="bucket">Address of the bucket.</param>
    /// <param name="page">Address of the page that was requested.</param>
    /// <param name="cancellationToken">Stops asking the server.</param>
    /// <returns>Sentences for the user.</returns>
    internal static async Task<string> OfBucketAsync(Uri bucket, Uri page, CancellationToken cancellationToken)
    {
        var answer = await WebProbe.AskAsync(page, cancellationToken).ConfigureAwait(false);
        return answer switch
        {
            { Region.Length: > 0, IsFound: false } when BucketAddress.InRegion(bucket, answer.Region) is { } other && other != bucket =>
                $"The bucket is in the region {answer.Region}. Use this address: {WebAddress.Show(other)}",
            { Status: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } =>
                "The server does not list this bucket for everyone. A private bucket needs signed addresses, which are not created here. For a single file, ask for one and use \"Open from the web\".",
            { IsMissing: true } => "There is no bucket at this address.",
            _ => Common(answer, bucket) ?? "The server answered, but not with a list of files as S3 storage sends it. Check the address of the bucket.",
        };
    }

    /// <summary>Explains why no answer arrived.</summary>
    /// <param name="answer">Answer.</param>
    /// <param name="address">Requested address.</param>
    /// <returns>Sentences for the user, or null when the server answered.</returns>
    internal static string? OfConnection(WebAnswer answer, Uri address) => answer switch
    {
        { IsLate: true } => $"{address.Host} did not answer in time. Check your connection, then try again.",
        { Status: null, Failure: HttpRequestError.NameResolutionError } => $"There is no server named {address.Host}. Check the address and your connection.",
        { Status: null, Failure: HttpRequestError.SecureConnectionError } => $"The secure connection to {address.Host} failed. Its certificate is wrong, or your computer does not trust it.",
        { Status: null } => $"{address.Host} cannot be reached. Check the address and your connection.",
        _ => null,
    };

    /// <summary>Explains answers that mean the same for every kind of address.</summary>
    /// <param name="answer">Answer.</param>
    /// <param name="address">Requested address.</param>
    /// <returns>Sentences for the user, or null when the server has something at the address.</returns>
    private static string? Common(WebAnswer answer, Uri address) => OfConnection(answer, address) ?? answer switch
    {
        { Status: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } =>
            "The server refused access. The file is private, does not exist, or the time of a presigned address is over. Ask the owner for a new address.",
        { IsMissing: true } => "There is no file at this address.",
        { Target: { } target } when WebAddress.HasQuery(target) =>
            $"The server forwards this address to {target.Host} with a temporary address. Open the address in a browser, and copy the address of the download from there.",
        { Target: { } target } => $"The server forwards to another address. If you trust it, use this one: {WebAddress.Show(target)}",
        { Status: HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable } => $"{address.Host} is too busy. Wait a little, then try again.",
        { Status: { } status } when (int)status >= ServerErrors => $"{address.Host} reported an error of its own ({(int)status}). Try again later.",
        { IsFound: false, Status: { } status } => $"The server refused the request ({(int)status}). Check the address.",
        _ => null,
    };

    /// <summary>Explains why a file that exists is not accepted.</summary>
    /// <param name="answer">Answer.</param>
    /// <param name="address">Address of the file.</param>
    /// <param name="limit">Largest accepted size.</param>
    /// <returns>Sentences for the user.</returns>
    private static string OfAnswer(WebAnswer answer, Uri address, long limit) => answer switch
    {
        { Length: { } length } when length > limit => $"The file has {StatusText.Size(length)}. The largest accepted size is {StatusText.Size(limit)}. Raise it under \"More options\".",
        { IsEncoded: true } => $"{address.Host} changes the file while it sends it, so its pieces cannot be checked. {UseBrowser}",
        { Status: HttpStatusCode.OK, Length: null or > WholeLimit } =>
            $"{address.Host} sends this file only as a whole. That works up to {StatusText.Size(WholeLimit)}. {UseBrowser}",
        { HasVersion: false, Status: HttpStatusCode.PartialContent } => $"{address.Host} does not tell which version of the file it sends, so pieces of two versions could be mixed. {UseBrowser}",
        _ => $"{address.Host} did not send the file completely, or it changed at this moment. Try again.",
    };
}
