# Gist.Api parity tool

Offline parity checker for the shared SDK contract. It uses the embedded
`contract-inventory.json` (version 1, derived from the 139 operation rows and
460 named cases in `docs/sdk/contract.md`), reflects over the public
`GistClient` and resource methods including nested ecommerce resources, and
discovers xUnit `Fact`/`Theory` methods and their `Operation`/`Case` traits
from the compiled `Gist.Api.Tests.dll` assembly.

From the SDK checkout:

    dotnet run --project tools/Parity -- ../docs/sdk/contract.md
    dotnet run --project tools/Parity

The first command also parses the supplied contract and fails on drift between
the contract and the versioned inventory for ordered operation names, verbs, paths and case IDs. It checks the required positional ID count on public methods. The HTTP tests verify request and response behavior. Changes to prose, field tables and case descriptions require manual review. The second command is standalone and
validates the public API and test mappings against the versioned inventory.
Both commands exit nonzero with diagnostics on drift, malformed inventory,
missing/unknown/duplicate mappings, skipped tests, non-runnable traits,
untested operations, missing methods, or missing cases. The embedded inventory
is checked against an explicit `CaseRange` manifest, so noncontiguous slices
can be added by declaring their ranges without accepting arbitrary subsets or
gaps.

The tool has no package references. Its xUnit tests live in a separate project
under `tools/Parity/Tests` that links the tool sources and uses the repository's
existing test package versions:

    dotnet test tools/Parity/Tests/Parity.Tests.csproj -c Release
    dotnet format tools/Parity/Parity.csproj --verify-no-changes
    dotnet format tools/Parity/Tests/Parity.Tests.csproj --verify-no-changes

Limitations: test discovery inspects xUnit attributes via metadata on the
compiled test assembly rather than executing the xUnit runner, so custom test
discovery extensions are not considered. Trait coverage is checked by `Case`
and `Operation` traits; tests without those traits are discovered but not
counted as contract evidence.
