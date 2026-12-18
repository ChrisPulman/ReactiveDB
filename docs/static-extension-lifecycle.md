# Static extension lifecycle

The internal database scope consumes an immutable dependency ordered plan through entry selectors and activation/disposal delegates. Static entries are already installed by the application; INSTALL validates the name and records it in an immutable Installed set without creating a service. Repeated installations reuse that set. LOAD stages explicit dependencies and publishes loaded services and installed dependency identifiers together in one immutable snapshot only after all factories and cancellation checks succeed. Concurrent requests are serialized and existing services are reused.

Failure releases staged services in reverse creation order. Shutdown removes the published snapshot before releasing all owned services in reverse dependency order. Cleanup continues after individual disposal failures and reports an aggregate exception.
