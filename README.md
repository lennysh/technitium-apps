# Lenny Shirley's Technitium DNS Apps

**Repository:** [github.com/lennysh/technitium-apps](https://github.com/lennysh/technitium-apps)

Community-built [Technitium DNS Server](https://technitium.com/dns/) apps for blocking, safe search, and DHCP notifications. Each app is a .NET library loaded by the DNS server at runtime.

These apps are maintained separately from the official Technitium app store. You build them from source against your own checkouts of [DnsServer](https://github.com/TechnitiumSoftware/DnsServer) and [TechnitiumLibrary](https://github.com/TechnitiumSoftware/TechnitiumLibrary).

## Apps

| App | Description |
| --- | --- |
| [BlockedServicesApp](BlockedServicesApp/) | Block domains by [AdGuard blocked-service category](https://adguardteam.github.io/HostlistsRegistry/assets/services.json) (YouTube, TikTok, etc.) with per-client groups |
| [SafeSearchApp](SafeSearchApp/) | Enforce safe search for Google, Bing, YouTube, DuckDuckGo, and other engines by client group |
| [DhcpLeaseNotificationApp](DhcpLeaseNotificationApp/) | Email (SMTP) alerts when new dynamic DHCP leases appear, with per-scope controls |

See each app folder for configuration details and examples.

## Requirements

- [Technitium DNS Server](https://technitium.com/dns/) (matching .NET version — currently **.NET 10**)
- To **build from source**: .NET 10 SDK **or** Docker/Podman
- To **package**: `zip`

## Quick install (pre-built)

If you have release zips (`AppName.zip`):

1. Open **Apps** in the Technitium web console.
2. Install the zip, or extract it into the server's `apps` directory.
3. Open the app **Config** tab and edit `dnsApp.config`.
4. Enable the app and save.

## Build from source

Clone this repo alongside upstream Technitium projects:

```bash
mkdir technitium && cd technitium

git clone https://github.com/TechnitiumSoftware/DnsServer.git
git clone https://github.com/TechnitiumSoftware/TechnitiumLibrary.git
git clone https://github.com/lennysh/technitium-apps.git
```

Expected layout:

```
technitium/
  DnsServer/
  TechnitiumLibrary/
  technitium-apps/    ← this repo
```

Build everything and create install zips:

```bash
cd technitium-apps/scripts
chmod +x *.sh
./release-all.sh
```

Other useful commands:

```bash
./build-all.sh --skip-library   # apps only (library already built)
./build.sh SafeSearchApp        # one app
./package-all.sh                # zip all built apps
```

If your folder names differ (e.g. `TechnitiumDnsServer-fork`), copy `scripts/local.env.example` to `scripts/local.env` and set paths. The build scripts auto-detect `DnsServer`, `TechnitiumDnsServer-fork`, and `TechnitiumDnsServer`.

### Install after building

Each app builds to `AppName/bin/Release/`. Either:

- Copy the **Release** contents into a folder under the DNS server's `apps` directory, **or**
- Use the generated `AppName/AppName.zip` from `./release-all.sh`.

## Configuration

All apps use JSON in `dnsApp.config`, editable from the Technitium **Apps → Config** UI or on disk. Defaults ship with features disabled (`enableBlocking`, `enableSafeSearch`, etc.) so enabling is deliberate.

## Relationship to built-in Technitium features

- **BlockedServicesApp** is independent of **Settings → Blocking**. Configure blocking only in the app when it is enabled.
- **SafeSearchApp** rewrites responses in the post-processing pipeline; it does not change upstream resolver settings.
- **DhcpLeaseNotificationApp** uses the Technitium HTTP API and requires an API token with DHCP read access.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

Copyright (C) 2025 Lenny Shirley

This project is licensed under the [GNU General Public License v3.0](LICENSE).

Technitium DNS Server and TechnitiumLibrary are separate projects with their own licenses.
