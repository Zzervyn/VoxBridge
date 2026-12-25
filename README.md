<p align="center">
  <img src="docs/voxbridge.svg" alt="VoxBridge · Discord · UDP · Happ" width="100%">
</p>

<p align="center"><strong>English</strong> &nbsp;·&nbsp; <a href="README.uk.md">Українська</a> &nbsp;·&nbsp; <a href="README.ru.md">Русский</a></p>

<p align="center"><strong>Discord voice calls via Happ</strong><br>
VoxBridge tests UDP, installs the voice proxy and retries stalled launches.</p>

<p align="center">
  <a href="https://github.com/Zzervyn/VoxBridge/releases/latest/download/VoxBridge.exe"><img src="docs/download-en.svg" alt="Download VoxBridge.exe" width="305"></a>
</p>

<p align="center">
  Windows 10/11 · <a href="https://github.com/Zzervyn/VoxBridge/releases/latest">Release</a> · <a href="https://github.com/Zzervyn/VoxBridge/releases/latest/download/SHA256SUMS.txt">SHA‑256</a>
</p>

Keep **Happ** connected during calls. By default, VoxBridge closes once Discord is ready.

<p align="center">
  <img src="docs/en-overview.png" alt="VoxBridge overview with a verified UDP route, local latency and sample session statistics" width="100%">
</p>

## Get started

1. On **Windows x64** with .NET Framework 4.8 or later, install **Discord Stable x64** in its default user folder. Connect Happ to a server that supports UDP. Its local SOCKS5 proxy must accept connections without a password.
2. Save [`VoxBridge.exe`](https://github.com/Zzervyn/VoxBridge/releases/latest/download/VoxBridge.exe). The portable EXE includes both proxy modules. It is unsigned, so [check its SHA-256](docs/DEVELOPMENT.md#verify-a-download) before running it as a regular user.
3. Choose **Overview only** to inspect your connection. To set up voice, end your call and choose **Set up and start**. VoxBridge may clear caches and restart Discord. Complete any sign-in or server selection in Happ.
4. Choose **Stay on overview** to cancel the eight-second countdown after startup. Reopen VoxBridge after a Discord update or whenever you want to test the connection.

The globe switches languages and the sun or moon switches between dark and [light themes](docs/light.png). Both choices are saved. The first launch uses the dark theme and your Windows language, with English as the fallback.

## Diagnostics and startup

| Network tests | Startup settings |
| :---: | :---: |
| ![Diagnostics showing successful DNS, TLS and UDP tests](docs/en-tests.png) | ![Settings for startup, recovery and proxy removal](docs/en-settings.png) |

Select **Test network** on the overview. The graph shows the local SOCKS5 response time. The session counters include successful checks, TCP connections to Happ and open IPv4 UDP sockets. An open socket alone cannot confirm a call.

| Issue | What to do |
| --- | --- |
| UDP timeout | If TLS works, choose **Switch server in Happ** and connect to a different server. Use **Retry** if the test does not restart automatically. |
| Happ goes offline | During a restart, leave VoxBridge open for up to **90 seconds** for a fresh UDP test. Use **Cancel startup** to stop waiting. |
| Discord stalls | Enable **Fix startup issues** in Settings. VoxBridge checks update progress and can retry twice. |
| Removal or undo fails | Check the event log. If recovery is incomplete, use **Settings → Undo last change** before starting Discord. |

<details>
<summary>When VoxBridge will reopen Discord</summary>

After a disconnect, VoxBridge waits for two stable checks before testing UDP again. Opening Discord yourself, changing its files or switching versions cancels the pending launch. An active installation, unknown processes or signs of a call can prevent an automatic restart.

If removal or rollback fails, VoxBridge tries to restore the previous launch setting. It checks the files and any required proxy connection before reopening a client it closed. Closing VoxBridge ends the wait.

</details>

<details>
<summary>What the tests measure and how to share a report</summary>

**Diagnostics** checks Windows DNS, TLS to `discord.com` and a UDP round trip through Happ using Cloudflare STUN on port 3478, with Google STUN on port 19302 as fallback. A successful response verifies the tested route at that moment. Network filters and routing rules can also cause timeouts. Individual voice servers may behave differently. Startup recovery may also check `updates.discord.com`.

**Copy report** puts results and recent events on your clipboard. Review the report before sharing. VoxBridge does not upload it. Screenshots here use sample data.

</details>

## Changes and rollback

The bundled [discord-voice-proxy v0.2.1](https://github.com/runetfreedom/discord-voice-proxy/releases/tag/v0.2.1) modules run inside Discord and can affect TCP and UDP. **If the proxy fails, UDP traffic may go directly to the destination.**

- **Discord files.** VoxBridge backs up `DWrite.dll`, `force-proxy.dll` and `proxy.txt` for the active version before replacing them. Unrecognized files block automatic replacement. Setup, removal and recovery may restart Discord and interrupt calls.
- **Cache.** Cleanup skips sign-in data and settings. Locked files and redirected folders may be skipped. Cleared caches are outside the backup.
- **Happ.** A port conflict can trigger a local SOCKS5 port change in a supported, idle Happ 4.8 configuration. Subscriptions, server selection, authentication, TUN and system proxy settings stay intact. Other configurations may require a manual fix.
- **Startup.** VoxBridge runs on demand, without a Windows startup entry or background service. Use `VoxBridge.exe --monitor` to skip automatic startup once. Settings control launch, recovery and automatic closing separately.

## Update or remove

Close VoxBridge and replace the EXE to update. Keep the previous EXE for rollback. Preferences and user-protected backups are in `%LOCALAPPDATA%\VoxBridge`.

**Settings → Undo last change** restores the last file set for the active Discord version. To uninstall, choose **Disable proxy** to remove recognized modules and disable automatic launch, then close VoxBridge and delete the EXE. Restore a previous Happ port in Happ using the value in `happ-port.backup`. Happ's own system proxy or TUN can remain active.

[Build and tests](docs/DEVELOPMENT.md) · [Changelog](CHANGELOG.md) · [Third-party sources](docs/DEVELOPMENT.md#licensing-and-dependency-provenance) · [GNU GPL v3](LICENSE)

VoxBridge is independent of Discord, Happ and Runet Freedom.
