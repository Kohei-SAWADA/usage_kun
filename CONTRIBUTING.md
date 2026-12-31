# Contributing

Thanks for taking a look at usage-kun.

## Development Setup

### macOS

- macOS 14 or newer
- Swift 6 or newer
- Xcode Command Line Tools

Build and check:

```sh
swift build
swift run UsageKunCoreCheck
```

Package an app bundle:

```sh
./Scripts/package_app.sh
```

### Windows

Use the .NET 10 SDK selected by `global.json`. The [Windows build guide](docs/windows.md#build-and-check) covers the solution build, Core and WPF checks, and packaging. Use synthetic data for tests and screenshots. Do not include personal logs or configuration in pull requests.

## Guidelines

- Keep the app local-first.
- Do not add telemetry.
- Do not log credentials.
- Leave credentials in the existing provider stores. Never copy tokens into settings.
- Keep provider-specific logic behind `UsageService` implementations.
- Keep UI copy compact; this is a menu bar meter, not a dashboard.
- Document provider assumptions in `docs/providers.md`.
- Document structural changes in `docs/architecture.md`.

## Pull Requests

Please include:

- what changed
- how it was tested
- any privacy or credential-handling impact

