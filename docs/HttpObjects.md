# Bounded HTTP objects

Version 0.1.0-beta.1 is a prerelease for evaluation. It is not a stable release and does not promise production readiness.

```shell
dotnet add package ReactiveDB.Http --prerelease
```

Reference `ReactiveDB.Http` and import the `ReactiveDB` namespace to use
`HttpObject`. It opens one explicitly trusted URL as a bounded read-only
object, with random access through validated HTTP ranges or a bounded local
buffer when the server ignores ranges.

## Open and read

Call `await HttpObject.OpenAsync(address, maxBytes, cancellationToken)` with
an absolute `Uri` and a positive byte limit. `Length` is the validated object
length. `ReadAsync(offset, destination, cancellationToken)` fills up to the
remaining object length and returns the number of bytes copied. Offsets must
be between zero and `Length`, inclusive. An empty destination or an offset at
the end returns zero without issuing a request.

For example, an application can pass its approved URL into this method.

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

namespace Examples;

public static class HttpObjectExample
{
    public static async Task<byte[]> ReadPrefixAsync(
        Uri approvedAddress,
        CancellationToken cancellationToken)
    {
        const long maximumBytes = 64L * 1024 * 1024;
        const int prefixBytes = 4096;
        var source = await HttpObject.OpenAsync(
            approvedAddress, maximumBytes, cancellationToken);
        var prefix = new byte[(int)Math.Min(source.Length, prefixBytes)];
        _ = await source.ReadAsync(0, prefix, cancellationToken);
        return prefix;
    }
}
```

`OpenRead()` creates an async-only seekable stream. Each returned stream has
its own cursor, so use separate streams for independent readers. Seeking
changes a cursor without downloading preceding bytes. Consume content with
asynchronous stream operations rather than synchronous reads. Dispose streams
when finished. A stream view does not make remote mutations snapshot-safe
without the version checks described below.

## Version checks and server behavior

Opening starts with a GET requesting `bytes=0-0` and identity encoding.
A partial response must contain exactly one byte, a valid total object length
within `maxBytes`, and a strong ETag. Subsequent reads send the exact requested
range together with `If-Match` using that ETag. Each response must be partial,
carry the same strong tag and total length, and contain exactly the requested
bytes. A changed version or a server that later returns a full response is
rejected. This pins the advertised HTTP version and relies on the server
honoring its validator correctly.

If the initial request returns a full response instead, the complete object
is buffered with a limit of the smaller of `maxBytes` and 16 MiB. This route
accepts an unknown content length and empty content and does not require an
ETag. Later reads use that captured buffer. A range-unsatisfiable response is
accepted as an empty object only with the exact empty-length range declaration.
Other range failures are rejected.

Redirects are disabled. Nonidentity content encodings are rejected, keeping
range offsets tied to the stored representation. Each request has a 30-second
timeout. The object limit bounds the accepted file length, while the buffered
fallback has its additional 16 MiB cap. Caller destination buffers and data
retained by downstream readers remain the caller's resource responsibility.

## Trust and SSRF boundary

The caller explicitly authorizes the URL. HTTPS is accepted, and HTTP is
accepted only for loopback addresses. User information and fragments are
rejected. These syntax checks and disabled redirects are not an SSRF policy
for arbitrary user-submitted URLs. In particular, an HTTPS URL can still name
a private service or resolve to an address that the application did not intend
to expose.

Hosts accepting externally supplied locations should enforce their approved
hosts, ports and network destinations before opening an object, including
their DNS and infrastructure access policy. Keep signed URLs and query tokens
out of application logs. The adapter sanitizes protocol and transport failures
without attaching inner exceptions that could disclose request details.

## Staged publication and reading

`HttpObject.PublishAsync(dataAddress, manifestAddress, source, length,
cancellationToken)` uploads a prepared object followed by a small publication
manifest. Supply fresh immutable destinations for both resources. Their paths
must have distinct addresses after query strings are removed. Each destination is
explicitly trusted under the same URL and SSRF boundary as reads. The two URLs
need not share an origin, so authorize both destinations independently.

The source must be readable. It is consumed from its current position through
EOF and must contain exactly `length` bytes. Zero length is allowed. The
source remains caller-owned and open. Materialize or otherwise prepare the
complete format output before publication when its final length is not yet
known.

The data PUT carries the exact content length, octet-stream content type and
`If-None-Match` with the wildcard value. A successful response must have a
strong ETag. The adapter then PUTs the manifest with its exact content length
and the same create-only condition. Accepted success statuses are 200, 201
and 204. The manifest contains the data length, strong tag and a SHA-256
binding to the data URL through its path, including scheme and authority but
excluding its query. It is a version locator,
not a digest of the uploaded payload.

Consumers use `HttpObject.OpenPublishedAsync(dataAddress, manifestAddress,
maxBytes, cancellationToken)`. This reads the manifest with a normal GET,
validates its bounded binary representation and URL binding, then probes the
data using the recorded ETag in `If-Match`. Returned objects retain the normal
range validation or bounded full-buffer behavior. The manifest is at most
560 bytes. HEAD requests are not used.

The manifest is the visibility boundary for this protocol. Data uploaded
without a manifest is not published to readers using `OpenPublishedAsync`.
This is a two-resource protocol, not an atomic server transaction. Other
clients that access the raw data URL directly are outside that visibility
rule. Keep published names immutable and use new names for later versions.

A transport failure or cancellation after a PUT has been sent can be
ambiguous. The server may have accepted the write before its response was
lost. In particular, a failed manifest PUT may have made the publication
visible even though the caller received an error. The adapter does not retry,
delete staged resources or roll back a remote write. Resolve ambiguous outcomes
through the host's publication policy and trusted read path. Do not blindly
reuse a destination or overwrite a published version.

## Object listing

`HttpObject.ListS3Async` enumerates entries from a compatible ListObjectsV2
endpoint. The bucket overload takes a trusted query-free bucket URL, a literal
prefix, a key pattern, a page limit and cancellation. It constructs requests
with `list-type=2`, `encoding-type=url` and escaped prefix and continuation
values. The prefix narrows server discovery. The pattern filters complete
returned keys locally using ordinal Unicode matching.

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

namespace Examples;

public static class HttpListingExample
{
    public static async Task PrintAsync(
        Uri approvedBucketAddress,
        CancellationToken cancellationToken)
    {
        const int maximumPages = 20;
        await foreach (var entry in HttpObject.ListS3Async(
            approvedBucketAddress,
            "reports/",
            "reports/*.parquet",
            maximumPages,
            cancellationToken))
        {
            Console.WriteLine($"{entry.Key} {entry.Length} {entry.ETag}");
        }
    }

    public static Task<HttpObject> OpenEntryAsync(
        HttpObjectEntry entry,
        Uri approvedObjectAddress,
        CancellationToken cancellationToken)
    {
        const long maximumBytes = 64L * 1024 * 1024;
        return entry.OpenAsync(approvedObjectAddress, maximumBytes, cancellationToken);
    }
}
```

