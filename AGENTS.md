# AGENTS.md — MComic

This file defines mandatory rules for every development agent working in this repository. It complements the project roadmap and applies to every stage, feature, fix, and refactoring.

In case of conflict, prioritize security, compatibility, and the approved architecture. Do not change established architectural decisions without a technical justification and a documented decision.

## 1. General Execution Rules

1. Read this file, `README.md`, the roadmap, and relevant architecture documentation before starting work.
2. Inspect the existing implementation before proposing or making changes.
3. Implement only the requested scope. Do not implement future roadmap stages prematurely.
4. Preserve existing behavior and avoid unrelated refactoring.
5. Do not commit, create tags, or push unless explicitly authorized by the project owner.
6. Never report a build, test, or validation as successful unless it was actually executed and its result inspected.
7. Do not suppress warnings, exceptions, or test failures merely to obtain a green build.
8. Do not introduce dependencies, abstractions, projects, or layers without a demonstrable need.
9. Prefer official APIs and primary documentation.
10. At completion, report changed files, relevant decisions, commands executed, actual results, limitations, and outstanding work.

## 2. .NET Platform and Coding Standards

- Target framework: **.NET 11**, using `net11.0` and applicable MAUI-specific target frameworks.
- Language: C#.
- Client application: .NET MAUI.
- UI framework: UraniumUI, subject to compatibility validated against .NET 11.
- Nullable Reference Types and Implicit Usings must remain enabled unless a specific justification is documented.
- Use `async`/`await` for I/O, networking, database, file, and potentially long-running operations.
- Propagate `CancellationToken` through every cancellable asynchronous operation. Never discard a received token.
- Never block asynchronous operations with `.Result`, `.Wait()`, or equivalent APIs.
- Avoid `async void`, except for framework-required event handlers. Catch and handle exceptions in those event handlers.
- Prefer explicit types and clear contracts. Avoid unnecessary `object`, `dynamic`, and casts.
- Use `DateTimeOffset` for instants and timestamps. Use `DateOnly` and `TimeOnly` when they better represent the domain.
- Do not use `null!` to bypass nullable analysis without a documented justification.
- Do not introduce circular project dependencies.
- Respect layer boundaries. The Domain layer must remain independent of MAUI, Infrastructure, and external providers.

## 3. Services and Dependency Injection — Mandatory

**Every application or infrastructure service must be injectable and have its own interface.**

For every concrete service:

1. Create a corresponding interface, normally using the `I` prefix and the same service concept/name.
2. Make implementations depend on abstractions rather than unnecessary concrete implementations.
3. Register the interface and implementation in the dependency injection (DI) container.
4. Inject dependencies through a primary constructor, as required by Section 4.
5. Choose the lifetime deliberately (`Singleton`, `Scoped` where applicable, or `Transient`). Document non-obvious lifetime choices.
6. Do not use the Service Locator pattern, manually resolve dependencies through `IServiceProvider`, or access a global container.
7. Do not manually instantiate services in Pages, ViewModels, or other services when they should be supplied by DI.

Illustrative example:

```csharp
/// <summary>
/// Defines operations for retrieving comic collection information.
/// </summary>
public interface IComicCatalogService
{
    /// <summary>
/// Retrieves the available comic collections.
/// </summary>
/// <param name="cancellationToken">The token used to cancel the operation.</param>
/// <returns>The available comic collections.</returns>
    Task<IReadOnlyList<ComicCollection>> GetCollectionsAsync(
        CancellationToken cancellationToken);
}

/// <summary>
/// Provides comic catalog operations backed by registered content providers.
/// </summary>
/// <param name="providerRegistry">The registry containing available comic providers.</param>
public sealed class ComicCatalogService(
    IComicProviderRegistry providerRegistry) : IComicCatalogService
{
    /// <inheritdoc />
    public Task<IReadOnlyList<ComicCollection>> GetCollectionsAsync(
        CancellationToken cancellationToken)
    {
        return providerRegistry.GetCollectionsAsync(cancellationToken);
    }
}
```

Pure domain types, value objects, entities, DTOs, options, and components that are not services do not need artificial interfaces. Do not create an interface for every class indiscriminately; this requirement applies to services.

## 4. Primary Constructors — Mandatory

- Use C# **primary constructors** for classes and structs whenever a constructor is needed.
- Services, ViewModels, Pages, handlers, and components receiving dependencies must declare those dependencies through a primary constructor.
- Avoid conventional constructors whose only purpose is assigning parameters to fields.
- Do not create redundant constructors that merely delegate to another constructor.
- If a genuine framework, serialization, inheritance, or initialization limitation prevents using a primary constructor, document the reason in the code or task report.
- Do not use primary constructors to hide mutable state or introduce side effects in type declarations.
- Treat primary-constructor parameters used as dependencies as dependencies of the type. Do not copy them into fields without a reason.

Example:

