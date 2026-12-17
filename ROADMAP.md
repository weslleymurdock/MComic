# MComic — Development Roadmap

**Project:** MComic  
**Description:** Cross-platform comic book reader powered by .NET MAUI.  
**Framework:** .NET 11  
**UI Framework:** UraniumUI  
**Architecture:** Clean Architecture + MVVM  
**Initial Provider:** Google Drive (Public Resources)  
**Language:** C#  
**Target Platforms:** Android, iOS, Windows and Mac Catalyst.

---

# 1. Project Vision

MComic is a cross-platform comic book reader that allows users to discover, organize, download and read comic books hosted on public cloud storage providers.

The initial implementation will support publicly accessible Google Drive resources.

The application must be designed around a provider-independent architecture, allowing additional cloud storage integrations without changing the comic catalog, library or reading experience.

## 1.1 Core Objectives

- Provide a modern comic book reading experience.
- Browse publicly accessible comic collections.
- Integrate Google Drive as the initial content provider.
- Support online streaming and offline reading.
- Maintain a local library and reading progress.
- Provide configurable reading preferences.
- Support multiple comic formats.
- Allow future integration with other public storage providers.

## 1.2 Product Scope

### MVP

- Google Drive public folder discovery.
- Comic collection browsing.
- Comic metadata and cover extraction.
- CBZ reading.
- Image folder reading.
- Reading progress persistence.
- Offline downloads.
- Favorites and library management.
- Basic reader customization.

### Future Capabilities

- Additional cloud providers.
- CBR support.
- PDF support.
- Advanced reading modes.
- Comic metadata enrichment.
- Reading statistics.
- Advanced library organization.

---

# 2. Technical Foundation

## 2.1 Technology Stack

| Component | Technology |
|---|---|
| Runtime | .NET 11 |
| Application | .NET MAUI 11 |
| Language | C# |
| UI Framework | UraniumUI |
| UI Architecture | MVVM |
| Dependency Injection | Microsoft.Extensions.DependencyInjection |
| Navigation | .NET MAUI Shell |
| Local Database | SQLite |
| HTTP | HttpClient |
| Serialization | System.Text.Json |
| Logging | Microsoft.Extensions.Logging |
| Testing | xUnit |
| Mocking | NSubstitute |
| Validation | FluentValidation |
| Archive Processing | System.IO.Compression |
| Image Rendering | MAUI Image / custom image loading abstraction |
| Cloud Integration | Google Drive API v3 |

Package versions must be resolved dynamically from the NuGet API.

## 2.2 NuGet Version Policy

The development agent MUST query the official NuGet API before adding or updating packages.

NuGet API:

`https://api.nuget.org/v3-flatcontainer/{package-id}/index.json`

Official package information:

`https://api.nuget.org/v3/registration5-gz-semver2/{package-id}/index.json`

Requirements:

- Retrieve the latest stable version.
- Exclude prerelease versions unless explicitly required.
- Validate target framework compatibility.
- Validate dependency compatibility.
- Validate package availability.
- Avoid unnecessary package dependencies.
- Centralize package versions using `Directory.Packages.props`.
- Never assume that the latest package version is compatible with .NET 11.

### UraniumUI

Initial package investigation:

- UraniumUI: 3.0.0.
- UraniumUI.Material.
- UraniumUI.Icons.MaterialSymbols.
- Other UraniumUI packages only when justified.

The agent must inspect the latest NuGet metadata and package dependencies, then validate actual compilation against .NET 11.

If compatibility cannot be established, investigate the available alternatives and document the blocker rather than silently downgrading the target framework.

## 2.3 Architectural Principles

- Clean Architecture.
- Dependency inversion.
- SOLID principles.
- MVVM.
- Asynchronous operations.
- CancellationToken propagation.
- Provider abstraction.
- Offline-first library management.
- Separation between domain models and external provider DTOs.
- No cloud-provider dependencies in the Domain layer.
- No UI dependencies in the Application layer.

## 2.4 Suggested Solution Structure

