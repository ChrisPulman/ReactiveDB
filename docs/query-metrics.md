# Query metrics

The ReactiveDB.Query meter records reactivedb.query.duration in seconds, reactivedb.query.rows in rows and reactivedb.query.executions in queries. The outcome tag is success, failure, canceled or disposed (early disposal). Measurements start with enumeration and finish when it ends. No SQL, parameters, row values or exception messages are recorded. Queries created without enabled instruments use the original enumeration path.

The instruments follow [.NET metrics instrumentation guidance](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/metrics-instrumentation). Each meter belongs to this query component. Listener errors are isolated from enumeration; publication failures dispose partially created instruments and permit a later initialization attempt.
