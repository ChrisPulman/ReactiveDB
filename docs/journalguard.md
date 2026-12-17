# Journal recovery guards

Typed journal deltas require exactly four fields, an Int64 nonnegative table version and two row arrays. Recovery validates this framing before deserializing rows or building an index. Malformed published records fail without altering the checkpoint or journal, allowing recovery after the damaged file is restored.

Checkpoint and journal readers open one read-only file handle and check its length before allocating. A file must contain the 32-byte checksum and at least one payload byte and fit within the runtime byte-array limit. No arbitrary application size cap is imposed.