```text
MComic/
├── MComic.slnx
├── Directory.Build.props
├── Directory.Packages.props
├── global.json
│
├── src/
│   ├── MComic.App/
│   │   ├── App.xaml
│   │   ├── AppShell.xaml
│   │   ├── MauiProgram.cs
│   │   ├── Resources/
│   │   ├── Pages/
│   │   ├── Controls/
│   │   ├── Converters/
│   │   └── ViewModels/
│   │
│   ├── MComic.Domain/
│   │   ├── Entities/
│   │   ├── ValueObjects/
│   │   ├── Enums/
│   │   ├── Interfaces/
│   │   └── Exceptions/
│   │
│   ├── MComic.Application/
│   │   ├── Abstractions/
│   │   ├── Services/
│   │   ├── Features/
│   │   ├── DTOs/
│   │   └── Validation/
│   │
│   ├── MComic.Infrastructure/
│   │   ├── Persistence/
│   │   ├── Storage/
│   │   ├── Providers/
│   │   │   └── GoogleDrive/
│   │   ├── Downloads/
│   │   ├── Archives/
│   │   └── DependencyInjection/
│   │
│   └── MComic.Reader/
│       ├── Abstractions/
│       ├── Models/
│       ├── Services/
│       └── Rendering/
│
├── tests/
│   ├── MComic.Domain.Tests/
│   ├── MComic.Application.Tests/
│   ├── MComic.Infrastructure.Tests/
│   └── MComic.Reader.Tests/
│
└── docs/
    ├── architecture/
    ├── decisions/
    └── development/
```

The structure is a starting point, not a requirement to create empty projects or unnecessary abstractions.

---

# 3. Development Stages

## Stage 0 — Repository Foundation and Technical Validation

### Objective

Establish the development environment, validate the .NET 11 and UraniumUI ecosystem, and create the initial solution structure.

### Checklist

- [ ] Inspect installed .NET SDKs and workloads.
- [ ] Validate .NET MAUI 11 installation.
- [ ] Inspect the latest stable UraniumUI packages through NuGet API.
- [ ] Validate UraniumUI compatibility with .NET 11.
- [ ] Validate relevant MAUI dependencies.
- [ ] Identify required Android, iOS, Windows and Mac Catalyst workloads.
- [ ] Create `MComic.slnx`.
- [ ] Configure `Directory.Build.props`.
- [ ] Configure `Directory.Packages.props`.
- [ ] Configure `global.json`.
- [ ] Create the initial MAUI application.
- [ ] Configure UraniumUI.
- [ ] Validate application startup.
- [ ] Validate compilation for available target platforms.
- [ ] Document architectural decisions.

### Prompt

```text
You are implementing Stage 0 of the MComic project.

Your responsibility is to establish the technical foundation
for a .NET 11 cross-platform MAUI comic reader.

Requirements:

1. Inspect the installed .NET SDK and MAUI workloads.
2. Verify the current stable UraniumUI version through the
   official NuGet flat-container API.
3. Inspect package dependencies and target frameworks.
4. Validate actual compatibility with .NET 11.
5. Investigate the appropriate UraniumUI Material and icon packages.
6. Resolve the latest compatible stable package versions.
7. Create the MComic.slnx solution.
8. Configure centralized package management.
9. Create the initial MAUI application.
10. Configure UraniumUI and dependency injection.
11. Establish the initial project conventions.

Architectural requirements:

- .NET 11.
- C#.
- MAUI.
- UraniumUI.
- MVVM.
- Clean Architecture.
- Nullable reference types.
- Implicit usings.
- Async-first programming.

Do not downgrade .NET 11 to accommodate an incompatible dependency.

If UraniumUI compatibility cannot be established, document
the incompatibility and investigate a viable solution.

Do not introduce unnecessary packages or projects.

Validation:

- Solution restores successfully.
- Application builds for available target frameworks.
- UraniumUI initializes successfully.
- Application starts.
- Package versions are centrally managed.

Documentation:

Create or update:
- README.md
- docs/architecture/technical-foundation.md
- docs/decisions/

Do not commit changes.

At completion, report:
- Files created or modified.
- Package versions and compatibility evidence.
- Build results.
- Known limitations.
- Recommended next steps.
```

### Acceptance Criteria

- [ ] Solution builds.
- [ ] MAUI application starts.
- [ ] UraniumUI works.
- [ ] Dependencies are centrally managed.
- [ ] Technical decisions are documented.

