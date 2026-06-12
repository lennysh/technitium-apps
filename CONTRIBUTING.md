# Contributing

Thanks for improving these Technitium DNS apps.

## Development setup

1. Clone [DnsServer](https://github.com/TechnitiumSoftware/DnsServer) and [TechnitiumLibrary](https://github.com/TechnitiumSoftware/TechnitiumLibrary) as siblings of this repository (see [README.md](README.md)).
2. Keep all three repos on the same Technitium release / .NET version.
3. Build with `./scripts/release-all.sh` or `./scripts/build.sh <AppName>`.

## Pull requests

- One logical change per PR when possible.
- Update the app `README.md` if behavior or configuration changes.
- Do not commit build output (`bin/`, `obj/`, `*.zip`).

## Reporting issues

Include:

- Technitium DNS Server version
- App name and config (redact secrets)
- Relevant log lines from the DNS server

## Code style

Match the surrounding Technitium app patterns: nullable reference types enabled, `IDnsApplication` / pipeline interfaces from `DnsServerCore.ApplicationCommon`, and GPL v3 headers on new source files.
