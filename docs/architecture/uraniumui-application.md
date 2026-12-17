# UraniumUI Application and User Experience (Stage 05)

## 1. UraniumUI Compatibility and Configuration

MComic integrates **UraniumUI `3.0.0`** centrally managed in `Directory.Packages.props`:

| Package | Version | License | Target Frameworks | Purpose |
|---|---|---|---|---|
| `UraniumUI` | `3.0.0` | Apache-2.0 / MIT (enisn/UraniumUI) | `net10.0`, `net10.0-android36.0`, `net10.0-ios26.0`, `net10.0-maccatalyst26.0`, `net10.0-windows10.0.19041` | Core UraniumUI page/control foundation (`UraniumContentPage`). |
| `UraniumUI.Material` | `3.0.0` | Apache-2.0 / MIT | Same as above | Material Design theme resources (`material:StyleResource`) and controls (`TextField`, `CheckBox`). |
| `UraniumUI.Icons.MaterialSymbols` | `3.0.0` | Apache-2.0 / MIT | Same as above | Material Symbols icon font registration (`AddMaterialSymbolsFonts()`). |

All three packages were verified via the official NuGet flat-container API (`https://api.nuget.org/v3-flatcontainer/{id}/index.json`) and validated against .NET 11 (`Microsoft.Maui.Controls` `11.0.20`) on both `net11.0-windows10.0.19041.0` and `net11.0-android` with 0 warnings and 0 errors.

### Initialization (`src/MComic/MauiProgram.cs` & `src/MComic/App.xaml`)

- `MauiProgram.CreateMauiApp()` chains `.UseUraniumUI()`, `.UseUraniumUIMaterial()`, and `fonts.AddMaterialSymbolsFonts()`.
- `App.xaml` merges `Resources/Styles/Colors.xaml`, `Resources/Styles/Styles.xaml`, and `<material:StyleResource ColorsOverride="{x:Reference AppColors}" />` so MComic's light and dark color tokens override UraniumUI Material's default palette consistently.

---

## 2. Presentation Architecture

The presentation layer lives in `src/MComic/` and follows strict Clean Architecture + MVVM:

- **Zero direct SQLite, filesystem, or Google Drive SDK usage in Pages or ViewModels:** All data flows through `MComic.Application` services (`IComicCatalogService`, `IComicDiscoveryService`, `IFavoriteService`, `ILocalLibraryService`, `IComicDownloadService`, `ICacheManagementService`) and `MComic.Reader` (`IComicReaderService`, `IComicReaderSession`).
- **Compiled bindings:** Every XAML page and `DataTemplate` specifies `x:DataType`.
- **Platform-independent ViewModels:** All 7 ViewModels (`HomeViewModel`, `LibraryViewModel`, `DiscoverViewModel`, `ComicDetailsViewModel`, `DownloadsViewModel`, `SettingsViewModel`, `ReaderViewModel`) depend only on pure interfaces (`INavigationService`, `IDialogService`, `IUiDispatcher`, `IAppSettingsService`, `ILocalizationService`, `IDownloadTrackerService`, `IComicCoverService`, `IProviderConfigurationStatusService`) and are unit-tested on `net11.0` in `tests/MComic.App.Tests` without starting a MAUI runtime.
- **No Service Locator:** Every service, ViewModel, Page, `AppShell`, and `App` receives dependencies via constructor injection.

---

## 3. Navigation Structure

`AppShell.xaml` defines a five-tab Shell `TabBar` for primary destinations plus two registered detail routes (`AppRoutes.cs`):

- **Primary tabs:** `home` (`HomePage`), `library` (`LibraryPage`), `discover` (`DiscoverPage`), `downloads` (`DownloadsPage`), `settings` (`SettingsPage`).
- **Detail routes:** `comic-details` (`ComicDetailsPage`) and `comic-reader` (`ReaderPage`), registered once in `AppShell` via `Routing.RegisterRoute(...)`.
- **Trim-safe parameter passing:** Detail pages implement `IQueryAttributable` and explicitly URL-decode `comicId` via `Uri.UnescapeDataString(...)`.
- **Duplicate stack protection:** `ShellNavigationService` serializes navigation requests with a `SemaphoreSlim` gate on the main thread.

---

## 4. Visual Design System & Themes

- Supports **System**, **Light**, and **Dark** themes via `AppThemePreference` and `MauiThemeService` (`Application.Current.UserAppTheme`).
- `Resources/Styles/Colors.xaml` defines semantic light and dark tokens (`Background`/`BackgroundDark`, `Surface`/`SurfaceDark`, `Primary`/`PrimaryDark`, `Secondary`/`SecondaryDark`, `Error`/`ErrorDark`, `ReaderBackdrop`, `ReaderOverlay`), spacing tokens, and typography styles.
- `Resources/Styles/Styles.xaml` defines reusable card, error banner, chip, button (minimum `44×44` touch targets), and reader overlay control styles.