---

## Stage 1 — Domain and Application Architecture

### Objective

Implement the core domain and application abstractions independently of Google Drive and MAUI.

### Checklist

- [ ] Define comic book domain entities.
- [ ] Define comic series and collections.
- [ ] Define comic pages.
- [ ] Define comic metadata.
- [ ] Define reading progress.
- [ ] Define user library.
- [ ] Define favorites.
- [ ] Define storage provider abstractions.
- [ ] Define comic discovery interfaces.
- [ ] Define download interfaces.
- [ ] Define reader interfaces.
- [ ] Define application services.
- [ ] Define error handling conventions.
- [ ] Implement unit tests.

### Suggested Domain Models

```text
ComicBook
├── Id
├── Title
├── Description
├── Cover
├── Format
├── Pages
├── SeriesId
├── IssueNumber
└── Metadata

ComicSeries
├── Id
├── Name
├── Description
└── Comics

ComicPage
├── Index
├── Resource
├── Width
└── Height

ReadingProgress
├── ComicId
├── CurrentPage
├── ReadingDirection
├── LastReadAt
└── IsCompleted

ComicCollection
├── Id
├── Name
└── Comics
```

### Provider Abstractions

Define contracts that allow different storage providers to implement the same functionality.

Examples:

```csharp
public interface IComicProvider
{
    string ProviderId { get; }

    Task<IReadOnlyList<ComicCollection>>
        GetCollectionsAsync(
            CancellationToken cancellationToken);
}

public interface IComicStorageProvider
{
    string ProviderId { get; }

    Task<IReadOnlyList<ComicBook>>
        GetComicsAsync(
            string collectionId,
            CancellationToken cancellationToken);

    Task<Stream> OpenReadAsync(
        string resourceId,
        CancellationToken cancellationToken);
}
```

These signatures are illustrative. The agent must refine the contracts according to the actual domain requirements.

### Prompt

```text
Implement Stage 1 of MComic.

Establish the Domain and Application layers.

Requirements:

1. Implement comic book domain entities.
2. Implement series, collections and comic pages.
3. Implement reading progress and favorites models.
4. Define supported comic formats.
5. Create provider-independent storage abstractions.
6. Define comic discovery and retrieval contracts.
7. Define download and reading abstractions.
8. Implement application services and use cases.
9. Define domain exceptions and validation rules.
10. Implement comprehensive unit tests.

Important architectural constraints:

- Domain must not reference MAUI.
- Domain must not reference Infrastructure.
- Application must not reference UI frameworks.
- Google Drive DTOs must never leak into Domain.
- Providers must implement application-facing abstractions.
- All asynchronous operations must support CancellationToken.
- Avoid generic abstractions without an actual use case.

Consider future providers such as:
- Dropbox.
- OneDrive.
- Public HTTP directories.
- Other cloud storage providers.

Do not implement these providers yet.

Keep the architecture practical and avoid overengineering.

Validation:

- Build the entire solution.
- Execute all unit tests.
- Validate project dependency boundaries.
- Ensure domain entities are independent of external providers.

Do not commit.

Report implementation details, tests and architectural decisions.
```

### Acceptance Criteria

- [ ] Domain is provider-independent.
- [ ] Application exposes the necessary use cases.
- [ ] Google Drive can be implemented without modifying Domain.
- [ ] Unit tests pass.

---

## Stage 2 — Google Drive Public Provider

### Objective

Implement the first real content provider using publicly accessible Google Drive resources.

### Checklist

- [ ] Investigate Google Drive API v3.
- [ ] Define supported public resource types.
- [ ] Implement public folder URL parsing.
- [ ] Implement folder identification.
- [ ] Implement Google Drive API client.
- [ ] Implement folder listing.
- [ ] Implement pagination.
- [ ] Implement file metadata retrieval.
- [ ] Implement image and archive identification.
- [ ] Implement cover discovery.
- [ ] Implement file download and streaming.
- [ ] Implement rate-limit handling.
- [ ] Implement HTTP error handling.
- [ ] Implement cancellation.
- [ ] Implement provider registration through DI.
- [ ] Create integration tests.

### Google Drive Considerations

The initial implementation must support publicly accessible resources.