For signed requests, use the overload accepting
`Func<string?, CancellationToken, ValueTask<Uri>>`. It receives null for the
first page and the opaque continuation token for each later page. The host
returns a complete trusted request URL, including any required signature.
Tokens are not decoded or interpreted by the adapter. Repeated tokens and
exhausted page limits fail before another request is sent.

Patterns must be nonempty and at most 4096 characters. `*` crosses path
separators, `?` matches one Unicode scalar, and bracket ranges and backslash
escapes follow the key glob matcher. Keys are object identifiers, not safe
local paths. The adapter never turns a listed key into an object URL. The
host supplies the approved address to `HttpObjectEntry.OpenAsync`, which
checks the listed strong ETag and length while opening the object.

Each listing response must be a successful identity-encoded XML page without
a content range. Pages are limited to 4 MiB and 1000 entries. `maxPages` must
be between 1 and 10,000. Each continuation token is limited to 4,096 UTF-16 code units. The prefix may contain up to 1,024 UTF-8 bytes. Entry keys are nonempty and limited to 1024 UTF-8
bytes, lengths must fit nonnegative `long`, and ETags must be strong quoted
ASCII values. All entries are validated even when their keys do not match
the pattern. DTDs, malformed metadata, inconsistent counts, duplicate critical
fields and grouped prefix responses are rejected. When URL key encoding is
declared, strict UTF-8 percent decoding preserves literal plus characters.

Responses are disposed before entries are yielded. Early disposal avoids
fetching the next page. Entries from an earlier valid page may already have
been consumed if a later page fails. A listing is not an atomic snapshot of
all objects. Version checks when opening an entry detect a changed advertised
object version rather than freezing the bucket during pagination.

Listing URLs and every signer-produced page URL use the same trusted-address
and SSRF boundary as object reads. A trusted bucket does not automatically
authorize unrelated signer destinations or object URLs. The adapter does not
discover credentials or sign requests on the host's behalf.

## Errors and scope

Null inputs raise `ArgumentNullException`. Invalid addresses raise
`ArgumentException`. Unreadable publication sources and destinations that
share an address after removing queries are invalid arguments. Invalid limits, offsets or negative
publication lengths raise
`ArgumentOutOfRangeException`. Protocol violations, I/O and transport failures,
including request timeouts, surface as sanitized `InvalidDataException`.
Explicit caller cancellation remains `OperationCanceledException`.

Listing pattern or endpoint validation raises `ArgumentException`, and invalid
page limits raise `ArgumentOutOfRangeException`. Listing protocol, XML,
transport and signer failures become sanitized `InvalidDataException` without
inner exceptions. Caller cancellation continues to propagate separately.

The API provides bounded object reads, explicit staged publication and bounded
object listing. [SQL integration](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/SqlIntegration.md#http-file-queries-and-copy)
uses a separate host registration. Authentication configuration and
catalog resource authorization remain separate host concerns. A format reader
used over `OpenRead()` retains its own validation, memory limits and supported
format scope.
