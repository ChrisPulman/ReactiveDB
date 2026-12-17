# Offline integrity inspection

Use `await DatabaseIntegrity.CheckAsync(path, schema, token)` after closing all database owners. The exclusive database lease rejects concurrent cooperating writers. The returned immutable snapshot exposes the verified recovered Version and queryable contents. Checkpoint checksums, published journal continuity, codecs, and relation restoration use the same validation as normal recovery.

The checkpoint must exist; missing files never create an empty database. Inspection never repairs, checkpoints, or prunes persisted data. It may create the standard sibling lock file. Preserve the checkpoint and its .wal directory together when inspecting an offline copy. External programs must also honor the lease; arbitrary external file mutation cannot be made safe by this API. Cancellation and corruption propagate as exceptions.
