# CSV cancellation (R10)

`Csv.ReadAsync` observes cancellation before reading, while parsing each character,
and after EOF, including when a custom reader ignores the supplied token.
`Csv.WriteAsync` observes cancellation before enumeration, between fields, during
quoting and escaping, and after each write. Plain fields are scanned and appended
in blocks of at most 4096 characters to keep long field formatting cancellable.

Cancellation throws `OperationCanceledException`. Supplied readers and writers
remain open. Output already accepted by a writer is not rolled back; callers that
need atomic files should write a temporary file and replace the destination only
after successful completion. Cancellation of blocked I/O depends on the supplied
reader or writer honoring its token.

The token contracts match the .NET [TextWriter asynchronous write API](https://learn.microsoft.com/en-us/dotnet/api/system.io.textwriter.writeasync).
