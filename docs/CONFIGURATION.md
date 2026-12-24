# Configuration

Reelhouse reads settings from `appsettings.json`, environment variables (prefix `Reelhouse__`), and command-line arguments. Settings are validated at startup. If a value is invalid, the server stops and logs the reason.

## Reelhouse section

| Key | Default | Safe default? | Meaning |
|---|---|---|---|
| `Reelhouse:BindAddress` | `127.0.0.1` | Yes (loopback only) | IP address to listen on. Use `127.0.0.1` for this PC only, or your LAN IP to allow home devices. Must be an IP address. |
| `Reelhouse:Port` | `7420` | Yes | TCP port. Must be 1024 to 65535 and not one of 80, 443, 5000, 5001, 8080. |
| `Reelhouse:DataFolder` | empty (`%LOCALAPPDATA%\Reelhouse`) | Yes | Folder for the database. If set, it must be an absolute path and must not be a media folder. |

## Other keys

| Key | Default | Meaning |
|---|---|---|
| `AllowedHosts` | `localhost;127.0.0.1;[::1]` | Host names the server responds to. Add your PC's name or LAN IP when you open the server to the LAN. |
| `Logging:LogLevel:*` | `Information` (`Warning` for Microsoft.AspNetCore) | Log verbosity. |

## Examples

Use the default (loopback, port 7420):
    (no changes needed)

Allow other devices on the home network:
    Reelhouse__BindAddress=192.168.1.50
    AllowedHosts=localhost;127.0.0.1;[::1];192.168.1.50

Choose another port:
    Reelhouse__Port=7430

## Notes
- Do not commit real settings files or secrets. `appsettings.Local.json` and `secrets.json` are ignored by Git.
- There are no secrets in Milestone 1. TMDB keys (Milestone 4) will be stored in user secrets or protected local config.
- Changing the port or bind address requires a restart.