Important considerations:

- Public folders must be readable without interactive authentication.
- Google Drive API keys must be configurable.
- Folder listing must use the Drive API.
- Pagination must be supported.
- File downloads must use the appropriate media endpoint.
- Shared links must be parsed safely.
- Google Drive shortcuts must be handled or explicitly documented as unsupported.
- Private resources must produce clear errors.
- API quotas and rate limits must be respected.

Do not assume that every public Google Drive URL is directly downloadable.

The implementation must distinguish between:

1. Public folder links.
2. Public file links.
3. Direct download URLs.
4. Unsupported or inaccessible resources.

### Prompt

```text
Implement Stage 2 of MComic.

Create the Google Drive public content provider.

Use Google Drive API v3.

Requirements:

1. Implement GoogleDriveProvider.
2. Implement public Google Drive URL parsing.
3. Resolve folder IDs from supported sharing URLs.
4. Retrieve public folder contents.
5. Implement pagination using nextPageToken.
6. Retrieve metadata for supported files.
7. Identify comic archives and image resources.
8. Discover comic covers when available.
9. Implement file download and streaming.
10. Implement HTTP retry and rate-limit handling.
11. Implement meaningful error handling.
12. Support CancellationToken throughout.
13. Integrate the provider through dependency injection.

Security:

- Do not embed private credentials.
- API keys must be configurable.
- Never log API keys.
- Do not assume a shared URL grants permission to all resources.
- Never bypass Google Drive access restrictions.

Provider design:

- Google Drive-specific DTOs remain inside Infrastructure.
- Map external metadata to application/domain models.
- Preserve provider-specific resource identifiers.
- Do not introduce Google Drive dependencies into Domain.
- Keep provider registration extensible.

Testing:

- Mock HTTP responses.
- Test folder pagination.
- Test URL parsing.
- Test inaccessible folders.
- Test missing files.
- Test API quota errors.
- Test cancellation.
- Test archive and image identification.

Use real integration tests only when credentials and public
test resources are available.

Do not commit.

Document configuration requirements and limitations.
```

### Acceptance Criteria

- [ ] Public folders can be browsed.
- [ ] Files can be identified.
- [ ] Pagination works.
- [ ] Download operations work.
- [ ] Errors are handled correctly.
- [ ] Provider remains independent of the UI.

---

## Stage 3 — Local Persistence and Offline Library

### Objective

Implement local storage, comic catalog persistence, download management and offline access.

### Checklist

- [x] Integrate SQLite.
- [x] Define database schema.
- [x] Implement migrations or schema versioning.
- [x] Persist comic metadata.
- [x] Persist collections.
- [x] Persist favorites.
- [x] Persist reading progress.
- [x] Implement local file storage.
- [x] Implement download management.
- [x] Implement download progress.
- [x] Implement interrupted download recovery.
- [x] Implement storage cleanup.
- [x] Implement cache management.
- [x] Support offline library access.
- [x] Test persistence and recovery.

### Storage Architecture

Separate metadata storage from content storage.

```text
Application Data/
├── Database/
│   └── mcomic.db
│
├── Library/
│   ├── Comics/
│   └── Covers/
│
├── Cache/
│   ├── Pages/
│   └── Thumbnails/
│
└── Temporary/
```

Paths must use MAUI application data/cache directories instead of hardcoded platform paths.

### Prompt

```text
Implement Stage 3 of MComic.

Implement local persistence and offline library functionality.

Requirements:

1. Integrate SQLite.
2. Define persistent entities and relationships.
3. Implement schema versioning and migrations.
4. Persist comic metadata and collections.
5. Persist favorites.
6. Persist reading progress.
7. Implement local content storage.
8. Implement comic downloads.
9. Track download progress.
10. Support interrupted download recovery.
11. Implement cache management.
12. Implement storage cleanup.
13. Provide offline library access.

Architecture:

- Persistence implementation belongs in Infrastructure.
- Application consumes persistence abstractions.
- UI must not directly access SQLite.
- Download operations must be asynchronous.
- Support cancellation.
- Prevent duplicate downloads.
- Ensure partially downloaded files are not exposed as complete.

Storage:

Use MAUI application data and cache directories.

Differentiate:
- Permanent library content.
- Temporary downloads.
- Disposable image cache.

Testing:

- Persistence CRUD.
- Database reopening.
- Reading progress restoration.
- Interrupted downloads.
- Duplicate downloads.
- Cache cleanup.
- Offline access.

Do not commit.

Document storage policies and recovery behavior.
```

