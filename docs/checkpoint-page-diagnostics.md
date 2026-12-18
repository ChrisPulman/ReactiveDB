# Checkpoint page diagnostics

`DatabaseCheckpointPages.ReadAsync(stream, pageIndex, cancellationToken)` reads a zero-based physical 4 KiB checkpoint page from a caller-owned readable, seekable stream. It returns only checkpoint payload bytes for that page, excluding the image digest stored at the start of page zero.

The reader checks page-zero framing and the requested frame against physical file bounds, page identity, frame count, declared payload length, and local SHA-256 checksums. It reads at most two physical pages and allocates a fixed page buffer plus the requested payload, independent of file length. Nonpaged sources are rejected. Cancellation is passed through exact asynchronous reads, including fragmented stream reads.

The stream stays open and its position changes. Callers must serialize access and provide a stable source while reading. Local checksums detect corruption but do not authenticate a source. Unread pages and the complete image digest are not verified; use the normal checkpoint restore path for whole-image integrity validation. A page from another image with identical framing cannot be distinguished without whole-image validation.

The asynchronous exact-read behavior follows the [Stream.ReadExactlyAsync contract](https://learn.microsoft.com/en-us/dotnet/api/system.io.stream.readexactlyasync?view=net-10.0).
