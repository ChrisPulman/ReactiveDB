# Statement identifiers

`current_query_id()` returns a process-local unsigned 64-bit statement identifier. Repeated projections and scalar subqueries share it. Each statement within a transaction receives a distinct query identifier while `txid_current()` stays constant. Mutation inputs and RETURNING share their query identifier. Views inherit the caller identifier and original query text. Reenumerating a query, including a subscription reevaluation, binds a fresh identifier.

Identifiers are diagnostic values, are not persisted, may have gaps, and reset when the process restarts. They must not be used as durable application keys.
