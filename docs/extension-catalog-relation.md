# Extension catalog relation

The internal captured source exposes information_schema.extensions through the ordinary SQL filtering and projection pipeline. Rows contain identity, version, bundled/installed/loaded flags, dependencies, capabilities, contract bounds and sanitized failure codes. Configuration, factory delegates, credentials and exception messages are excluded. Captures remain independent of subsequent lifecycle changes. General catalog registration is intentionally deferred.
