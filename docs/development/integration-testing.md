# Integration Testing Strategy (Stage 06)

## 1. Test Projects and Responsibilities

MComic uses **xUnit v3** (`xunit.v3` `4.0.4`) and **NSubstitute** (`6.2.0`) across five automated test projects targeting `net11.0`, with zero external network dependencies in deterministic test runs:

| Test Project | Focus | Automated Test Count |
|---|---|---|
| `tests/MComic.Domain.Tests` | Entities, value objects, domain invariants, validation rules | 31 |
| `tests/MComic.Application.Tests` | Use cases, discovery-to-library sync, bounded download concurrency, favorites, progress | 18 |
| `tests/MComic.Infrastructure.Tests` | Google Drive URL parsing/discovery/pagination/resilience/API key redaction, SQLite persistence & migrations, local storage atomic writes, cache eviction & active leases | 94 |
| `tests/MComic.Reader.Tests` | CBZ inspection, natural page ordering, image header validation, local/provider image folders, remote CBZ cache reuse & corruption recovery, large 120–150 page CBZ archives, performance & memory baseline | 45 |
| `tests/MComic.App.Tests` | DI graph validation, localization parity (`pt-BR` / `en-US`), settings persistence, ViewModel states, and full-stack end-to-end integration tests | 23 |
| **Total** | | **211** |

---

## 2. Full-Stack End-to-End Integration Harness

`tests/MComic.App.Tests/EndToEndIntegrationTests.cs` wires the real DI registrations (`AddMComicApplication`, `AddMComicLocalPersistence`, `AddMComicGoogleDriveProvider`, `AddMComicReader`, and Presentation services/ViewModels) against:

- Isolated per-test temporary directories (`AppData/` and `Cache/`).
- Real SQLite database files (`mcomic.db`) with connection pooling disabled during teardown so simulated restarts reopen the database cleanly.
- Controlled `HttpMessageHandler` doubles simulating Google Drive API v3 JSON responses, media streaming, truncated downloads, HTTP `429`/`403`/`404` errors, and complete offline mode (`HttpRequestException`).

### Key Scenarios Covered

1. **Complete User Journey (`FullWorkflow_DiscoverFavoriteReadDownloadRestartOfflineAndRemove_WorksEndToEnd`):**
   - Public Google Drive folder discovery -> automatic persistence into SQLite library -> Comic Details load + cover fetch -> Favorite toggle + Library sync -> Online CBZ reading + progress persistence -> Offline download -> Simulated application restart in offline mode -> Offline Home/Library/Reader resumption + completion -> Offline removal preserving metadata, favorites, and reading progress.
2. **Interrupted Downloads & Crash Recovery (`InterruptedDownloadAndOrphanedTempFiles_RecoverSafelyWithoutCorruptingLibrary`):**
   - Truncated download fails validation, leaves no corrupt offline file, cleans up temp files, cleans up abandoned `.tmp` crash artifacts via `ICacheManagementService`, and succeeds on retry.
3. **Repeated Navigation & Resource Safety (`RepeatedNavigationCycles_ReleaseLeasesAndDoNotLeakSubscriptions`):**
   - 15 consecutive Reader open/navigate/close cycles + 5 repeated `DownloadsViewModel` and `ComicDetailsViewModel` load/unsubscribe cycles verify `0` skipped active leases on cache cleanup and idempotent `DisposeAsync()`.
4. **Missing Local File Consistency (`MissingLocalContentFile_ReportsUnavailableOfflineGracefully`):**
   - Externally deleting a `.cbz` backing file causes `IComicCatalogService` to report `IsAvailableOffline = false` cleanly.
5. **Localized Provider Error Propagation (`DiscoveryErrors_PropagateToLocalizedUiErrorWithoutLeakingApiKey`):**
   - HTTP `429`, `403`, and `404` responses produce localized UI errors without leaking the configured API key.

---

## 3. Running Automated Tests

```powershell
dotnet restore MComic.slnx
dotnet build MComic.slnx --no-restore

# Run all 5 test projects
foreach ($proj in Get-ChildItem tests\*\*.csproj) {
    dotnet test --project $proj.FullName --no-build
}
```

> Note: Running `dotnet test MComic.slnx` directly attempts to execute the non-test MAUI head project `src/MComic/MComic.csproj` as a runnable target and prompts for `--device`. Run the five test projects under `tests/` explicitly as shown above.
