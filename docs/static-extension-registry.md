# Static extension descriptor graph

Internal application-generated descriptors hold typed factories and immutable snapshots of dependency IDs, complete SQL export signature identities, configuration keys, resource requirements and capability declarations. No runtime assembly discovery is involved.

`StaticExtensionRegistry<TContext,TService>.CreatePlan` checks the complete graph before returning any descriptor: duplicate extension identities, missing dependencies, incompatible engine contracts, conflicting SQL signatures and cycles fail. Factories are never invoked by validation. The returned immutable plan orders dependencies first and selects the ordinal-smallest available identifier at each step.

Identifiers use lowercase ASCII letters, digits, dots, underscores and hyphens, starting with a letter. Engine bounds are inclusive. Versions follow [Semantic Versioning 2.0.0](https://semver.org/spec/v2.0.0.html), including prerelease ordering and build metadata exclusion from precedence. Exports represent complete canonical signatures, including kind and argument types; SQL identity comparison ignores case and permits distinct overload signatures. Built-in descriptors supply canonical SQL type names and signature formatting.

Applications register extensions through the public [manifest](application-extensions.md), which uses this check. Its exports are function names without argument types, because application functions have no overloads.

The registry itself does not install or activate extensions, publish SQL objects, manage activation rollback or grant capabilities.
