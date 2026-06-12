# DHCP Lease Notification App

A Technitium DNS Server app that notifies when a new dynamic DHCP lease has been created. Uses Technitium's HTTP API for reliable lease detection. Supports multiple notification platforms (currently SMTP) with per-scope configuration.

## Features

- **Dynamic Lease Detection**: Automatically detects when new dynamic DHCP leases are created
- **HTTP API Based**: Uses Technitium's stable HTTP API for reliable lease detection (no fragile reflection)
- **Per-Scope Configuration**: Enable or disable notifications for individual DHCP scopes
- **Extensible Architecture**: Designed to support multiple notification platforms (currently SMTP)
- **Configurable Polling**: Adjustable polling interval for lease detection
- **SMTP Support**: Email notifications with customizable templates

## Prerequisites

Before using this app, you need to create an API token:

1. Open Technitium DNS Server web console
2. Go to **Administration** → **Sessions**
3. Click **Create API Token**
4. Give it a name (e.g., "DHCP Lease Notification App")
5. Set appropriate permissions (at minimum, needs DHCP Server View permission)
6. Copy the generated token

## Configuration

Edit the `dnsApp.config` file to configure the app:

```json
{
  "enabled": true,
  "pollIntervalSeconds": 30,
  "apiUrl": "http://127.0.0.1:5380",
  "apiToken": "YOUR_API_TOKEN_HERE",
  "scopeConfigs": {
    "VLAN080 - Other": {
      "enabled": true,
      "disabledProviders": []
    },
    "Another-Scope": {
      "enabled": false,
      "disabledProviders": []
    }
  },
  "smtp": {
    "enabled": true,
    "smtpServer": "smtp.example.com",
    "smtpPort": 25,
    "startTls": false,
    "smtpOverTls": false,
    "username": "smtp-user",
    "password": "smtp-password",
    "mailFrom": "dhcp@example.com",
    "mailFromName": "DHCP Lease Notification",
    "alertTo": [
      "admin@example.com"
    ],
    "subjectTemplate": "[DHCP Lease Notification] New dynamic lease created in scope '{SCOPE_NAME}'",
    "bodyTemplate": "Hi,\n\nA new dynamic DHCP lease has been created.\n\nScope: {SCOPE_NAME}\nHost Name: {HOST_NAME}\nIP Address: {IP_ADDRESS}\nHardware Address: {HARDWARE_ADDRESS}\nLease Obtained: {LEASE_OBTAINED}\nLease Expires: {LEASE_EXPIRES}\nComments: {COMMENTS}\n\nRegards,\nDHCP Lease Notification App\n"
  }
}
```

### Configuration Options

#### Global Settings

- **enabled**: Enable or disable the app (default: `true`)
- **pollIntervalSeconds**: How often to check for new leases in seconds (default: `30`)
- **apiUrl**: URL of the Technitium DNS Server API (default: `http://127.0.0.1:5380`)
- **apiToken**: **REQUIRED** - API token for authentication (see Prerequisites above)

#### Scope Configuration (scopeConfigs)

Each scope can have its own configuration. **Only scopes listed here with `"enabled": true` will trigger notifications.**

- **enabled**: Enable or disable notifications for this scope (default: `true`)
- **disabledProviders**: List of notification provider names to disable for this scope (e.g., `["SMTP"]`)

**Important**: Scope names must match exactly, including any special characters and spaces (e.g., `"VLAN080 - Other"`).

#### SMTP Configuration

- **enabled**: Enable or disable SMTP notifications (default: `false`)
- **smtpServer**: SMTP server hostname or IP address
- **smtpPort**: SMTP server port (default: `25`)
- **startTls**: Enable STARTTLS (default: `false`)
- **smtpOverTls**: Use SMTP over TLS (SMTPS) (default: `false`)
- **username**: SMTP authentication username (optional)
- **password**: SMTP authentication password (optional)
- **mailFrom**: Email address to send from
- **mailFromName**: Display name for the sender (optional)
- **alertTo**: Array of email addresses to send notifications to
- **subjectTemplate**: Email subject template with placeholders (optional)
- **bodyTemplate**: Email body template with placeholders (optional)

### Template Placeholders

The following placeholders can be used in email templates:

- `{SCOPE_NAME}` - The name of the DHCP scope
- `{HOST_NAME}` - The hostname of the client (if available)
- `{IP_ADDRESS}` - The IP address assigned to the client
- `{HARDWARE_ADDRESS}` - The MAC address of the client
- `{LEASE_OBTAINED}` - When the lease was obtained
- `{LEASE_EXPIRES}` - When the lease expires
- `{COMMENTS}` - Any comments associated with the lease

## Installation

See the [repository README](../README.md) for building from source or installing pre-built zips.

1. Create an API token in the Technitium web console (**Administration → Sessions → Create API Token**).
2. Install the app and set `apiToken` in `dnsApp.config`.
3. Add DHCP scope names to `scopeConfigs` with `"enabled": true`.
4. Configure SMTP if you want email notifications (built automatically when you run `./scripts/release-all.sh`).

## How It Works

1. The app calls Technitium's HTTP API periodically (default: every 30 seconds) to retrieve DHCP lease information
2. On the first scan, it records all existing leases without sending notifications
3. On subsequent scans, it compares against previously known leases
4. If a new dynamic lease is found in a configured scope, notifications are sent via all enabled notification providers
5. Per-scope configuration allows fine-grained control over which scopes trigger notifications and which providers are used

## Notes

- Only **dynamic** leases trigger notifications (reserved leases are ignored)
- The app tracks leases by IP address and MAC address to avoid duplicate notifications
- On app startup/reload, existing leases are recorded but don't trigger notifications
- The API token needs at minimum "DHCP Server View" permission

## Troubleshooting

- **"API token not configured" in logs**: 
  - You must create an API token and add it to `dnsApp.config`
  - See the Prerequisites section above

- **"API request failed" or "API returned error"**:
  - Verify the API token is correct and not expired
  - Check that `apiUrl` is correct (default: `http://127.0.0.1:5380`)
  - Ensure the API token has DHCP Server View permission

- **No notifications received**: 
  - Check that the app is enabled in the config (`"enabled": true`)
  - Verify the scope name in `scopeConfigs` matches exactly (case-sensitive, including spaces)
  - Verify SMTP settings are correct
  - Check DNS server logs for errors

- **Notifications for existing leases on startup**:
  - This shouldn't happen - the app records existing leases on first scan without notifying
  - If it does happen, check if the app is being reloaded frequently

- **Notifications for all scopes when only some should trigger**:
  - Check the `scopeConfigs` section - only scopes listed with `"enabled": true` will trigger notifications
  - Scopes not in the config are ignored

- **SMTP connection failures**:
  - Verify SMTP server address and port
  - Check firewall rules
  - Verify credentials if authentication is required
  - Check DNS server logs for detailed error messages

## License

GNU General Public License v3.0 — see [LICENSE](../LICENSE).
