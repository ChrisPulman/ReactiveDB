# Bundled extension host policy

`ExtensionHostPolicy` copies ordinal capability grants and configuration into immutable scope state. Empty grants deny every named operation. Demand checks the complete requested capability sequence before a callback starts. Configuration contains ordinary scope settings; secret resolution and external access belong to policy-aware host services.

Activate reserves memory bytes and one concurrent work slot before invoking trusted application code, and releases the reservation when the callback returns or throws. Persistent extension work must hold a separate Budget.Reserve lease for its full lifetime. Failed reservations change neither counter. Reservation accounting uses one lock for both dimensions and lease disposal releases exactly once even across threads. Zero concurrency disables activation.

Every `LOAD` runs under the policy of the database. A database without a manifest policy uses one without grants and without limits. The policy also grants file directories, endpoint patterns and secrets. See [application extensions](application-extensions.md) for these services. The policy is not an in-process sandbox and adds no SQL settings.

The disposal contract follows [Microsoft's guidance for thread-safe disposal](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/implementing-dispose).
