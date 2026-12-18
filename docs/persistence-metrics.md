# Persistence metrics

Subscribe to the `ReactiveDB.Persistence` meter using .NET metrics collectors.
`reactivedb.persistence.duration` records end-to-end commit and checkpoint latency
in seconds. `reactivedb.persistence.failures` counts failures, including cancellations.
Both use only `operation` (`commit`, `checkpoint`) and `outcome`
(`success`, `failure`, `canceled`) tags. No database content or identifiers are emitted.

`reactivedb.persistence.failure_reasons` counts the same failures by bounded cause,
using only `operation` and `reason` tags so the existing series keep their identity:

| `reason` | Cause |
|---|---|
| `canceled` | `OperationCanceledException` |
| `permission_denied` | `UnauthorizedAccessException`, such as denied file access |
| `io` | Any other `IOException`, including file-not-found and device errors |
| `other` | Any other failure |

Classification uses only the exception type; messages, type names, paths, SQL and
error codes are never emitted, and the original exception propagates unchanged.
Disk-full conditions are reported as `io` because platforms do not expose a portable
type for them.

Timing is skipped without enabled instruments. Listener recording failures are
isolated from transaction publication and the original storage exception.

Instrument publication failures are retried on subsequent operations.