### Acceptance Criteria

- [x] Local database works.
- [x] Reading progress persists.
- [x] Downloads are recoverable.
- [x] Offline comics are accessible.
- [x] Cache and library storage are separated.

---

## Stage 4 — Comic Reader Engine

### Objective

Implement the actual comic reading engine independently of the visual presentation.

### Checklist

- [x] Define reader session.
- [x] Implement CBZ support.
- [x] Implement ZIP archive inspection.
- [x] Implement image entry identification.
- [x] Implement natural page ordering.
- [x] Implement image stream loading.
- [x] Implement page navigation.
- [x] Implement reading direction.
- [x] Implement reading progress updates.
- [x] Implement image metadata extraction.
- [x] Implement memory-aware image loading.
- [x] Implement resource disposal.
- [x] Implement reader tests.

### Initial Supported Formats

| Format | Priority | Implementation |
|---|---|---|
| CBZ | MVP | ZIP archive |
| Image folders | MVP | Local/provider images |
| JPEG | MVP | Native image rendering |
| PNG | MVP | Native image rendering |
| WebP | MVP | Validate platform support |
| CBR | Future | RAR archive processing |
| PDF | Future | Dedicated PDF renderer |

### Reading Modes

The engine must support:

- Single-page reading.
- Vertical scrolling.
- Horizontal page navigation.
- Left-to-right reading.
- Right-to-left reading.
- Page position restoration.

Do not implement all visual interactions in this stage. The reader engine should expose reusable operations.

### Prompt

```text
Implement Stage 4 of MComic.

Build the provider-independent comic reader engine.

Initial supported formats:

- CBZ.
- Local image folders.
- JPEG.
- PNG.

Requirements:

1. Implement reader session management.
2. Implement CBZ archive inspection.
3. Identify supported image entries.
4. Implement deterministic natural page ordering.
5. Handle metadata and cover images.
6. Expose page loading abstractions.
7. Implement page navigation.
8. Implement reading direction.
9. Persist reading progress through application abstractions.
10. Implement resource disposal.
11. Implement memory-aware image loading.
12. Handle corrupt archives and invalid images.

Important:

- Do not extract entire archives unnecessarily.
- Avoid loading all comic pages into memory.
- Do not block the UI thread.
- Support CancellationToken.
- Properly dispose streams and archive resources.
- Keep reader logic independent of MAUI controls.

Consider large comic books and mobile memory constraints.

Provide tests for:

- Empty archives.
- Corrupt archives.
- Natural page ordering.
- Mixed image extensions.
- Invalid images.
- Navigation boundaries.
- Reading direction.
- Progress restoration.

Do not commit.

Document the reader engine contracts.
```

### Acceptance Criteria

- [x] CBZ archives can be opened.
- [x] Pages are correctly ordered.
- [x] Large archives do not require full extraction.
- [x] Navigation works.
- [x] Reading progress is restored.
- [x] Resource management is correct.

---

## Stage 5 — UraniumUI Application and User Experience

### Objective

Build the complete application interface using UraniumUI and MAUI.

### Checklist

- [x] Configure UraniumUI themes.
- [x] Configure light and dark modes.
- [x] Define typography and spacing.
- [x] Implement application navigation.
- [x] Implement home screen.
- [x] Implement library screen.
- [x] Implement collection browsing.
- [x] Implement comic details.
- [x] Implement reader screen.
- [x] Implement download management screen.
- [x] Implement favorites.
- [x] Implement settings.
- [x] Implement loading states.
- [x] Implement empty states.
- [x] Implement error states.
- [x] Implement responsive layouts.
- [x] Validate Android and Windows interfaces.

### Suggested Navigation

```text
MComic
│
├── Home
│   ├── Recent Comics
│   ├── Continue Reading
│   └── Collections
│
├── Library
│   ├── All Comics
│   ├── Favorites
│   └── Downloaded
│
├── Discover
│   ├── Providers
│   └── Google Drive
│
├── Downloads
│
└── Settings
    ├── Appearance
    ├── Reading Preferences
    ├── Storage
    └── Providers
```

