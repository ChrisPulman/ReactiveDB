# Verify the package in an isolated application

Install the .NET 10 and .NET 11 SDKs and the Native AOT toolchain for your operating system. From the checkout run

```sh
dotnet build ReactiveDB.slnx -c Release -warnaserror
dotnet run --file scripts/TestPackageConsumer.cs -- net10.0
dotnet run --file scripts/TestPackageConsumer.cs -- net11.0
```

The script packs the existing Release assemblies, creates a temporary project outside the checkout, and copies the smoke application source. The application uses an exact package version and a fresh package cache. NuGet resolves ReactiveDB from the local feed and downloads other dependencies from NuGet.org. The script checks the restored package hash, publishes the consumer as a native executable and runs the persistence and reactive checks. It removes its temporary files on exit. No package is uploaded or signed.
