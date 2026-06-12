# Build scripts

Shell helpers for compiling apps against sibling [DnsServer](https://github.com/TechnitiumSoftware/DnsServer) and [TechnitiumLibrary](https://github.com/TechnitiumSoftware/TechnitiumLibrary) checkouts.

Full documentation: [../README.md](../README.md)

| Script | Purpose |
| --- | --- |
| `release-all.sh` | Build library + all apps + create zips |
| `build-all.sh` | Build library + all apps |
| `build-technitium-library.sh` | Build TechnitiumLibrary only |
| `build.sh <App>` | Build one app |
| `package-all.sh` | Zip all built apps |
| `package.sh <App>` | Zip one app |
| `config.sh` | Shared paths (sourced by other scripts) |
| `local.env.example` | Template for custom paths → copy to `local.env` |

```bash
chmod +x *.sh
./release-all.sh
```