### Reader Interface

The reader should prioritize the comic page.

Expected interactions:

- Tap to show/hide controls.
- Previous/next page.
- Swipe navigation.
- Vertical scrolling mode.
- Zoom.
- Fit width.
- Fit height.
- Reading direction selection.
- Page indicator.
- Reading progress.

### Prompt

```text
Implement Stage 5 of MComic.

Build the complete MAUI user interface using UraniumUI.

Requirements:

1. Establish the visual design system.
2. Implement light and dark themes.
3. Configure application navigation.
4. Implement Home.
5. Implement Library.
6. Implement Discover.
7. Implement Google Drive collection browsing.
8. Implement Comic Details.
9. Implement Downloads.
10. Implement Favorites.
11. Implement Settings.
12. Implement the Comic Reader interface.

UI architecture:

- MVVM.
- Dependency injection.
- XAML.
- UraniumUI controls.
- Reusable components.
- Observable state.
- Asynchronous commands.

Reader requirements:

- Prioritize page visibility.
- Support single-page and vertical modes.
- Support reading direction.
- Implement zoom and fit options.
- Support page navigation.
- Hide controls during reading.
- Restore reading progress.

UX requirements:

- Loading indicators.
- Empty states.
- Error handling.
- Offline indicators.
- Download progress.
- Responsive layouts.
- Accessible controls.

Use UraniumUI components wherever appropriate.

Do not create unnecessary custom controls when existing
MAUI or UraniumUI controls satisfy the requirement.

Do not place business logic inside XAML code-behind.

Validate the interface on available target platforms.

Do not commit.

Provide a summary of implemented screens and remaining UX gaps.
```

### Acceptance Criteria

- [x] Navigation works.
- [x] All main screens are implemented.
- [x] UraniumUI is consistently applied.
- [x] Reader interactions work.
- [x] Themes work.
- [x] UI does not block during network or storage operations.

---

## Stage 6 — Integration, Reliability and Performance

### Objective

Integrate all application components and ensure the application is stable under real-world usage.

### Checklist

- [x] Integrate Google Drive with discovery.
- [x] Integrate discovery with the local library.
- [x] Integrate downloads with offline storage.
- [x] Integrate reader with local and remote content.
- [x] Validate reading progress synchronization.
- [x] Test poor network conditions.
- [x] Test large comics.
- [x] Test memory consumption.
- [x] Test repeated navigation.
- [x] Test interrupted operations.
- [x] Test application lifecycle.
- [x] Test offline startup.
- [x] Review logging.
- [x] Review exception handling.
- [x] Review security.
- [x] Measure performance.

### Prompt

```text
Implement Stage 6 of MComic.

Perform full application integration and reliability validation.

Integrate:

- Domain.
- Application.
- Infrastructure.
- Google Drive.
- SQLite.
- Local storage.
- Download manager.
- Comic reader.
- UraniumUI interface.

Requirements:

1. Validate complete discovery-to-reading workflow.
2. Validate online reading.
3. Validate offline reading.
4. Validate download and recovery workflows.
5. Validate reading progress persistence.
6. Validate favorites and library synchronization.
7. Validate provider error propagation.
8. Validate application lifecycle.
9. Review memory consumption.
10. Review image loading performance.
11. Review stream disposal.
12. Review cancellation behavior.
13. Review concurrency.
14. Review logging and diagnostics.

Test scenarios:

- Public Google Drive folder.
- Empty collection.
- Large comic archive.
- Corrupt comic archive.
- Network interruption.
- API quota exhaustion.
- Offline startup.
- Interrupted download.
- Reopening a partially read comic.
- Switching between comics.
- Repeated navigation.
- Application suspension and resume.

Performance:

- Avoid unnecessary image decoding.
- Avoid retaining unused streams.
- Limit concurrent downloads.
- Use appropriate image caching.
- Prevent redundant network requests.

Security:

- Never expose API keys in logs.
- Validate external resource identifiers.
- Avoid arbitrary local file access.
- Handle malformed URLs.
- Validate downloaded content.

Do not introduce unnecessary architectural changes.

Do not commit.

Provide test evidence, performance observations and known issues.
```

