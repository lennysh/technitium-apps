/*
Technitium DNS Server
Copyright (C) 2025  Lenny Shirley

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program.  If not, see <http://www.gnu.org/licenses/>.

*/

using DnsServerCore.ApplicationCommon;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TechnitiumLibrary;
using DhcpLeaseNotification.NotificationProviders;

namespace DhcpLeaseNotification
{
    public sealed class App : IDnsApplication
    {
        #region variables

        IDnsServer _dnsServer;
        
        // HTTP API access
        HttpClient _httpClient;
        string _apiUrl;
        string _apiToken;

        bool _enabled;
        int _pollIntervalSeconds = 30;
        Timer _pollTimer;

        Dictionary<string, HashSet<string>> _knownLeases = new Dictionary<string, HashSet<string>>(); // scope name -> set of lease identifiers
        bool _initialScanComplete = false; // Track if we've done the initial scan to populate known leases
        Dictionary<string, ScopeConfig> _scopeConfigs = new Dictionary<string, ScopeConfig>(StringComparer.OrdinalIgnoreCase);

        List<INotificationProvider> _notificationProviders = new List<INotificationProvider>();

        #endregion

        #region IDisposable

        public void Dispose()
        {
            if (_pollTimer is not null)
            {
                _pollTimer.Dispose();
                _pollTimer = null;
            }

            if (_httpClient is not null)
            {
                _httpClient.Dispose();
                _httpClient = null;
            }

            foreach (INotificationProvider provider in _notificationProviders)
            {
                try
                {
                    provider.Dispose();
                }
                catch
                { }
            }

            _notificationProviders.Clear();
        }

        #endregion

        #region private

        private void PollTimerCallback(object state)
        {
            try
            {
                if (!_enabled)
                    return;

                _ = CheckForNewLeasesAsync();
            }
            catch (Exception ex)
            {
                _dnsServer?.WriteLog(ex);
            }
        }

        private async Task CheckForNewLeasesAsync()
        {
            if (string.IsNullOrEmpty(_apiToken))
            {
                _dnsServer?.WriteLog("DHCP Lease Notification App: API token not configured. Please set 'apiToken' in the app configuration.");
                return;
            }

            try
            {
                // Call the Technitium API to get DHCP leases
                string requestUrl = $"{_apiUrl}/api/dhcp/leases/list?token={Uri.EscapeDataString(_apiToken)}";
                
                HttpResponseMessage response = await _httpClient.GetAsync(requestUrl);
                
                if (!response.IsSuccessStatusCode)
                {
                    _dnsServer?.WriteLog($"DHCP Lease Notification App: API request failed with status {response.StatusCode}");
                    return;
                }

                string jsonResponse = await response.Content.ReadAsStringAsync();
                
                using JsonDocument doc = JsonDocument.Parse(jsonResponse);
                JsonElement root = doc.RootElement;

                // Check for API error
                if (root.TryGetProperty("status", out JsonElement statusElement))
                {
                    string status = statusElement.GetString();
                    if (status != "ok")
                    {
                        string errorMessage = "Unknown error";
                        if (root.TryGetProperty("errorMessage", out JsonElement errorElement))
                            errorMessage = errorElement.GetString();
                        
                        _dnsServer?.WriteLog($"DHCP Lease Notification App: API returned error: {errorMessage}");
                        return;
                    }
                }

                // Get the response object which contains leases
                if (!root.TryGetProperty("response", out JsonElement responseElement))
                {
                    _dnsServer?.WriteLog("DHCP Lease Notification App: API response missing 'response' property");
                    return;
                }

                if (!responseElement.TryGetProperty("leases", out JsonElement leasesElement))
                {
                    _dnsServer?.WriteLog("DHCP Lease Notification App: API response missing 'leases' array");
                    return;
                }

                // Process leases by scope
                Dictionary<string, List<JsonElement>> leasesByScope = new Dictionary<string, List<JsonElement>>(StringComparer.OrdinalIgnoreCase);
                
                foreach (JsonElement lease in leasesElement.EnumerateArray())
                {
                    string scopeName = lease.GetProperty("scope").GetString();
                    
                    if (!leasesByScope.TryGetValue(scopeName, out List<JsonElement> scopeLeases))
                    {
                        scopeLeases = new List<JsonElement>();
                        leasesByScope[scopeName] = scopeLeases;
                    }
                    
                    scopeLeases.Add(lease);
                }

                // Process each scope
                foreach (KeyValuePair<string, List<JsonElement>> scopeEntry in leasesByScope)
                {
                    string scopeName = scopeEntry.Key;
                    
                    // Check scope config
                    if (!_scopeConfigs.TryGetValue(scopeName, out ScopeConfig scopeConfig) || !scopeConfig.Enabled)
                    {
                        // Scope not configured for notifications, skip
                        continue;
                    }

                    ProcessScopeLeases(scopeName, scopeEntry.Value);
                }

                // Mark initial scan as complete after first successful check
                if (!_initialScanComplete)
                {
                    _initialScanComplete = true;
                    _dnsServer?.WriteLog("DHCP Lease Notification App: Initial scan complete. Future leases will trigger notifications.");
                }
            }
            catch (HttpRequestException ex)
            {
                _dnsServer?.WriteLog($"DHCP Lease Notification App: HTTP request failed: {ex.Message}");
            }
            catch (Exception ex)
            {
                _dnsServer?.WriteLog("DHCP Lease Notification App failed to check for new leases: " + ex.ToString());
            }
            finally
            {
                try
                {
                    _pollTimer?.Change(_pollIntervalSeconds * 1000, Timeout.Infinite);
                }
                catch (ObjectDisposedException)
                { }
            }
        }

