# Stream backups

Use DatabaseBackup.WriteToStreamAsync(snapshot, destination, schema, cancellationToken) to write a checksummed standalone checkpoint to a writable stream. The destination stays open and need not support seeking. Output starts at its current position. Cancellation or output failure can leave partial bytes; discard those bytes. File backups retain staging and no-overwrite publication.
