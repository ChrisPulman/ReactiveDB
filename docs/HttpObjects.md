# Bounded HTTP objects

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

## Errors and scope

Null inputs raise `ArgumentNullException`. Invalid addresses raise
`ArgumentException`, and invalid limits or offsets raise
`ArgumentOutOfRangeException`. Protocol violations, I/O and transport failures,
including request timeouts, surface as sanitized `InvalidDataException`.
Explicit caller cancellation remains `OperationCanceledException`.

The API provides read-only access to one object. It does not add uploads,
directory discovery, automatic retries, arbitrary redirect following or a
remote filesystem grant to ordinary SQL. Authentication configuration and
catalog resource authorization remain separate host concerns. A format reader
used over `OpenRead()` retains its own validation, memory limits and supported
format scope.
