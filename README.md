# VoxBridge

[Українська](README.uk.md) · [Русский](README.ru.md) · [Download for Windows x64](https://github.com/Zzervyn/VoxBridge/releases/latest)

VoxBridge sets up Discord voice through an existing Happ connection on Windows 10 and 11. It checks the selected route, installs the bundled voice proxy if needed and helps recover stalled Discord launches. Open it when needed. Closing VoxBridge stops its checks and leaves Happ and Discord running.

![VoxBridge dashboard in the light theme, showing a simulated connection](docs/light.png)

## First launch

1. Install Discord Stable x64 in its standard user folder and set up a server in Happ for Windows. The local SOCKS5 listener must accept connections without a password and support UDP. Windows needs .NET Framework 4.8 or later.
2. Download `VoxBridge.exe` from the [release](https://github.com/Zzervyn/VoxBridge/releases/latest). The executable is unsigned. Check its SHA-256 against the release file `SHA256SUMS.txt` before running it as a regular user.
3. Choose English, Українська or Русский from the globe menu. The sun and moon button switches themes. Both controls work in the wizard and save your choices independently. The initial language follows Windows, falling back to English. The default theme is dark.
4. Choose **Overview only** to inspect status. End any call before choosing **Set up and start**. Setup may restart Discord. If Happ needs a profile selection or authorization, complete it in Happ.
5. Keep Happ connected. By default VoxBridge closes eight seconds after successful startup. Choose **Stay on overview** to keep it open. Reopen the EXE after Discord updates or to run diagnostics.

There is no Windows startup entry or background service. Use `VoxBridge.exe --monitor` to skip automatic startup for a single launch. Settings can disable automatic Discord launch, recovery or the eight-second countdown.

## Diagnostics

- **Overview** shows module status, local SOCKS5 response time, successful checks, TCP connections to Happ and open IPv4 UDP sockets. The latency graph measures the local proxy handshake. An open socket does not prove a call is in progress.
- **Diagnostics** checks Windows DNS, TLS to discord.com and a UDP round trip through Happ using Cloudflare STUN on port 3478, with Google STUN on port 19302 as fallback. A successful response verifies this route at test time. Individual voice servers and routing rules can behave differently.
- If TLS works and both UDP probes time out, choose **Switch server in Happ**, select another server there and reconnect. Keep VoxBridge open for a retest. Use **Retry** if the change is not detected. A timeout alone cannot establish that the server lacks UDP support.
- **Copy report** puts results and recent events on your clipboard. Review the report before sharing. VoxBridge does not upload it. Launch recovery can also check updates.discord.com.
- If Discord stalls, recovery checks the main window and update progress. It can retry twice. Active installation, unknown processes and signs of an ongoing call limit automatic restarts. A manual restart will interrupt a call.

## Changes and rollback

The two third-party modules from [discord-voice-proxy v0.2.1](https://github.com/runetfreedom/discord-voice-proxy/releases/tag/v0.2.1) are included. No separate proxy installer is needed. The modules run inside Discord and can affect both TCP and UDP traffic. Upstream behavior may allow direct UDP traffic if the proxy fails. Do not rely on VoxBridge to prevent direct connections.

- Setup checks the existing files and saves a per-version backup before changing `DWrite.dll`, `force-proxy.dll` and `proxy.txt`. Unrecognized files block automatic replacement.
- When a port conflict is detected, VoxBridge can change the local SOCKS5 port in a recognized idle Happ 4.8 configuration. It preserves subscriptions, server selection, authentication, TUN and system proxy settings. Other configurations may need manual correction.
- File changes, removal and recovery can clear selected Discord caches and restart Discord. Sign-in data and settings are excluded. Locked files and redirected directories may be skipped. Cleared caches are outside the backup.
- **Settings → Undo last change** restores the last file set for the active Discord version. **Disable proxy** removes recognized proxy files and disables automatic startup. Use it before deleting the executable. Happ's own system proxy or TUN can remain active.
- Preferences and current-user protected Discord backups live in `%LOCALAPPDATA%\VoxBridge`. If a port changed, `happ-port.backup` records the previous value. Undo covers the Discord files. Restore a previous Happ port in Happ itself if needed.

<details>
<summary>Dark theme and language menu</summary>

![Dark theme with the language menu open on sample data](docs/dark.png)

</details>

## Build and test

On x64 Windows with .NET Framework 4.8 and PowerShell, run these from the project directory.

```powershell
.\build.ps1
.\verify.ps1
```

The build produces `bin\VoxBridge.exe` using the Framework compiler and WPF assemblies installed with Windows. Building requires no network downloads. The verification script compiles a separate test executable, checks embedded resources, exercises simulated user flows and renders each language in both themes and two sizes. Its client and network fixtures run locally. Screenshots use sample data.

[Developer notes and third-party sources](docs/DEVELOPMENT.md) · [Changelog](CHANGELOG.md) · [GNU GPL v3](LICENSE)

VoxBridge is an independent project. Discord, Happ and Runet Freedom are separate projects.
