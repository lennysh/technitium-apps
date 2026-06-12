#if SMTP_SUPPORT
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
using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TechnitiumLibrary;
using TechnitiumLibrary.Net.Dns;
using TechnitiumLibrary.Net.Mail;

namespace DhcpLeaseNotification.NotificationProviders
{
    /// <summary>
    /// SMTP notification provider that sends email notifications about new DHCP leases.
    /// </summary>
    public class SmtpNotificationProvider : INotificationProvider
    {
        #region variables

        readonly IDnsServer _dnsServer;
        readonly SmtpClientEx _smtpClient;

        bool _enabled;
        MailAddress[]? _alertTo;
        string? _smtpServer;
        int _smtpPort;
        bool _startTls;
        bool _smtpOverTls;
        string? _username;
        string? _password;
        MailAddress? _mailFrom;
        string? _subjectTemplate;
        string? _bodyTemplate;

        #endregion

        #region constructor

        public SmtpNotificationProvider(IDnsServer dnsServer)
        {
            _dnsServer = dnsServer;
            _smtpClient = new SmtpClientEx();
            _smtpClient.DnsClient = new DnsClientInternal(_dnsServer);
        }

        #endregion

        #region IDisposable

        bool _disposed;

        protected virtual void Dispose(bool disposing)
        {
            if (_disposed)
                return;

            if (disposing)
            {
                if (_smtpClient is not null)
                    _smtpClient.Dispose();
            }

            _disposed = true;
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        #endregion

        #region private

        private async Task SendMailAsync(MailMessage message)
        {
            try
            {
                const int MAX_RETRIES = 3;
                const int WAIT_INTERVAL = 30000;

                for (int retries = 0; retries < MAX_RETRIES; retries++)
                {
                    try
                    {
                        await _smtpClient.SendMailAsync(message);
                        break;
                    }
                    catch
                    {
                        if (retries == MAX_RETRIES - 1)
                            throw;

                        await Task.Delay(WAIT_INTERVAL);
                    }
                }
            }
            catch (Exception ex)
            {
                _dnsServer.WriteLog("DHCP Lease Notification App failed to send email notification.\r\n" + ex.ToString());
            }
        }

        private string FormatTemplate(string? template, string scopeName, LeaseInfo leaseInfo)
        {
            if (string.IsNullOrEmpty(template))
                return template ?? "";

            return template
                .Replace("{SCOPE_NAME}", scopeName ?? "")
                .Replace("{HOST_NAME}", leaseInfo.HostName ?? "")
                .Replace("{IP_ADDRESS}", leaseInfo.Address?.ToString() ?? "")
                .Replace("{HARDWARE_ADDRESS}", leaseInfo.GetHardwareAddressString())
                .Replace("{LEASE_OBTAINED}", leaseInfo.LeaseObtained.ToString("R"))
                .Replace("{LEASE_EXPIRES}", leaseInfo.LeaseExpires.ToString("R"))
                .Replace("{COMMENTS}", leaseInfo.Comments ?? "");
        }

        #endregion

        #region public

        public Task InitializeAsync(JsonElement config)
        {
            Reload(config);
            return Task.CompletedTask;
        }

        public void Reload(JsonElement config)
        {
            _enabled = config.GetPropertyValue("enabled", false);

            if (config.TryReadArray("alertTo", delegate (string emailAddress) { return new MailAddress(emailAddress); }, out MailAddress[] alertTo))
                _alertTo = alertTo;
            else
                _alertTo = null;

            _smtpServer = config.GetPropertyValue("smtpServer", null);
            _smtpPort = config.GetPropertyValue("smtpPort", 25);
            _startTls = config.GetPropertyValue("startTls", false);
            _smtpOverTls = config.GetPropertyValue("smtpOverTls", false);
            _username = config.GetPropertyValue("username", null);
            _password = config.GetPropertyValue("password", null);

            if (config.TryGetProperty("mailFrom", out JsonElement jsonMailFrom))
            {
                string? mailFromStr = jsonMailFrom.GetString();
                if (mailFromStr != null)
                {
                    if (config.TryGetProperty("mailFromName", out JsonElement jsonMailFromName))
                    {
                        string? mailFromNameStr = jsonMailFromName.GetString();
                        _mailFrom = new MailAddress(mailFromStr, mailFromNameStr ?? "", Encoding.UTF8);
                    }
                    else
                    {
                        _mailFrom = new MailAddress(mailFromStr);
                    }
                }
                else
                {
                    _mailFrom = null;
                }
            }
            else
            {
                _mailFrom = null;
            }

            _subjectTemplate = config.GetPropertyValue("subjectTemplate", "[DHCP Lease Notification] New dynamic lease created in scope '{SCOPE_NAME}'");
            _bodyTemplate = config.GetPropertyValue("bodyTemplate", @"Hi,

A new dynamic DHCP lease has been created.

Scope: {SCOPE_NAME}
Host Name: {HOST_NAME}
IP Address: {IP_ADDRESS}
Hardware Address: {HARDWARE_ADDRESS}
Lease Obtained: {LEASE_OBTAINED}
Lease Expires: {LEASE_EXPIRES}
Comments: {COMMENTS}

Regards,
DHCP Lease Notification App
");

            // Update SMTP client settings
            _smtpClient.Host = _smtpServer ?? "";
            _smtpClient.Port = _smtpPort;
            _smtpClient.EnableSsl = _startTls;
            _smtpClient.SmtpOverTls = _smtpOverTls;

            if (string.IsNullOrEmpty(_username))
                _smtpClient.Credentials = null;
            else
                _smtpClient.Credentials = new NetworkCredential(_username ?? "", _password ?? "");

            _smtpClient.Proxy = _dnsServer.Proxy;
        }

        public Task SendNotificationAsync(string scopeName, LeaseInfo leaseInfo)
        {
            if (!_enabled)
            {
                _dnsServer?.WriteLog("DHCP Lease Notification App: SMTP provider is disabled");
                return Task.CompletedTask;
            }
            
            if (_mailFrom is null)
            {
                _dnsServer?.WriteLog("DHCP Lease Notification App: SMTP mailFrom is not configured");
                return Task.CompletedTask;
            }
            
            if (_alertTo is null || _alertTo.Length == 0)
            {
                _dnsServer?.WriteLog("DHCP Lease Notification App: SMTP alertTo is not configured");
                return Task.CompletedTask;
            }
            
            _dnsServer?.WriteLog($"DHCP Lease Notification App: Sending SMTP notification for scope '{scopeName}' to {_alertTo.Length} recipient(s)");

            MailMessage message = new MailMessage();

            message.From = _mailFrom;

            foreach (MailAddress alertTo in _alertTo)
                message.To.Add(alertTo);

            message.Subject = FormatTemplate(_subjectTemplate, scopeName, leaseInfo);
            message.Body = FormatTemplate(_bodyTemplate, scopeName, leaseInfo);

            return SendMailAsync(message);
        }

        #endregion

        #region properties

        public string Name
        { get { return "SMTP"; } }

        #endregion

        #region classes

        class DnsClientInternal : IDnsClient
        {
            readonly IDnsServer _dnsServer;

            public DnsClientInternal(IDnsServer dnsServer)
            {
                _dnsServer = dnsServer;
            }

            public Task<DnsDatagram> ResolveAsync(DnsQuestionRecord question, CancellationToken cancellationToken = default)
            {
                return _dnsServer.DirectQueryAsync(question, cancellationToken: cancellationToken);
            }
        }

        #endregion
    }
}
#endif

