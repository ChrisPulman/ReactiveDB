# Persistence metrics

Subscribe to the `ReactiveDB.Persistence` meter using .NET metrics collectors.
`reactivedb.persistence.duration` records end-to-end commit and checkpoint latency
in seconds. `reactivedb.persistence.failures` counts failures, including cancellations.
Both use only `operation` (`commit`, `checkpoint`) and `outcome`
(`success`, `failure`, `canceled`) tags. No database content or identifiers are emitted.

Timing is skipped without enabled instruments. Listener recording failures are
isolated from transaction publication and the original storage exception.

Instrument publication failures are retried on subsequent operations.
