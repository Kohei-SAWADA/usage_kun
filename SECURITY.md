# Security Policy

## Reporting a vulnerability

Please use a private GitHub security advisory if available. Otherwise open an issue with a minimal description. Include the platform, app version and affected source. Keep credentials, raw logs, CLI output and private account details out of public reports.

Examples include unauthorized source access, credential leakage, sending tokens to the wrong endpoint, unexpected cookie access, or running an unverified executable.

## Supported versions

Security fixes generally target the `main` branch. For Windows, use the latest release to receive updates to the bundled .NET runtime.

## Security principles

- Keep provider credentials separate. Never log or persist credentials, read browser cookies, or use a Claude or Codex token outside its provider's usage endpoint.
- On Windows, require saved **Start sync** approval and check source selection and provider visibility. Preselected boxes alone cannot authorize access. Existing approvals can carry over during upgrades.
- On Windows v0.4.10, run only the supported Antigravity CLI at its expected path after verifying its pinned SHA-512 digest. Launch without a shell, limit output and execution time, and suppress raw output. A different CLI build must fail closed. Do not bypass the check by searching `PATH`.
- On macOS, respect Keychain denial and keep the Antigravity server's temporary CSRF credential in memory. Send it only to the verified local server.

See [Privacy](PRIVACY.md) for the data each source can access and the separate responsibilities of the Antigravity CLI.
