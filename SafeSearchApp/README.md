# Safe Search App

A [Technitium DNS Server](https://technitium.com/dns/) app that enforces safe search for major search engines by rewriting DNS answers. Client groups (by IP, subnet, or local DoH/DoT endpoint) can have different policies.

## Features

- **Search engine support**: Google, Bing, YouTube, Yandex, DuckDuckGo, Ecosia, Pixabay
- **YouTube mobile**: Covers `m.youtube.com`, `youtubei.googleapis.com`, and related hosts (see [Technitium blog guidance](https://blog.technitium.com/))
- **Group policies**: Map clients to groups via `networkGroupMap` or `localEndPointGroupMap`
- **IPv4 and IPv6**: Safe-search sink addresses for both address families
- **Post-processing**: Runs after resolution; only affects matching A/AAAA queries

## Configuration

Edit `dnsApp.config`:

```json
{
  "enableSafeSearch": true,
  "safeSearchAnswerTtl": 30,
  "localEndPointGroupMap": {
    "127.0.0.1": "bypass"
  },
  "networkGroupMap": {
    "192.168.1.100": "kids",
    "0.0.0.0/0": "everyone"
  },
  "groups": [
    {
      "name": "everyone",
      "enableSafeSearch": true,
      "google": true,
      "bing": true,
      "youtube": true,
      "yandex": true,
      "duckduckgo": true,
      "ecosia": true,
      "pixabay": true
    },
    {
      "name": "kids",
      "enableSafeSearch": true,
      "google": true,
      "bing": true,
      "youtube": true,
      "yandex": true,
      "duckduckgo": true,
      "ecosia": true,
      "pixabay": true
    },
    {
      "name": "bypass",
      "enableSafeSearch": false,
      "google": false,
      "bing": false,
      "youtube": false,
      "yandex": false,
      "duckduckgo": false,
      "ecosia": false,
      "pixabay": false
    }
  ]
}
```

### Options

| Property | Description |
| --- | --- |
| `enableSafeSearch` | Master switch |
| `safeSearchAnswerTtl` | TTL for rewritten answers (seconds) |
| `localEndPointGroupMap` | Map DNS listener endpoints to group names |
| `networkGroupMap` | Map client IPs/subnets to groups (longest match wins) |
| `groups[].enableSafeSearch` | Enable safe search for this group |
| `groups[].google`, `.bing`, … | Per-engine toggles within the group |

## How it works

1. A DNS query is answered normally by the server.
2. If safe search is enabled for the client's group, the app checks whether the query name matches a supported search domain.
3. Matching A/AAAA answers are replaced with vendor safe-search addresses (same approach as router-level forced safe search).

## Installation

See the [repository README](../README.md) for building and installing. Pre-built zips can be installed from the Technitium **Apps** page.

## Notes

- Safe search enforcement is DNS-level; some apps may bypass DNS or use DoH elsewhere.
- The `bypass` group is useful for admin devices or testing.
- Group names in maps must match a `groups[].name` entry.

## License

GNU General Public License v3.0 — see [LICENSE](../LICENSE).
