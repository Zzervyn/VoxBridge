<p align="center">
  <img src="docs/voxbridge.svg" alt="VoxBridge · Discord · UDP · Happ" width="100%">
</p>

<p align="center"><strong>English</strong> &nbsp;·&nbsp; <a href="README.uk.md">Українська</a> &nbsp;·&nbsp; <a href="README.ru.md">Русский</a></p>

<p align="center"><strong>Set up Discord voice calls through Happ</strong><br>
Check UDP, diagnose connection issues and start Discord Stable, PTB or Canary.</p>

<p align="center">
  <a href="https://github.com/Zzervyn/VoxBridge/releases/latest/download/VoxBridge.exe"><img src="docs/download-en.svg" alt="Download VoxBridge.exe" width="305"></a>
</p>

<p align="center">
  Portable for Windows 10/11 x64 &nbsp;·&nbsp; <a href="https://github.com/Zzervyn/VoxBridge/releases/latest">Release notes</a> &nbsp;·&nbsp; <a href="https://github.com/Zzervyn/VoxBridge/releases/latest/download/SHA256SUMS.txt">SHA‑256</a>
</p>

Keep **Happ** connected during calls. VoxBridge can close as soon as Discord is ready.

<p align="center">
  <img src="docs/en-overview.png" alt="VoxBridge overview with a verified UDP route, local latency and sample session statistics" width="100%">
</p>

## Get started

1. Install a **64-bit Discord client** in its default folder. Connect Happ to a server that supports UDP and provides a local SOCKS5 proxy without a password.
2. Save [`VoxBridge.exe`](https://github.com/Zzervyn/VoxBridge/releases/latest/download/VoxBridge.exe) to a writable folder. Both proxy modules are included. Run it as a regular user with .NET Framework 4.8 or later.
3. Pick **Stable**, **PTB** or **Canary** on the Discord card. Choose **Overview only** to inspect your setup. For voice setup, end your call and choose **Set up and start**. VoxBridge may clear the client cache and restart Discord.

The EXE is unsigned. [Verify its SHA-256](docs/DEVELOPMENT.md#verify-a-download) before running it. **Upgrading from 1.3.0?** Keep a copy of the old EXE, close VoxBridge and replace the file manually.

| First launch | Startup settings |
| :---: | :---: |
| ![Choose the client and startup options](docs/en-welcome.png) | ![Startup recovery, cache and Discord modules](docs/en-settings.png) |

The globe changes the language. The sun and moon switch themes. VoxBridge remembers both choices. Select **Stay on overview** to cancel the eight-second countdown after startup.

## Diagnose a connection

| Working connection | Possible routing conflict |
| :---: | :---: |
| ![Successful DNS, TLS and UDP tests](docs/en-tests.png) | ![RouteShift detected alongside a failed TLS test](docs/en-route-conflict.png) |

Select **Overview → Test network**. If the Happ port is busy, VoxBridge can find and test a free port when it is safe to do so. If TLS fails while another proxy or VPN is active, Diagnostics offers a shortcut to the relevant Windows settings.

VoxBridge checks for [RouteShift](https://github.com/Zzervyn/RouteShift), other system proxies and active VPN adapters. They can coexist with Happ. VoxBridge leaves them running. The graph shows the local SOCKS5 response time. An open UDP socket alone cannot confirm a call.

## Choose a client and manage updates

| Discord clients | VoxBridge updates |
| :---: | :---: |
| ![Discord clients](docs/en-channels.png) | ![VoxBridge updates](docs/en-updates.png) |

Choose an installed client on the Discord card, in the wizard or in Settings. Each channel has separate startup preferences, cache and backups. Only the selected channel is restarted. Happ is shared. Reopen VoxBridge after a client update.

In **Settings → VoxBridge updates**, check GitHub manually or leave the daily startup check on. Automatic installation is optional. The EXE is unsigned. VoxBridge checks its version and SHA-256 against the GitHub release and `SHA256SUMS.txt`, then tests startup. The next launch uses the new version. **Roll back** restores the previous EXE saved by the built-in updater and disables automatic installation.

## Troubleshooting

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

## Remove the proxy or uninstall

**Settings → Undo last change** restores the last file set for the selected Discord version. To uninstall, choose **Disable proxy** in each configured client. Then close VoxBridge and delete the EXE.

Settings and backups live in `%LOCALAPPDATA%\VoxBridge`. If needed, restore the previous port in Happ using `happ-port.backup`. Happ’s own system proxy or TUN can remain active.

[Build and tests](docs/DEVELOPMENT.md) · [Changelog](CHANGELOG.md) · [Third-party sources](docs/DEVELOPMENT.md#licensing-and-dependency-provenance) · [GNU GPL v3](LICENSE)

VoxBridge is independent of Discord, Happ and Runet Freedom.
