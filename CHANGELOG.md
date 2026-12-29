# Changelog

## 1.1.0 (2026-12-29)

### Added

- Native coverage for all 59 remaining public API operations: article redirects; collection and Help Center contents; ticket types, states and tickets (search, creation, conversion, updates, notes, assignment, status, linking, sharing and deletion); ideas and idea issues; insights and transcript extractions; Feedback boards, roadmap and posts; and news shipping previews.
- Caller-controlled preview, review, confirmation and versioned operations require explicit caller-supplied IDs, versions, reviews, confirmation flags and credentials. Previews do not write, and the client never infers approval, chains follow-up actions or polls; writes are not replayed after an uncertain delivery.

## 1.0.0 (2026-12-19)

### Added

- Official .NET 10 client for the [Gist public API](https://developers.getgist.com/), packaged as NuGet `Gist.Api` (namespace `Gist.Api`) under the MIT license with zero runtime package dependencies.
- Complete coverage of all 130 public API operations and 442 named contract cases across contacts, conversations, events, tags, subscription types, segments, forms, campaigns, teams, teammates, companies, company properties, contact and company notes, pipelines, stages, deals, articles, collections, assets, news centers, news items, and ecommerce.
- Async-only `GistClient` API with trailing `CancellationToken` support, stable per-client resource properties, `JsonElement` results that preserve unknown fields without typed models, and nullable results for empty success responses.
- `Page` objects with read-only records, one-page synchronous enumeration, `NextPageAsync`, lazy `AutoPagingAsync`, repeated-link protection, and safe resolution of relative and foreign pagination links against the configured base URL.
- Typed errors (`GistException`, `ConnectionException`, `ApiException` and status subclasses), HTTP 200 error-body detection, local `ArgumentException` validation before network I/O, and credential-safe diagnostics.
- Safe retries for rate limits, pre-connection failures, and idempotent GET requests with a shared retry budget, disabled hidden transport retries, jittered backoff, and caller cancellation propagated without retry.
- Multipart uploads from file paths or readable streams that leave caller streams open, sanitise part headers, and reuse identical bytes across safe retries.
- Owned and injected `HttpClient` constructors, deterministic disposal of owned transport resources, and documented requirements for application-owned handlers and clients.
- Offline xUnit tests, standalone and contract parity checks, CI, fresh local-package consumer verification, and a guarded manual demo smoke entry point.
- GitHub Actions CI and a `v*` tag release workflow with tag, package version and dated changelog guards, archive inspection, NuGet trusted publishing through GitHub OIDC.