```csharp
/// <summary>
/// Coordinates the comic reader page state.
/// </summary>
/// <param name="readerService">The service responsible for reader sessions.</param>
public sealed class ReaderViewModel(IComicReaderService readerService)
{
    // Implementation.
}
```

## 5. XML Documentation — Mandatory for Every API

**Every API declared in source code must have XML documentation (`///`), regardless of visibility.** This includes `public`, `protected`, `internal`, and `private` APIs.

Document at least:

- Classes, records, structs, interfaces, and delegates.
- Constructors and primary-constructor parameters.
- Methods, including private methods and overrides.
- Properties and indexers.
- Fields and constants.
- Events.
- Enumerations and every enum member.
- Operators and conversions.
- Extension methods.
- Asynchronous APIs, including the meaning of the result and cancellation behavior where relevant.

Rules:

1. Use `/// <summary>` to explain the purpose.
2. Use `<param>` for every parameter.
3. Use `<typeparam>` for every generic type parameter.
4. Use `<returns>` when a return value exists.
5. Use `<exception>` for relevant, expected exceptions.
6. Use `<remarks>` for contracts, side effects, limitations, or details that do not fit in the summary.
7. Use `<inheritdoc />` in contract implementations when inherited documentation accurately describes the behavior. Add implementation-specific documentation when needed.
8. For primary constructors, document parameters with `<param>` tags in the type's XML documentation.
9. Avoid redundant comments such as “Gets or sets the X property” when the member's actual meaning can be explained.
10. Comments must describe intent and contract, not repeat the implementation verbatim.
11. Do not edit generated code or third-party files solely to add documentation.

The build configuration must enable XML documentation generation and treat missing documentation as a quality failure. Because this project requires documentation for private members as well, configure and validate an analysis strategy that covers all declared members, not only the compiler's default warnings for public APIs. Do not globally suppress warnings to bypass this rule.

## 6. Language, Naming, and Localization

### 6.1 Code and Technical Documentation Language

- All identifiers must use English (`en-US`).
- All comments, XML documentation, technical log messages, test names, branch names, and development documentation must use English (`en-US`).
- Follow standard .NET naming conventions: `PascalCase` for types and public members, `camelCase` for parameters and local variables, and the `I` prefix for interfaces.
- Avoid ambiguous abbreviations.
- Never mix Portuguese and English in identifiers or code comments.

### 6.2 User Interface Languages

The application must be localizable from the beginning and support:

- **Brazilian Portuguese (`pt-BR`) — primary and default language.**
- **United States English (`en-US`) — secondary language.**

Every user-facing string must come from localized resources. Do not hardcode UI text in XAML, code-behind, ViewModels, services, or validation messages.

Use `.resx` resource files for both languages. Recommended structure:

```text
src/MComic.App/
└── Resources/
    └── Localization/
        ├── AppStrings.resx
        └── AppStrings.en-US.resx
```

Localization requirements:

- `AppStrings.resx` contains the primary Brazilian Portuguese (`pt-BR`) strings.
- `AppStrings.en-US.resx` contains the United States English translations.
- Explicitly configure the default culture and UI culture as `pt-BR`.
- Configure the neutral resource culture consistently with this strategy.
- Ensure predictable fallback behavior for missing resources.
- Do not rely on the device culture to determine the primary language; the product's initial default is `pt-BR`.
- Allow users to change the language in Settings when the preferences feature is implemented.
- Persist the selected preference and apply it consistently, including after application restarts.
- Use `CultureInfo`, `CultureInfo.CurrentUICulture`, and `CultureInfo.DefaultThreadCurrentUICulture` consistently.
- Dates, numbers, and monetary values must respect the appropriate culture.
- Do not concatenate localized sentences from fragments. Create complete resource strings with format placeholders.
- Keep the same resource keys in both `.resx` files.
- Do not put comic content, provider-supplied titles, or external metadata in UI resource files.
- Every new UI feature must include both translations in the same change. A partially localized screen is not acceptable.

## 7. MAUI and UraniumUI

- Use XAML for visual composition. Keep code-behind limited to framework lifecycle and event integration when necessary.
- Use MVVM for presentation state and behavior.
- Pages and ViewModels must receive dependencies through DI.
- Do not access databases, Google Drive, or the file system directly from Pages.
- Use UraniumUI controls when appropriate and compatible with the project's validated version.
- Do not introduce another UI framework without authorization.
- Follow accessibility practices: semantic labels, sufficient contrast, focus behavior, appropriate touch target sizes, and screen reader support.
- Do not perform I/O or heavy processing on the UI thread.
- Cancel and dispose of operations associated with Pages/ViewModels when their lifecycle requires it.
- Avoid keeping images, streams, or comic pages in memory unnecessarily.
- Test layouts at different screen sizes and display densities.

## 8. Architecture and Layer Dependencies

Respect these responsibilities:

