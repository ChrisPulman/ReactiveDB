# Extension catalog captures

The internal CaptureCatalog extension projects a validated static descriptor plan into immutable rows in dependency order. Every descriptor in that plan is bundled. Installation and loading are independent captured ordinal identity sets; later lifecycle changes require a new capture.

Rows contain extension_name, extension_version, bundled, installed, loaded, dependencies, capabilities, minimum and maximum engine contract versions, and a typed failure code. They contain no factory, configuration values, resources or exception text. Unknown failure codes are rejected. SQL registration is supplied by the host.

Version display retains the exact validated SemVer prerelease and build text. Precedence continues to ignore build metadata, as specified by https://semver.org/spec/v2.0.0.html.
