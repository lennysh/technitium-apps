# Blocked Services App

A Technitium DNS Server app that blocks domain names based on AdGuardHome blocked services. This app downloads service definitions from the [AdGuard Hostlists Registry](https://adguardteam.github.io/HostlistsRegistry/assets/services.json) and allows you to enable/disable individual services for blocking.

## Features

- **Service-based blocking**: Block entire services (like YouTube, Facebook, TikTok) with a single toggle
- **Group support**: Create different blocking configurations for different clients based on IP address, subnet, or local endpoint
- **Automatic updates**: Automatically downloads and updates service definitions from AdGuard's Hostlists Registry
- **Selective blocking**: Enable or disable individual services per group
- **Subdomain support**: Blocks domains and all their subdomains (e.g., blocking `youtube.com` also blocks `www.youtube.com`, `m.youtube.com`, etc.)
- **Flexible blocking**: Choose between NXDOMAIN responses or custom blocking IP addresses per group
- **Blocking reports**: TXT record queries and EDNS extended error support for debugging

## Configuration

Edit the `dnsApp.config` file to configure the app:

```json
{
  "enableBlocking": true,
  "blockingAnswerTtl": 30,
  "servicesJsonUrl": "https://adguardteam.github.io/HostlistsRegistry/assets/services.json",
  "updateIntervalHours": 24,
  "updateIntervalMinutes": 0,
  "localEndPointGroupMap": {
    "127.0.0.1": "bypass",
    "192.168.10.2:53": "bypass",
    "user1.dot.example.com": "kids",
    "user2.doh.example.com:443": "bypass"
  },
  "networkGroupMap": {
    "192.168.10.20": "kids",
    "0.0.0.0/0": "everyone",
    "[::]/0": "everyone"
  },
  "groups": [
    {
      "name": "everyone",
      "enableBlocking": true,
      "allowTxtBlockingReport": true,
      "blockAsNxDomain": false,
      "blockingAddresses": [
        "0.0.0.0",
        "::"
      ],
      "enabledServices": [
        "4chan",
        "9gag"
      ]
    },
    {
      "name": "kids",
      "enableBlocking": true,
      "allowTxtBlockingReport": true,
      "blockAsNxDomain": false,
      "blockingAddresses": [
        "0.0.0.0",
        "::"
      ],
      "enabledServices": [
        "4chan",
        "9gag",
        "tiktok",
        "facebook",
        "instagram",
        "twitter",
        "snapchat",
        "discord",
        "reddit",
        "twitch",
        "youtube",
        "netflix",
        "pornhub",
        "xvideos"
      ]
    },
    {
      "name": "bypass",
      "enableBlocking": false,
      "allowTxtBlockingReport": false,
      "blockAsNxDomain": false,
      "blockingAddresses": [
        "0.0.0.0",
        "::"
      ],
      "enabledServices": []
    }
  ]
}
```

### Global Configuration Options

- **enableBlocking**: Enable or disable blocking globally (default: `true`)
- **blockingAnswerTtl**: TTL value for blocked responses in seconds (default: `30`)
- **servicesJsonUrl**: URL to download services.json from (default: AdGuard Hostlists Registry)
- **updateIntervalHours**: Hours between automatic updates (default: `24`)
- **updateIntervalMinutes**: Additional minutes for update interval (default: `0`)

### Group Mapping

The app uses two types of mappings to assign clients to groups:

#### localEndPointGroupMap

Maps local endpoints (where the DNS server receives requests) to group names. Useful for DoH/DoT configurations:

- `"127.0.0.1": "bypass"` - Requests to localhost use the "bypass" group
- `"192.168.10.2:53": "bypass"` - Requests to specific IP:port use "bypass" group
- `"user1.dot.example.com": "kids"` - DoT requests to this domain use "kids" group
- `"user2.doh.example.com:443": "bypass"` - DoH requests to this domain:port use "bypass" group

#### networkGroupMap

Maps client IP addresses or subnets to group names. The most specific match wins:

- `"192.168.10.20": "kids"` - Specific IP gets "kids" group
- `"192.168.10.0/24": "everyone"` - Subnet gets "everyone" group
- `"0.0.0.0/0": "everyone"` - All IPv4 clients default to "everyone"
- `"[::]/0": "everyone"` - All IPv6 clients default to "everyone"

### Group Configuration Options

Each group in the `groups` array has the following options:

- **name**: Unique group identifier (required)
- **enableBlocking**: Enable or disable blocking for this group (default: `true`)
- **allowTxtBlockingReport**: Return blocking info in TXT queries and EDNS extended error (default: `true`)
- **blockAsNxDomain**: If `true`, return NXDOMAIN responses instead of blocking IPs (default: `false`)
- **blockingAddresses**: List of IP addresses to return for blocked domains (default: `["0.0.0.0", "::"]`)
- **enabledServices**: Array of service IDs to block for this group

## Available Services

The app supports all services from the AdGuard Hostlists Registry. Some popular service IDs include:

- **Social Networks**: `facebook`, `twitter`, `instagram`, `tiktok`, `linkedin`, `reddit`, `pinterest`, `snapchat`, `4chan`, `9gag`
- **Streaming**: `youtube`, `netflix`, `hulu`, `disneyplus`, `spotify`, `twitch`, `vimeo`
- **Gaming**: `steam`, `epicgames`, `xbox`, `playstation`, `nintendo`
- **Messaging**: `whatsapp`, `telegram`, `discord`, `slack`, `skype`
- **Shopping**: `amazon`, `ebay`, `etsy`, `aliexpress`
- **Adult Content**: `pornhub`, `xvideos`, and other adult sites
- **And many more...**

To see all available services, check the [AdGuard Hostlists Registry](https://adguardteam.github.io/HostlistsRegistry/assets/services.json) or look at the downloaded `services.json` file in the app folder after the first run.

## Use Cases

### Parental Controls

Create a "kids" group with strict blocking for social media, streaming, and adult content:

```json
{
  "name": "kids",
  "enableBlocking": true,
  "enabledServices": ["tiktok", "facebook", "instagram", "youtube", "pornhub", "xvideos"]
}
```

Map children's devices to this group by IP:

```json
"networkGroupMap": {
  "192.168.1.100": "kids",
  "192.168.1.101": "kids"
}
```

### Work Productivity

Create a "work" group that blocks social media during work hours:

```json
{
  "name": "work",
  "enableBlocking": true,
  "enabledServices": ["facebook", "twitter", "instagram", "tiktok", "reddit"]
}
```

### Guest Network

Create a "guest" group with minimal blocking:

```json
{
  "name": "guest",
  "enableBlocking": true,
  "enabledServices": ["pornhub", "xvideos"]
}
```

## How It Works

1. **Initialization**: On first run, the app downloads `services.json` from the AdGuard Hostlists Registry
2. **Group Loading**: The app parses group configurations and builds per-group blocked domain lists
3. **Client Matching**: When a DNS query arrives, the app determines which group the client belongs to
4. **Domain Matching**: The app checks if the domain matches any enabled service's rules for that group
5. **Blocking Response**: If a match is found, the app returns either:
   - An NXDOMAIN response (if `blockAsNxDomain` is `true`)
   - A response with the configured blocking IP addresses (if `blockAsNxDomain` is `false`)
6. **Auto-Updates**: The app periodically checks for updates to the services.json file

## Rule Format

The app supports AdGuardHome rule formats:
- `||domain.com^` - Blocks `domain.com` and all subdomains
- `||domain.com` - Blocks `domain.com` and all subdomains
- `/regex/` - Regex pattern matching (if supported)

## Installation

See the [repository README](../README.md) for building from source or installing pre-built zips. After install, configure `dnsApp.config` from the Technitium **Apps** page.

## Debugging

### TXT Record Queries

When `allowTxtBlockingReport` is enabled, you can query a blocked domain with TXT type to get blocking information:

```bash
dig TXT youtube.com @your-dns-server
```

This returns information about which group blocked the domain and why.

### EDNS Extended Error

For clients that support EDNS, the blocking report is also included in the extended error response.

## Notes

- The app works independently of the DNS server's built-in blocking feature
- Service definitions are cached locally in the app folder as `services.json`
- The app automatically handles subdomain blocking
- Updates are checked periodically based on the configured interval
- If the download fails, the app will use the previously downloaded services.json file
- Group matching prioritizes `localEndPointGroupMap` over `networkGroupMap`
- Network matching uses longest prefix match (most specific subnet wins)

## Troubleshooting

- **Services not blocking**: Check that the service ID is correct and in the group's `enabledServices` array
- **Wrong group applied**: Verify the client IP and check `networkGroupMap` for the most specific match
- **Updates not working**: Verify the `servicesJsonUrl` is accessible and check the DNS server logs
- **Too many false positives**: Review the service rules in `services.json` to see which domains are being blocked

## License

GNU General Public License v3.0 — see [LICENSE](../LICENSE).