        private void ProcessScopeLeases(string scopeName, List<JsonElement> leases)
        {
            // Get or create known leases set for this scope
            if (!_knownLeases.TryGetValue(scopeName, out HashSet<string> knownLeaseIds))
            {
                knownLeaseIds = new HashSet<string>();
                _knownLeases[scopeName] = knownLeaseIds;
            }

            // Check each lease
            foreach (JsonElement lease in leases)
            {
                // Only process Dynamic leases
                string leaseType = lease.GetProperty("type").GetString();
                if (leaseType != "Dynamic")
                    continue;

                string address = lease.GetProperty("address").GetString();
                string hardwareAddress = lease.GetProperty("hardwareAddress").GetString();
                
                // Create unique identifier for this lease
                string leaseId = $"{address}:{hardwareAddress}";

                // Always add to known leases (for tracking)
                if (!knownLeaseIds.Contains(leaseId))
                {
                    knownLeaseIds.Add(leaseId);
                    
                    // Only send notification if this is NOT the initial scan
                    if (_initialScanComplete)
                    {
                        // New lease detected!
                        _dnsServer?.WriteLog($"DHCP Lease Notification App: New dynamic lease detected in scope '{scopeName}': {leaseId}");

                        // Create lease info
                        LeaseInfo leaseInfo = new LeaseInfo
                        {
                            Address = IPAddress.Parse(address),
                            HardwareAddress = ParseHardwareAddress(hardwareAddress),
                            HostName = lease.TryGetProperty("hostName", out JsonElement hostNameElement) ? hostNameElement.GetString() : null,
                            LeaseObtained = lease.TryGetProperty("leaseObtained", out JsonElement obtainedElement) ? DateTime.Parse(obtainedElement.GetString()) : DateTime.UtcNow,
                            LeaseExpires = lease.TryGetProperty("leaseExpires", out JsonElement expiresElement) ? DateTime.Parse(expiresElement.GetString()) : DateTime.UtcNow,
                            Comments = null // Comments not returned by API
                        };

                        // Send notifications
                        _dnsServer?.WriteLog($"DHCP Lease Notification App: Sending notifications for new lease in scope '{scopeName}'");
                        SendNotifications(scopeName, leaseInfo);
                    }
                    else
                    {
                        _dnsServer?.WriteLog($"DHCP Lease Notification App: Initial scan - recorded lease for scope '{scopeName}': {leaseId}");
                    }
                }
            }
        }

        private static byte[] ParseHardwareAddress(string hardwareAddress)
        {
            if (string.IsNullOrEmpty(hardwareAddress))
                return Array.Empty<byte>();

            // Format: "AA-BB-CC-DD-EE-FF"
            string[] parts = hardwareAddress.Split('-');
            byte[] result = new byte[parts.Length];
            
            for (int i = 0; i < parts.Length; i++)
            {
                result[i] = Convert.ToByte(parts[i], 16);
            }
            
            return result;
        }

        private async void SendNotifications(string scopeName, LeaseInfo leaseInfo)
        {
            ScopeConfig scopeConfig = _scopeConfigs.TryGetValue(scopeName, out ScopeConfig config) ? config : null;

            foreach (INotificationProvider provider in _notificationProviders)
            {
                try
                {
                    // Check if this provider is enabled for this scope
                    if (scopeConfig != null && scopeConfig.DisabledProviders.Contains(provider.Name, StringComparer.OrdinalIgnoreCase))
                        continue;

                    await provider.SendNotificationAsync(scopeName, leaseInfo);
                }
                catch (Exception ex)
                {
                    _dnsServer?.WriteLog("DHCP Lease Notification App failed to send notification via " + provider.Name + ": " + ex.ToString());
                }
            }
        }

