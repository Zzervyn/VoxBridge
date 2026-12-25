# Development and verification

[Overview](../README.md) · [Українська](../README.uk.md) · [Русский](../README.ru.md)

VoxBridge targets Windows 10 and 11 x64 with .NET Framework 4.8. The build uses the Framework64 C# 5 compiler, WPF, PowerShell and embedded resources. No NuGet restore is needed. Use a standard Windows user session. All commands below run from the project root.

## Verify a download

Open PowerShell in the folder containing `VoxBridge.exe`. Run this command before opening the EXE.

```powershell
Get-FileHash -LiteralPath .\VoxBridge.exe -Algorithm SHA256
```

Compare all 64 characters in the **Hash** column with the **VoxBridge.exe** line in `SHA256SUMS.txt` from the [same release](https://github.com/Zzervyn/VoxBridge/releases). Uppercase and lowercase are equivalent. If the values differ, discard the download and check that you selected the matching version and file. Each ZIP has its own checksum. The executable is unsigned.

## Development

```powershell
.\build.ps1
.\build.ps1 -Test
.\bin\Checks.exe --package
.\bin\Checks.exe --flows --lang=uk
.\bin\Checks.exe --interruptions --lang=en
.\bin\Checks.exe --render --lang=en --small --light
.\verify.ps1
```

- `build.ps1` creates the standalone executable. `-Test` builds the separate checks executable. `-Core` builds the non-WPF checks. `icon.ps1` regenerates the icon.
- `verify.ps1` builds from source, checks translation keys, loads the release EXE without starting a session, exercises simulated user flows and renders the entire UI matrix. Each WPF suite runs in a fresh process. Temporary test data lives under the build directory.
- The interruption suite passes simulated filesystem failures, interrupted restarts, user cancellations, concurrent edits and route changes through the same controller used by the desktop UI. The release executable is loaded separately to check its embedded resources and version.
- The flow suite replaces client integration with fixtures. The core suite exercises real backup and recovery in temporary folders and runs a loopback SOCKS5 server. The renderer writes sample images under `bin/previews`. There is no need to have Discord or Happ installed for these tests.
- Optional `bin\Checks.exe --live --net` reads the installed clients, checks signatures and contacts the configured DNS resolver, Discord and public STUN services. Inspect the printed results. A successful process exit by itself cannot establish UDP availability. This command is excluded from CI.
- To prepare files from a clean Git checkout, run `.\release.ps1`. The output is stored in `dist`. The script performs verification and packages the exact Git revision. EXEs are unsigned. The SHA-256 list belongs to that build. The Framework compiler can emit different bytes when recompiled.

## Structure

`Channels.cs` defines the three supported Discord installations. The current channel accompanies each snapshot. Its executable name, installation directory, AppData profile, backup key and startup preferences stay together through restarts. The original Stable preference and backup names are preserved.

`Diagnosis.cs` uses local listener ownership, active network adapters and Windows proxy settings. A proxy or VPN on a working route is informational. A change to the route invalidates old results. The copied report omits proxy destinations, adapter names and paths.

`Updates.cs` reads the latest stable release from `Zzervyn/VoxBridge`. A release must have a canonical `vX.Y.Z` tag, a matching AMD64 assembly version and both `VoxBridge.exe` and `SHA256SUMS.txt` as assets with SHA-256 digests. Both hashes come from the same GitHub release. The security of the publishing account and the local installation remains important. The EXE has no Authenticode signature.

The updater stages a file alongside the running executable, saves a DPAPI-protected rollback copy bound to the installation path and new file hash, then uses `File.Replace`. A future release must support `--verify-update` before single-instance activation. This option constructs the real UI without showing a window, modifying profiles or checking the network. A failed probe triggers restoration of the previous image. Manual rollback disables automatic installation.

The offline package test uses a disposable previous EXE and the real build. It covers replacement, a blocked file, startup probe failure, rollback and tampered backup data. Run `bin\Checks.exe --github` separately to download and validate the published release in memory without installing it.

`Source/Main.xaml` defines the UI. `Source/Theme.cs` and `Source/Artwork.cs` handle controls, the graphic and the plot. The UTF-8 files in `Languages` use one key per line, with `\s` for significant spaces and `\n` for line breaks. Keep keys identical across all three catalogs. Deferred messages use `L.Key` and are resolved at presentation time. Do not copy native exception text, profile names or absolute paths into reports.

`Actions.cs`, `Resume.cs`, `Preflight.cs`, `Recovery.cs` and `Health.cs` coordinate setup and startup checks. `Setup.cs` validates module hashes and saves the previous file set with Windows DPAPI for the current user. An interrupted write leaves a pending backup for recovery. `Cache.cs` restricts cleanup to known cache directories. The application stores its own configuration under `%LOCALAPPDATA%\VoxBridge`.

`Happ.cs` can change only the existing user's local SOCKS5 port setting at `HKCU\Software\Happ\OrganizationDefaults\Preferences\allowConnectionFromLAN\Socks5Port`. The signed client's version, activity, local port ownership and other conditions gate changes. Rollback checks for intervening edits. String port values are used for diagnostics only. Automatic port correction requires the known 4.8 registry format.

`Network.cs` uses Windows IP Helper for local counts. External tests use DNS resolution, TLS over SOCKS5 and STUN over the SOCKS5 UDP relay. The application checks replies against the request. A route change invalidates previous results. Failed DNS, relay errors and two unanswered STUN requests have different diagnoses.

## Licensing and dependency provenance

VoxBridge is distributed under [GNU GPL version 3](../LICENSE). The following unmodified modules are embedded. `build.ps1` and `Source/Setup.cs` pin their SHA-256 hashes. The corresponding archives include the original source trees, project files and license notices.

| Component | Origin | Source |
| --- | --- | --- |
| DWrite.dll | Runet Freedom [discord-voice-proxy v0.2.1](https://github.com/runetfreedom/discord-voice-proxy/releases/tag/v0.2.1), revision `ce16932a12dc7d1cf08bec226e52f5d9d0bcca9c` | [Archive](../Legal/discord-voice-proxy-v0.2.1.zip) |
| force-proxy.dll | Bundled with the same release, matching [force-proxy v0.2.0](https://github.com/runetfreedom/force-proxy/releases/tag/v0.2.0), revision `17ecb60718f87cb32960ec3097255524edc323a0` | [Archive](../Legal/force-proxy-v0.2.0.zip) |
| Microsoft Detours | [Microsoft Detours](https://github.com/microsoft/Detours) | [MIT notice](../Legal/Detours-LICENSE.md) |

Keep the source archive, license and notices available with any build you share. Keep real client data, user settings, signatures, credentials and logs out of the repository.
