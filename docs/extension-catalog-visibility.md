# Extension metadata visibility

`SELECT * FROM information_schema.extensions` returns sanitized static descriptor metadata for the current database extension scope. The relation exposes extension identity, version, bundled, installed and loaded flags, dependencies, capabilities, supported engine version bounds, a safe failure code and the experimental state. Configuration values, factories, services and exception details are never projected.

Each snapshot query, transaction query or mutation scope captures the catalog once when binding starts. Installing or loading an extension afterward affects newly bound queries. Deferred and repeated enumeration of an earlier query retains its original immutable catalog. An unconfigured database returns an empty relation with the same schema.