### Acceptance Criteria

- [x] Complete workflow works.
- [x] Online and offline reading work.
- [x] Large comics are handled safely.
- [x] No significant resource leaks.
- [x] Error handling is consistent.
- [x] No critical integration defects remain.

---

## Stage 7 — Additional Providers and Format Extensibility

### Objective

Expand the provider ecosystem and comic format support without changing the core application architecture.

### Checklist

- [x] Review provider abstraction.
- [x] Implement provider registration/discovery.
- [x] Implement provider configuration.
- [x] Implement provider management UI.
- [x] Investigate Dropbox public resources.
- [x] Investigate OneDrive public resources.
- [ ] Implement additional providers where feasible. *(Dropbox and OneDrive deferred — see ADR-001; both require OAuth 2.0 authentication which is out of scope for Stage 7.)*
- [x] Investigate CBR support. *(Approved and implemented via SharpCompress 1.0.0 — see ADR-002.)*
- [x] Investigate PDF support. *(Approved and implemented via PDFtoImage 6.0.0 — see ADR-003.)*
- [x] Validate provider-independent reading.
- [x] Validate format extensibility.
- [x] Update documentation.

### Prompt

```text
Implement Stage 7 of MComic.

Expand provider and format extensibility.

First, audit the existing architecture.

Do not modify working components without a clear justification.

Provider requirements:

1. Review IComicProvider and IComicStorageProvider.
2. Identify missing provider capabilities.
3. Implement provider registration.
4. Implement provider configuration.
5. Implement provider discovery UI.
6. Investigate Dropbox public content access.
7. Investigate OneDrive public content access.
8. Implement additional providers only when technically viable.

Format requirements:

1. Investigate CBR support.
2. Investigate PDF support.
3. Evaluate licensing and platform compatibility.
4. Evaluate memory consumption.
5. Define format-specific reader adapters.
6. Preserve the existing CBZ implementation.

Architectural constraints:

- Do not introduce provider-specific dependencies into Domain.
- Do not duplicate reader implementations unnecessarily.
- Keep provider configuration isolated.
- Preserve existing application behavior.
- Document unsupported provider capabilities.

Testing:

- Provider registration.
- Provider isolation.
- Multiple provider instances.
- Format identification.
- Reader adapter selection.
- Existing regression tests.

Do not commit.

Report implemented providers, format support and remaining limitations.
```

### Acceptance Criteria

- [ ] Provider architecture supports extensions.
- [ ] Existing Google Drive functionality remains operational.
- [ ] New formats do not compromise existing reading.
- [ ] Provider configuration is extensible.

---

## Stage 8 — Release Preparation

### Objective

Prepare MComic for distribution and establish a maintainable release process.

### Checklist

- [ ] Review application branding.
- [ ] Configure application icons.
- [ ] Configure splash screens.
- [ ] Configure package identifiers.
- [ ] Configure application versioning.
- [ ] Configure Android release builds.
- [ ] Configure Windows release builds.
- [ ] Validate iOS signing requirements.
- [ ] Validate Mac Catalyst packaging.
- [ ] Review permissions.
- [ ] Review privacy requirements.
- [ ] Review Google API key configuration.
- [ ] Review crash handling.
- [ ] Review release logging.
- [ ] Complete README.
- [ ] Complete user documentation.
- [ ] Complete installation instructions.
- [ ] Validate clean release builds.

### Prompt

```text
Implement Stage 8 of MComic.

Prepare the application for its first release.

Requirements:

1. Review application branding.
2. Configure application metadata.
3. Configure icons and splash screens.
4. Configure package identifiers.
5. Configure versioning.
6. Validate Android Release builds.
7. Validate Windows Release builds.
8. Validate iOS requirements.
9. Validate Mac Catalyst requirements.
10. Review platform permissions.
11. Review privacy and security.
12. Review API key configuration.
13. Review logging and diagnostics.
14. Complete developer documentation.
15. Complete user documentation.
16. Prepare release notes.

Important:

- Do not embed development credentials.
- Do not expose API keys.
- Do not include unnecessary permissions.
- Do not package development-only dependencies.
- Preserve offline functionality.
- Ensure release builds do not depend on development paths.

Run the full test suite.

Perform clean Release builds for available platforms.

Document platforms that cannot be validated due to
missing signing credentials or build environments.

Do not commit.

Deliver a release-readiness report.
```

