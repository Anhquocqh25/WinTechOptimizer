# Changelog

All notable changes to **WinTech Optimizer** are documented in this file.

## [v2.2.0] - Production Hardening & Reliability Release

### R1 — Safety Confirmation, Exit Code Verification & Long-Running Task Monitoring
- Fixed Auto-Setup cancellation so cancelling at configuration or high-impact confirmation immediately halts all tweaks, backups, DNS/Appx actions, and cleanup without showing a false completion dialog.
- Added unified `OperationResult` exit code checks (`0`, `3010`/`1641` -> `RebootRequired`, non-zero -> `Failed`) and post-action state verification across tweaks, Disk Cleanup, Services, Scheduled Tasks, AppX, Drivers, and Installers.
- Removed forced timeout kills on heavy commands (`DISM /ResetBase`, `DISM /RestoreHealth`, `SFC /scannow`, `CompactOS`, `Windows.old` removal, `pnputil`, and software installers) and added live `"Đang chạy lâu..."` heartbeat progress reporting.

### R2 — Unified 5-Domain Pre-Change Backup & Exact Undo
- Added automatic pre-change backup snapshots for both batch apply and single-tweak toggle switches.
- Captured exact before-state across all 5 domains: Registry values, Windows Services, Scheduled Tasks, per-adapter DNS settings, and Power configuration (`powercfg` / hibernation / `bcdedit`).
- Replaced destructive `DeleteRegKeyTree` reverts on shared policy branches (`WindowsUpdate\AU`, `Siuf\Rules`, etc.) with exact per-value restore and safe empty-key cleanup.
- Added `"Restore Original DNS"` rollback for DNS changes.

### R3 — Dynamic OS Drive, Cleanup Opt-In/Preview, Real Defender Status & Compatibility Checks
- Removed hardcoded `C:` / `C:\Windows` assumptions; dynamically detects active Windows drive and multi-boot installations across Disk Cleanup, Restore Points, Dashboard, and Unattend workflows.
- Defaulted `Windows.old` and `DISM /ResetBase` to unchecked (`IsSelected = false`) with pre-execution `CleanupScopePreview` and explicit opt-in confirmation.
- Replaced naive `DisableAntiSpyware` registry-only Defender detection with runtime service, `Get-MpComputerStatus`, and Tamper Protection verification.
- Added hardware/OS compatibility checks before applying HAGS, MPO, Win11 Classic Context Menu, NVIDIA Telemetry, Cortana/Copilot, and Tamper-protected Defender policies.

### R4 — Scoped DNS/Appx, Startup 32/64 & Rename, Presets/Badges & Unattend Account Creator
- Added per-adapter DNS selection (avoiding accidental mutation of VPN/virtual adapters) and scoped AppX removal (`CurrentUserOnly` vs `AllUsersAndProvisioned`) with PowerShell single-quote escaping.
- Fixed Startup folder disable/re-enable path updates and isolated 32-bit vs 64-bit `StartupApproved` registry views (`Run` vs `Run32`).
- Toned down `OfficeSafe` preset, added saveable/editable custom presets, and added visual badges for Sync, Search, and actively running software.
- Added `LocalPassword` (`PasswordBox`), `AllowEmptyPassword` opt-in, independent `EnableAutoLogon`, and independent `DisableBitLockerAutoEncrypt` validation to the Unattend generator.

### R5 — Per-Installer Manifest Switches & Synchronized Version/Changelog
- Updated `apps_manifest.json` lookup (case-insensitive relative path & filename, string or `{ "silentArgs", "interactive" }` object form) with proper `WorkingDirectory` and interactive UI fallback for unknown `.exe` installers (never guessing `/S`).
- Synchronized version metadata (`2.2.0` / `2.2.0.0`) across `.csproj`, `app.manifest`, assembly attributes, `README.md`, and embedded `CHANGELOG.md` viewer.

---

## [v2.1.0] - Hardware Diagnostics & Extended Tweaks
- Added hardware diagnostics scan (missing/error devices, driver issues) and expanded Windows 11/Gaming tweaks.
- Added Fluent Light & Dark theme toggle and bilingual Vietnamese/English UI (`Loc`).
- Added Scheduled Tasks & Services management panels.

## [v2.0.0] - Portable Technician Suite
- Added Hybrid Installer (`Apps/` offline USB folder + `winget` online catalog + `Drivers/Network` offline INF loader).
- Added Deep Disk Cleanup (`Windows.old`, `DISM /ResetBase`, `CompactOS`), Startup Manager, AppX Debloater, and `autounattend.xml` generator.
- Added CLI `--apply profile.json` unattended automation mode.

## [v1.0.0] - Initial Release
- Core Windows 10/11 registry tweak catalog, preset profiles (`OfficeSafe`, `GamingPerformance`, `MaximumLite`), basic `.reg` backup, and quick technician tools.