        #endregion

        #region public

        public async Task InitializeAsync(IDnsServer dnsServer, string config)
        {
            _dnsServer = dnsServer;

            using JsonDocument jsonDocument = JsonDocument.Parse(config);
            JsonElement jsonConfig = jsonDocument.RootElement;

            _enabled = jsonConfig.GetPropertyValue("enabled", true);
            _pollIntervalSeconds = jsonConfig.GetPropertyValue("pollIntervalSeconds", 30);
            
            // API configuration
            _apiUrl = jsonConfig.GetPropertyValue("apiUrl", "http://127.0.0.1:5380");
            _apiToken = jsonConfig.GetPropertyValue("apiToken", "");

            // Validate API token
            if (string.IsNullOrEmpty(_apiToken))
            {
                _dnsServer?.WriteLog("DHCP Lease Notification App: WARNING - 'apiToken' is not configured. The app will not function until an API token is provided.");
                _dnsServer?.WriteLog("DHCP Lease Notification App: To get an API token, go to Technitium DNS Server web console -> Administration -> Sessions -> Create API Token.");
            }
            else
            {
                _dnsServer?.WriteLog($"DHCP Lease Notification App: Configured to use API at {_apiUrl}");
            }

            // Initialize HTTP client
            if (_httpClient != null)
            {
                _httpClient.Dispose();
            }
            
            _httpClient = new HttpClient();
            _httpClient.Timeout = TimeSpan.FromSeconds(30);

            // Load scope configurations
            _scopeConfigs.Clear();
            if (jsonConfig.TryGetProperty("scopeConfigs", out JsonElement jsonScopeConfigs))
            {
                foreach (JsonProperty scopeConfigProp in jsonScopeConfigs.EnumerateObject())
                {
                    string scopeName = scopeConfigProp.Name;
                    JsonElement scopeConfigJson = scopeConfigProp.Value;

                    ScopeConfig scopeConfig = new ScopeConfig
                    {
                        Enabled = scopeConfigJson.GetPropertyValue("enabled", true),
                        DisabledProviders = new HashSet<string>(scopeConfigJson.ReadArray("disabledProviders") ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase)
                    };

                    _scopeConfigs[scopeName] = scopeConfig;
                    _dnsServer?.WriteLog($"DHCP Lease Notification App: Configured scope '{scopeName}' (enabled: {scopeConfig.Enabled})");
                }
            }

            // Initialize notification providers
            foreach (INotificationProvider provider in _notificationProviders)
            {
                try
                {
                    provider.Dispose();
                }
                catch
                { }
            }
            _notificationProviders.Clear();

            // Initialize SMTP provider (only if Mail DLL is available)
#if SMTP_SUPPORT
            if (jsonConfig.TryGetProperty("smtp", out JsonElement jsonSmtp))
            {
                SmtpNotificationProvider smtpProvider = new SmtpNotificationProvider(_dnsServer);
                await smtpProvider.InitializeAsync(jsonSmtp);
                _notificationProviders.Add(smtpProvider);
            }
#else
            if (jsonConfig.TryGetProperty("smtp", out JsonElement jsonSmtp))
            {
                _dnsServer?.WriteLog("DHCP Lease Notification App: SMTP provider not available. TechnitiumLibrary.Net.Mail.dll is required for SMTP support. Please build it first.");
            }
#endif

            // Start polling timer
            if (_pollTimer is null)
            {
                _pollTimer = new Timer(PollTimerCallback, null, Timeout.Infinite, Timeout.Infinite);
            }

            if (_enabled && !string.IsNullOrEmpty(_apiToken))
            {
                // Do initial check immediately, then start timer
                ThreadPool.QueueUserWorkItem(delegate (object state)
                {
                    try
                    {
                        // Wait a bit for DHCP server to be ready
                        Thread.Sleep(5000);
                        _ = CheckForNewLeasesAsync();
                    }
                    catch (Exception ex)
                    {
                        _dnsServer?.WriteLog(ex);
                    }
                });
            }
        }

        #endregion

        #region properties

        public string Description
        { get { return "Notifies when a new dynamic DHCP lease has been created. Uses Technitium's HTTP API for reliable lease detection. Supports multiple notification platforms (currently SMTP) with per-scope configuration."; } }

        #endregion

        #region classes

        class ScopeConfig
        {
            public bool Enabled { get; set; } = true;
            public HashSet<string> DisabledProviders { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        #endregion
    }
}