### Acceptance Criteria

- [ ] Release builds succeed on available platforms.
- [ ] Branding is complete.
- [ ] Credentials are handled safely.
- [ ] Documentation is complete.
- [ ] Release limitations are documented.

---

# 4. Global Development Rules

These requirements apply to every stage.

## 4.1 Agent Execution Rules

- Execute only the currently requested stage.
- Inspect existing implementation before modifying files.
- Preserve previously completed stages.
- Do not rewrite working components unnecessarily.
- Do not commit changes.
- Do not push changes.
- Do not create speculative implementations for future stages.
- Do not report tests as passing without executing them.
- Document blockers and technical limitations.
- Avoid unnecessary abstractions.

## 4.2 Code Quality

- Nullable reference types enabled.
- Async-first APIs.
- CancellationToken propagation.
- Explicit resource disposal.
- No blocking operations on the UI thread.
- No business logic inside code-behind.
- Dependency injection for application services.
- Separation of concerns.
- Meaningful exception handling.
- Unit tests for business-critical functionality.

## 4.3 Dependency Management

Every stage that introduces a dependency must:

1. Query NuGet.
2. Identify the latest stable release.
3. Verify target framework compatibility.
4. Verify transitive dependencies.
5. Check licensing.
6. Update centralized package versions.
7. Validate restore and build.

Never use arbitrary package versions copied from old tutorials.

## 4.4 Documentation

Maintain:

```text
README.md
docs/
├── architecture/
├── decisions/
├── development/
└── user-guide/
```

Update documentation whenever architecture, configuration or application behavior changes.

## 4.5 Testing Policy

Testing must be incremental.

Recommended targets:

- Domain: 90%+ line coverage.
- Application: 90%+ line coverage.
- Infrastructure: comprehensive tests for provider and persistence behavior.
- Reader: comprehensive archive, navigation and lifecycle tests.

Coverage is a quality indicator, not a substitute for meaningful assertions.

---

# 5. Definition of Done

A stage is complete only when:

- [ ] All applicable checklist items are completed.
- [ ] Implementation matches the stage scope.
- [ ] Solution builds successfully.
- [ ] Relevant automated tests pass.
- [ ] Existing functionality remains operational.
- [ ] Documentation reflects the actual implementation.
- [ ] No unexplained critical issues remain.
- [ ] Agent provides implementation evidence.
- [ ] Agent identifies remaining limitations.

The next stage must not begin automatically.

The developer reviews the completed stage and explicitly authorizes the next stage.

---

# 6. Initial MVP Delivery Target

The first usable MComic release should contain:

| Feature | Required |
|---|---|
| .NET 11 MAUI | Yes |
| UraniumUI | Yes |
| Google Drive public folders | Yes |
| Comic collection browsing | Yes |
| CBZ reading | Yes |
| Image folder reading | Yes |
| Comic covers | Yes |
| Local library | Yes |
| Favorites | Yes |
| Reading progress | Yes |
| Offline downloads | Yes |
| Dark mode | Yes |
| Vertical reading | Yes |
| Horizontal reading | Yes |
| CBR | Future |
| PDF | Future |
| Dropbox | Future |
| OneDrive | Future |

---

# 7. Recommended Execution Sequence

```text
Stage 0
  Technical Foundation
       |
       v
Stage 1
  Domain and Application
       |
       v
Stage 2
  Google Drive Provider
       |
       v
Stage 3
  Local Persistence and Offline Library
       |
       v
Stage 4
  Comic Reader Engine
       |
       v
Stage 5
  UraniumUI Application
       |
       v
Stage 6
  Integration and Performance
       |
       v
Stage 7
  Additional Providers and Formats
       |
       v
Stage 8
  Release Preparation
```

**MComic's primary architectural objective is to separate content discovery, content storage and comic rendering.**

Google Drive is the first content source, not the foundation of the application.

This ensures that future integrations can expand the application without requiring a redesign of its core architecture.