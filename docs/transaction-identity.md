# Transaction identity

`txid_current()` returns an unsigned 64-bit transaction identifier. Repeated calls,
nested queries, views, writes and RETURNING expressions in one transaction share
the identifier. Outside an explicit write transaction each bound SQL statement
owns an identifier; enumerating that bound statement again retains it.

Identifiers are allocated atomically across concurrent transactions in this
process, independently of wall time. Rollback does not reuse an identifier.
Identifiers are process-local and are not durable database keys.