- **Domain:** entities, value objects, enums, rules, and core domain contracts. It must not depend on MAUI, databases, HTTP, or providers.
- **Application:** use cases, application services, DTOs, and abstractions required by use cases. It must not depend on the UI or Infrastructure implementations.
- **Infrastructure:** implementations for persistence, networking, storage, downloads, files, archives, and external providers.
- **Reader:** reading/rendering logic and abstractions, without unnecessary coupling to the UI.
- **App:** composition, navigation, presentation, resources, and MAUI lifecycle integration.

Additional rules:

- Google Drive-specific DTOs must remain in Infrastructure.
- Do not expose external SDK types in Domain contracts.
- Do not allow the application to depend directly on a specific provider.
- Register dependencies in per-project/per-layer DI extension methods when this improves composition.
- Do not use `IServiceProvider` as a substitute for explicit dependency injection.
- Prefer strongly typed and validated options for configuration.
- Never include secrets, private tokens, or credentials in the repository.

## 9. NuGet and Dependency Management

Before adding, updating, or replacing any package:

1. Query the official NuGet API.
2. Identify the latest stable version.
3. Verify `TargetFrameworks` and compatibility with .NET 11/MAUI.
4. Inspect transitive dependencies and potential conflicts.
5. Check the package license and maintenance status.
6. Determine whether the functionality already exists in the framework or an approved dependency.
7. Update `Directory.Packages.props`.
8. Run restore, build, and relevant tests.

Use the NuGet flat-container API:

`https://api.nuget.org/v3-flatcontainer/{package-id}/index.json`

Do not automatically select the latest version if it is incompatible, a prerelease, or otherwise unsuitable. In that case, record the compatible stable version and the evidence supporting the decision.

## 10. Quality, Testing, and Error Handling

- Write tests for domain rules and use cases.
- Test services through their interfaces and verify observable behavior.
- Use test doubles for HTTP, storage, clocks, and other external resources.
- Do not depend on a real network in unit tests.
- Use integration tests to validate persistence, file parsing, and provider contracts.
- Test success, failure, cancellation, invalid inputs, and relevant boundaries.
- Avoid brittle tests that depend on execution order or global state.
- Do not catch generic exceptions without handling them or providing context.
- Never silently ignore exceptions.
- Show user-friendly, localized error messages in the UI; keep technical logs in English.
- Do not log tokens, keys, private URLs, or sensitive content.
- Avoid indiscriminate retries. Retry only transient failures, with limits and backoff.
- Ensure file and download operations are safe against interruption and partial files.

## 11. Security and External Content

- Treat all remote content as untrusted.
- Validate URLs, identifiers, and metadata received from providers.
- Do not bypass provider permissions or access restrictions.
- Do not assume that a public link makes all related files accessible.
- Do not expose API keys or credentials in logs, messages, exceptions, or version-controlled files.
- Prevent path traversal when saving or extracting files.
- Validate file extensions and actual file content before processing.
- Set reasonable limits for file sizes, entry counts, and memory consumption.
- Do not extract archives without validating destination paths.
- Use the application's private directories for local content.

## 12. Mandatory Process for Every Task or Stage

### Before implementation

- [ ] Read this `AGENTS.md`.
- [ ] Read the corresponding stage in the roadmap.
- [ ] Inspect the solution and affected projects.
- [ ] Identify existing contracts and behavior.
- [ ] Verify required dependencies and compatibility.
- [ ] Define tests and acceptance criteria.

### During implementation

- [ ] Create an interface for every new service.
- [ ] Register services in DI.
- [ ] Use primary constructors whenever constructors are needed.
- [ ] Document every API with XML, including non-public members.
- [ ] Use English (`en-US`) in code and technical documentation.
- [ ] Add `pt-BR` and `en-US` resources for every new UI string.
- [ ] Propagate `CancellationToken`.
- [ ] Preserve architectural boundaries.
- [ ] Avoid out-of-scope changes.

### Before completion

- [ ] Run `dotnet restore`.
- [ ] Build the available and relevant target frameworks.
- [ ] Run relevant automated tests.
- [ ] Review newly introduced warnings.
- [ ] Verify XML documentation.
- [ ] Verify that keys are synchronized across `.resx` files.
- [ ] Verify that no UI strings are hardcoded.
- [ ] Review the diff and check for unintended files.
- [ ] Update affected documentation.
- [ ] Report actual results and limitations.

## 13. Completion Report

At the end of each task or stage, provide a concise report containing:

1. **Status:** completed, partially completed, or blocked.
2. **Implementation:** summary of completed work.
3. **Files:** main files created or modified.
4. **Architecture:** services/interfaces, DI registrations, and relevant decisions.
5. **Localization:** `pt-BR` and `en-US` resources added or updated.
6. **Documentation:** XML documentation coverage and updated technical documentation.
7. **Validation:** commands executed and build/test results.
8. **Outstanding work:** known issues, limitations, and unimplemented items.
9. **Next step:** only the next step specified in the roadmap; do not execute it automatically.

**Do not report a task as complete if any mandatory requirement in this file has not been met.**
