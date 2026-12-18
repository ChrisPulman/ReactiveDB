# Stream backups

Use DatabaseBackup.WriteToStreamAsync(snapshot, destination, schema, cancellationToken) to write a checksummed standalone checkpoint to a writable stream. The destination stays open and need not support seeking. Output starts at its current position. Cancellation or output failure can leave partial bytes; discard those bytes. File backups retain staging and no-overwrite publication.

Stream and file backups yield to the thread pool before serialization when the staging estimate reaches 256 table headers and rows combined. Smaller snapshots can serialize inline. Keep the stream open until the operation completes, and do not rely on caller-thread or synchronization-context affinity in registered codecs or stream implementations. The work estimate counts objects, not bytes or callback duration: backups still buffer the entire checkpoint in memory before writing, and cancellation cannot interrupt a running converter.
