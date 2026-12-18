# Bundled extension host policy

The internal ExtensionHostPolicy copies ordinal capability grants and configuration into immutable scope state. Empty grants deny every named operation. Demand checks the complete requested capability sequence before a callback starts. Configuration contains ordinary scope settings; secret resolution and external access belong to policy-aware host services.

Activate reserves memory bytes and one concurrent work slot before invoking trusted application code, and releases the reservation when the callback returns or throws. Persistent extension work must hold a separate Budget.Reserve lease for its full lifetime. Failed reservations change neither counter. Reservation accounting uses one lock for both dimensions and lease disposal releases exactly once even across threads. Zero concurrency disables activation.

This is a host building block for TechnicalSpecification 19.3, not an in-process sandbox. It does not perform IO, resolve paths, authorize endpoints, load extensions or introduce SQL settings. A caller may pass descriptor Capabilities into Demand or Activate; factories receive the immutable configuration snapshot. Hosts must mediate resource access themselves and prevent SQL settings from introducing grants.

The disposal contract follows [Microsoft's guidance for thread-safe disposal](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/implementing-dispose).