---

## 5. Localization

- Default and primary language: **Brazilian Portuguese (`pt-BR`)** in `src/MComic/Resources/Localization/AppStrings.resx` (`<NeutralLanguage>pt-BR</NeutralLanguage>`).
- Secondary language: **United States English (`en-US`)** in `src/MComic/Resources/Localization/AppStrings.en-US.resx`.
- `LocalizationService` defaults explicitly to `pt-BR` (never relying on device culture on first launch), applies `CultureInfo.CurrentCulture`, `CultureInfo.CurrentUICulture`, `CultureInfo.DefaultThreadCurrentCulture`, and `CultureInfo.DefaultThreadCurrentUICulture`, and notifies XAML bindings (`{Binding Strings[Key]}`) and `AppShell` tab titles live when the user switches language.
- Automated test `LocalizationAndSettingsTests.ResxFiles_PtBrAndEnUs_HaveSynchronizedNonEmptyKeys` enforces key parity between both `.resx` files.

---

## 6. Settings Persistence

- `AppSettingsService` persists `UserPreferences` (`Theme`, `LanguageCode`, `DefaultReadingMode`, `DefaultReadingDirection`, `DefaultFitMode`, `HideControlsOnTap`) through `IPreferencesStore` (`MauiPreferencesStore` backed by `Preferences.Default`).
- `App` calls `settingsService.Initialize()` during startup so saved theme and language preferences apply immediately across restarts.
- No SQLite schema migration was added for presentation preferences.

---

## 7. Comic Reader UI Integration & Session Lifecycle

`ReaderPage` and `ReaderViewModel` consume `MComic.Reader` (`IComicReaderService` and `IComicReaderSession`) directly without reimplementing archive inspection, natural ordering, or progress persistence:

- **Session ownership:** `ReaderViewModel` owns the active `IComicReaderSession` (`IAsyncDisposable`), guarded by a `SemaphoreSlim` to prevent duplicate sessions on repeated navigation. `ReaderPage.OnDisappearing` calls `CloseSessionAsync()`, which cancels in-flight page loads, flushes progress (`CloseAsync`), and disposes the session (`DisposeAsync`).
- **Stream & cache lease safety:** Every page load uses `await using var pageContent = await session.LoadPageAsync(index, ct)` to copy the single page's bytes and immediately release the underlying file stream and `IStorageResourceLeaseTracker` lease.
- **Rapid navigation cancellation:** Each navigation cancels the previous `CancellationTokenSource` and increments a monotonic `_loadSequence` counter so superseded or stale page results are never rendered.
- **Bounded vertical loading:** In `ReadingMode.Vertical`, `ReaderViewModel` maintains a bounded sliding window (`VerticalWindowRadius = 2`, maximum 5 pages resident in memory) and clears image bytes from all slots outside the active window.
- **Controls & interactions:** Tap toggles overlay controls, swipe left/right respects `LeftToRight` and `RightToLeft`, and controls expose single-page/horizontal/vertical modes, reading direction toggle, fit width/height/original, and zoom (`100%`–`300%`).

---

## 8. Provider Configuration & Known Limitations

- **Google Drive API key configuration:** `MauiProgram` reads `MCOMIC_GOOGLE_DRIVE_API_KEY` (and optional `MCOMIC_GOOGLE_DRIVE_DEFAULT_ROOT`) from environment variables into `GoogleDriveProviderOptions`. API keys are never hardcoded, never stored in plain `Preferences`, and never logged. `ProviderConfigurationStatusService` exposes only a boolean configured flag to the UI.
- **Known limitations:**
  - Interactive UI runtime validation on physical Android/iOS/macOS devices and automated UI tests are not executed in this headless environment; presentation logic, DI resolution, resource synchronization, and reader lifecycle are validated via `MComic.App.Tests`, and full compilation is validated on `net11.0-windows10.0.19041.0` and `net11.0-android`.
  - iOS and Mac Catalyst targets cannot be compiled on Windows without a macOS build host; compatibility is preserved via target-framework-safe MAUI APIs (`SafeAreaEdges`, `Shell`, `Preferences`).
  - Manual UI validation checklist: launch on Windows or Android emulator, verify all 5 Shell tabs, toggle Light/Dark/System themes, switch `pt-BR`/`en-US`, explore a public Google Drive folder (with `MCOMIC_GOOGLE_DRIVE_API_KEY` set), open Comic Details, download/cancel/remove an offline comic, and open a CBZ or image folder in the Reader across SinglePage, Horizontal, Vertical, LTR/RTL, and zoom controls.
