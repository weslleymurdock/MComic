# Provider and Format Extensibility Testing (Stage 07)

## 1. Test Scope and Strategy

All Stage 07 tests are deterministic, offline, and run on `net11.0` without requiring live cloud accounts, external network calls, or third-party credentials.

| Test Project | Test File | Coverage |
|---|---|---|
| `MComic.Application.Tests` | `Services/ProviderExtensibilityTests.cs` | Provider ID validation, `ComicProviderStateService` descriptors & capabilities, public link validation, enable/disable isolation, and multi-provider failure isolation in `ComicDiscoveryService`. |
| `MComic.Reader.Tests` | `Sources/FormatExtensibilityAndAdaptersTests.cs` | Binary signature detection (ZIP/CBZ, RAR4/RAR5/CBR, PDF, unknown), CBR RAR4 inspection/ordering/loading/traversal/encryption/corrupt handling, PDF on-demand PDFium rendering/navigation/lock disposal/corrupt handling, unsupported format rejection (CB7, renamed text), DI adapter registration, and cross-provider reader validation (`google-drive`, custom provider, local offline storage). |
| `MComic.App.Tests` | `ProviderManagementUiTests.cs` | `SettingsViewModel` dynamic provider management, enable/disable persistence via `PreferencesComicProviderPreferenceStore`, default public link validation, live `pt-BR`/`en-US` localization switching, and `DiscoverViewModel` provider selection & disabled-provider guard. |
| `MComic.App.Tests` | `LocalizationAndSettingsTests.cs` | Enforces exact key parity and non-empty values between `AppStrings.resx` (`pt-BR`) and `AppStrings.en-US.resx` (`en-US`). |

---

## 2. Running All Automated Test Suites

Run each test project explicitly (avoiding running the MAUI executable as a test project):

```powershell
foreach ($project in Get-ChildItem tests\*\*.csproj) {
    dotnet test $project.FullName
}
```

## 3. Platform Build Validation

```powershell
dotnet restore MComic.slnx
dotnet build MComic.slnx
dotnet build src/MComic/MComic.csproj -f net11.0-windows10.0.19041.0
dotnet build src/MComic/MComic.csproj -f net11.0-android
```

iOS (`net11.0-ios`) and Mac Catalyst (`net11.0-maccatalyst`) require a macOS build host and cannot be compiled natively on Windows.
