# ADR-001: Public Cloud Provider Authentication and Dropbox / OneDrive Feasibility

- **Status:** Accepted
- **Date:** 2026-12-17
- **Stage:** Stage 07 — Additional Providers and Format Extensibility

---

## 1. Context

MComic's MVP and Stage 07 target public/shared cloud folder discovery, metadata retrieval, cover resolution, streaming, and offline downloading without requiring end users to sign in with private cloud accounts or manage OAuth account sessions.

Google Drive API v3 supports unauthenticated public folder enumeration (`GET /files?q='{id}' in parents`) and media streaming (`GET /files/{id}?alt=media`) using only a project-level Google Cloud API key (no user OAuth flow).

Stage 07 requires evaluating whether **Dropbox** and **OneDrive** public shared links can support the same public folder discovery workflow safely, reliably, and without introducing private-account OAuth authentication.

---

## 2. Technical Investigation

### 2.1 Dropbox Public Content

| Capability / Requirement | Official Dropbox API v2 Behavior |
|---|---|
| Anonymous public folder listing (`POST /2/files/list_folder` with `shared_link`) | **Not supported.** Dropbox API v2 requires a valid OAuth 2.0 `Authorization: Bearer <token>` header tied to a **User** authentication context (`files.metadata.read`). App-only credentials (`Basic base64(app_key:app_secret)`) are rejected or unsupported for `files/list_folder` with shared links. |
| Shared link metadata (`POST /2/sharing/get_shared_link_metadata`) | Requires authentication (User OAuth 2.0 token; does not enumerate child files in a folder). |
| Direct file download via API (`POST /2/sharing/get_shared_link_file`) | Requires User OAuth 2.0 authentication. |
| Recursive listing with `shared_link` | Even with User OAuth, `recursive: true` is rejected for `shared_link` calls; callers must walk subfolders iteratively. |
| Unauthenticated web URL manipulation (`?dl=1` / `?raw=1`) | Works only for direct download of a single shared file or downloading an **entire shared folder as a single monolithic `.zip` archive**. It provides no folder listing API, no pagination, no per-file metadata, no cover discovery, and no individual comic streaming. |
| Rate limits & app registration | Requires registering a Dropbox App in the Dropbox App Console and managing OAuth 2.0 PKCE + refresh token lifecycles per user. |

**Access Mode Classification:**
- **Anonymous public-link access:** Cannot list folder contents, paginate, inspect metadata, or stream individual files inside a shared folder.
- **Application-credential access:** Not supported by `/2/files/list_folder` or `/2/sharing/get_shared_link_file`.
- **User OAuth / private account access:** Required by Dropbox API v2 for shared-folder enumeration, which is explicitly out of scope for Stage 07.

### 2.2 OneDrive Public Content

| Capability / Requirement | Official Microsoft Graph API Behavior |
|---|---|
| Anonymous public folder listing (`GET /shares/{shareId}/driveItem/children`) | **Not supported.** Every Microsoft Graph `/shares/` request requires an OAuth 2.0 `Authorization: Bearer <token>` header; unauthenticated requests fail immediately with `401 Unauthorized`. |
| Share URL encoding (`u!` base64url token) | Supported only on authenticated Graph calls. |
| Application-only auth (Client Credentials flow in Microsoft Entra ID) | Requires tenant-level admin consent (`Files.Read.All` / `Sites.Read.All`) and works **only** for organizational SharePoint / OneDrive for Business tenants. It **cannot** access personal consumer OneDrive (`onedrive.live.com` / `1drv.ms`) public links. |
| Interactive user auth (Delegated OAuth 2.0) | Requires Microsoft Entra ID app registration, user sign-in, token acquisition, refresh token storage, and consent screens. |
| Unauthenticated web scraping / embed endpoints | Undocumented, subject to CORS/cookie/anti-bot walls, and unsuitable for a reliable production provider. |

**Access Mode Classification:**
- **Anonymous public-link access:** Rejected by Microsoft Graph (`401 Unauthorized`).
- **Application-only access:** Not viable for consumer OneDrive public links and requires enterprise tenant admin consent for organizational links.
- **User OAuth / private account access:** Required by Microsoft Graph for general shared-link discovery, which is explicitly out of scope for Stage 07.

---

## 3. Decision

1. **Defer Dropbox provider implementation** until a future stage explicitly approves User OAuth 2.0 authentication and secure per-user token storage (`SecureStorage`).
2. **Defer OneDrive provider implementation** until a future stage explicitly approves Microsoft identity (OAuth 2.0 delegated auth) and secure token lifecycle management.
3. **Invest in provider extensibility infrastructure now** so additional providers can be plugged in via DI without modifying Domain, Application, or Presentation:
   - Introduce `ComicProviderCapabilities`, `ComicProviderDescriptor`, `IComicProviderMetadataProvider`, and `IComicProviderStateService` in `MComic.Application` so providers declare their capabilities, availability, configuration status, public link validation rules, and enabled/disabled state consistently.
   - Ensure `ComicProviderRegistry` validates provider identifiers strictly and preserves deterministic lookup and isolation.
   - Ensure `ComicDiscoveryService` isolates failures during multi-provider discovery and respects disabled providers without deleting stored comics.
   - Upgrade Settings and Discover UI to render registered providers dynamically from `IComicProviderRegistry` and `IComicProviderStateService` instead of hardcoding Google Drive references in multiple ViewModels.

---

## 4. Consequences

- **Positive:**
  - MComic does not introduce fragile web-scraping workarounds, undocumented endpoints, or unauthorized OAuth flows.
  - Zero unnecessary third-party cloud SDK dependencies are added.
  - Adding Dropbox, OneDrive, or any future provider (such as an authenticated provider or public HTTP/OPDS catalog) requires implementing `IComicProvider`, `IComicStorageProvider`, and `IComicProviderMetadataProvider` in `MComic.Infrastructure` and registering them via DI.
- **Limitations:**
  - Google Drive remains the sole active built-in cloud provider in Stage 07.
  - Dropbox and OneDrive remain explicitly marked as **Deferred** (blocked on out-of-scope OAuth 2.0 authentication).
