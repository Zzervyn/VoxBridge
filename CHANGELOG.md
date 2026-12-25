# Changelog

## 1.3.0

- If disabling or undoing the proxy fails, VoxBridge restores the previous startup preference and tries to reopen a previously running Discord after checking its files and connection. An incomplete rollback, changed files or an active update prevents automatic reopening.
- If the Happ route changes during a restart, the open window waits up to 90 seconds for a stable route and performs a fresh UDP check. Cancel the wait at any time. A client reopened manually is left alone.
- Recognize quoted Discord update slots with comments and Windows App Paths registrations for Happ, including paths containing spaces, commas and Unicode. Text port values are read for diagnostics only. Automatic port changes remain limited to the supported Happ 4.8 settings format.
- Avoid automatic restarts during a detected Discord update check or while multiple versions overlap. Additional tests cover interrupted operations and reconnection.

## 1.2.0

- English and Ukrainian join Russian in a language menu available from first launch.
- A light theme joins the original dark theme. The chart, status indicators and confirmation dialogs follow the selected theme.
- Language and appearance settings persist independently. Changing them preserves the active session, previous events and test results.
- Discord update checks recognize Ukrainian window titles as well as Russian and English titles.
- Localized file errors keep native filesystem messages out of reports.
- Windows checks cover the release executable, user flows, three languages, two themes and two window sizes.

## 1.1

- Happ discovery, UDP diagnostics, optional port correction, voice proxy setup, session statistics, startup recovery and rollback.
