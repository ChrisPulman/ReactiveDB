# Extension catalog relation

The internal captured source exposes information_schema.extensions through the ordinary SQL filtering and projection pipeline. Rows contain identity, version, bundled/installed/loaded flags, dependencies, capabilities, contract bounds and sanitized failure codes. Configuration, factory delegates, credentials and exception messages are excluded. Captures remain independent of subsequent lifecycle changes. The `experimental` column shows whether the extension provides an experimental feature, independently of its loaded state.

`failure_code` describes the last failed `LOAD`: `None`, `PolicyDenied`, `ActivationFailed` or `ResourceLimit`. A successful `LOAD` resets it. Cancellation does not change it. See [application extensions](application-extensions.md#errors).
