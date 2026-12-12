# Privacy and data handling

## Network connections

**Open Twitch developer console** opens the fixed [Twitch application page](https://dev.twitch.tv/console/apps) in the default browser only when clicked. The link includes no credentials or library data. **Connect and save** tests Twitch and IGDB access with the entered app credentials. It saves the pair only after verification. Opening the workspace or selecting a batch does not start an online scan.

When you request a connection check or game lookup, the plugin uses these services.

- `https://id.twitch.tv` — OAuth access token request using the user's Client ID/Secret.
- `https://api.igdb.com` — IGDB lookup requests based on Playnite titles, platform and selected IGDB identities. Windows games from Playnite's official Steam integration can also be checked using their public Steam product ID, even if a title looks unique. This lookup supplies no Steam account ID or credentials.
- `https://images.igdb.com` — optional IGDB cover/icon/screenshot retrieval.

The service providers can receive IP/network information and game lookup terms; refer to Twitch/IGDB privacy terms for their processing. No independent analytics or telemetry endpoint is intended.

## Local data

Credentials are stored in extension-owned local user data encrypted using Windows CurrentUser DPAPI; in-memory access tokens are transient. The plugin maintains local catalog scan cache, confirmations, exclusions, operation journals and optional diagnostic exports. Exported CSVs can reveal the user's owned games and gaming preferences; inspect and redact them before sharing publicly.

## Files and game state

Catalog lookup and review-first scanning leave the game library untouched until you approve an import. Scan and apply requires approval of the named games and acknowledgement of a restorable backup of both the Playnite library and the extension data. It can then fill verified missing metadata and download available artwork for that scope. ROM contents and launch paths stay outside these write operations. Local staging and undo files record the changes for recovery.

## Removal

Uninstalling the extension does not guarantee deletion of its per-plugin data or undo history. Review Playnite's extension user-data directories before removing any data, and keep a backup until recovery is no longer needed.
