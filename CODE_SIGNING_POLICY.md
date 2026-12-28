# Code Signing Policy — Ignite Pro

## Code Signing Attribution

Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

## Project Scope & Purpose

**Ignite Pro** is a free, open-source, native C# WPF (`.NET Framework 4.8`, x64) system optimization and hardware telemetry utility for Windows 10 and Windows 11. It operates strictly through documented Microsoft Windows APIs (`powrprof.dll`, `advapi32.dll`, `D3DKMT`, `EcoQoS`, `DISM`, `SFC`, `Windows Update Agent`) with **zero kernel drivers** and **reversible transactional journaling**.

- Official website: https://ignite-pro.pages.dev/
- License: [MIT License](LICENSE)

## Privacy Policy

- Ignite Pro runs **100% offline by default** and collects **zero telemetry, analytics, or personal data** (compliant with Brazil's LGPD — Law No. 13.709/2018).
- Network access only occurs on explicit user action or opt-in update checks against official GitHub Releases over HTTPS (TLS 1.2+) with mandatory SHA-256 checksum verification (`SHA256.txt`).
- All user preferences, game profiles, and rollback journals remain strictly local in `%LOCALAPPDATA%\IgnitePro7` and can be completely removed via the official uninstaller.

## Build Provenance & Signing Workflow

- **No local builds are ever signed.** Every signed binary (`IgnitePro.exe` and `IgnitePro-7.0-Preview3-Setup-x64.exe`) is compiled reproducibly (`<Deterministic>true</Deterministic>`, no PDB symbols) exclusively on official **GitHub-hosted Windows runners** (`windows-latest`) via [`.github/workflows/build-and-sign.yml`](.github/workflows/build-and-sign.yml).
- Every CI build executes the automated verification test suite (`tests/Checks.csproj`, 55/55 security, rollback, and integrity checks) before producing artifacts.
- Signing requests are submitted exclusively via the official `signpath/github-action-submit-signing-request` action and verified against GitHub Actions build provenance.
- Final signed binaries and their regenerated `SHA256.txt` are published directly to official GitHub Releases.

## Team Roles

- **Authors / Committers:** Repository maintainers with write access to the public GitHub repository.
- **Reviewers & Approvers:** Repository maintainers designated as SignPath approvers who inspect CI build logs and approve release signing requests prior to publication.
