# Provider Extensibility Architecture (Stage 07)

## 1. Overview

MComic isolates all cloud-storage specifics inside `MComic.Infrastructure` while exposing provider-independent discovery, storage, capability, and configuration-status contracts in `MComic.Application`.

```text
MComic (Presentation)
  ├── DiscoverViewModel ──▶ IComicDiscoveryService, IComicProviderRegistry, IComicProviderStateService
  └── SettingsViewModel ──▶ IComicProviderStateService
                                    │
                                    ▼
MComic.Application
  ├── IComicProvider                 (discovery & metadata)
  ├── IComicStorageProvider          (streaming & download)
  ├── IComicProviderMetadataProvider (capabilities, configuration status, input validation)
  ├── IComicProviderRegistry         (deterministic lookup, ID validation, duplicate rejection)
  └── IComicProviderStateService     (enable/disable, optional default public link, availability)
                                    │
                                    ▼
MComic.Infrastructure
  └── Providers/GoogleDrive/
        ├── GoogleDriveComicProvider
        ├── GoogleDriveStorageProvider
        └── GoogleDriveProviderMetadataProvider
```

---

## 2. Core Contracts

### 2.1 `ComicProviderCapabilities` (Flags Enum)
Declares what a provider supports without hardcoding provider IDs in Application or Presentation:
- `PublicFolderDiscovery` — enumerating nested collections and comics from a public folder link/ID.
- `DirectFileDiscovery` — discovering a single comic from a direct public file link/ID.
- `MetadataRetrieval` — retrieving remote publication/file metadata.
- `ContentStreaming` — opening on-demand readable content streams.
- `OfflineDownload` — supporting chunked downloads with progress reporting.
- `ConfigurablePublicLink` — allowing users to configure a default public folder/resource link in Settings.
- `RequiresApiKey` — requiring an externally configured API key (never stored in plain preferences).

### 2.2 `ComicProviderDescriptor`
Immutable, non-sensitive descriptor returned for UI and orchestration:
- `ProviderId` (validated `[a-z0-9][a-z0-9_-]{1,63}`, case-insensitive)
- `DisplayName`
- `Capabilities` (`ComicProviderCapabilities`)
- `IsConfigured` (boolean; secrets are never exposed)
- `IsEnabled` (user-controlled toggle; disabling never deletes stored comics)
- `IsAvailable` (`IsEnabled && IsConfigured`)
- `DefaultPublicLink` (optional non-sensitive public URL/ID configured by the user or environment)
- `RequiresConfigurationNotice` (indicates missing external configuration such as an API key)

### 2.3 `IComicProviderMetadataProvider`
Optional per-provider metadata and validation contract registered via `TryAddEnumerable` alongside `IComicProvider` and `IComicStorageProvider`:
- `ProviderId`, `DisplayName`, `Capabilities`
- `GetConfigurationStatus()` — reports `IsConfigured` and optional default public link without exposing secrets.
- `ValidatePublicLink(string input)` — validates provider-specific public URLs or identifiers so Presentation never hardcodes provider regexes.

Providers that do not register a custom `IComicProviderMetadataProvider` receive sensible defaults derived from `IComicProvider` and `IComicStorageProvider` so existing tests and minimal custom providers continue working seamlessly.

### 2.4 `IComicProviderStateService`
Coordinates provider enable/disable state, optional non-sensitive default public links, and availability across Application and Presentation:
- Persists enabled/disabled state and optional public link in `IPreferencesStore` (or in-memory default in non-UI hosts).
- Never stores API keys or secrets.
- Disabling a provider prevents new discovery requests against that provider while preserving all previously discovered library comics, collections, favorites, reading progress, and offline downloads.

---

## 3. Provider Registration, Validation, and Isolation

- `ComicProviderRegistry` enforces strict provider identifier validation (non-empty, safe characters `[A-Za-z0-9_-]`, no whitespace/path characters) and rejects duplicate provider identifiers case-insensitively.
- `ComicDiscoveryService`:
  - Checks provider enabled state via `IComicProviderStateService` when targeting a provider explicitly (raising `ProviderAccessException` if disabled).
  - During aggregate discovery (`ProviderId == null`), skips disabled/unavailable providers and isolates per-provider failures so one failing provider does not break discovery from unrelated healthy providers.
- Provider persistence identity uses `ProviderContentReference(ProviderId, ResourceId, SourceUri)` in existing SQLite tables (`comics`, `comic_pages`, `collections`). No SQLite schema migration is required.

---

## 4. Built-in Providers and Deferred Integrations

| Provider | Status | Capabilities | Authentication |
|---|---|---|---|
| **Google Drive** (`google-drive`) | **Implemented** | Public folder discovery, direct file discovery, metadata retrieval, streaming, offline download, configurable public link | Project-level Google Cloud API key (`MCOMIC_GOOGLE_DRIVE_API_KEY`); no user OAuth |
| **Dropbox** | **Deferred** (see [ADR-001](../decisions/ADR-001-provider-authentication.md)) | N/A | Requires User OAuth 2.0 for shared folder listing (out of scope) |
| **OneDrive** | **Deferred** (see [ADR-001](../decisions/ADR-001-provider-authentication.md)) | N/A | Requires Microsoft Graph OAuth 2.0 Bearer token (out of scope) |
