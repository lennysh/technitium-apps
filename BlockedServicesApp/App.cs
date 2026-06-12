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
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using TechnitiumLibrary;
using TechnitiumLibrary.Net;
using TechnitiumLibrary.Net.Dns;
using TechnitiumLibrary.Net.Dns.EDnsOptions;
using TechnitiumLibrary.Net.Dns.ResourceRecords;
using TechnitiumLibrary.Net.Http.Client;

namespace BlockedServices
{
    public sealed class App : IDnsApplication, IDnsRequestBlockingHandler
    {
        #region variables

        IDnsServer? _dnsServer;

        bool _enableBlocking;
        uint _blockingAnswerTtl;

        DnsSOARecordData? _soaRecord;
        DnsNSRecordData? _nsRecord;

        Dictionary<EndPoint, string>? _localEndPointGroupMap;
        Dictionary<NetworkAddress, string>? _networkGroupMap;
        Dictionary<string, Group>? _groups;

        Uri _servicesJsonUrl = new Uri("https://adguardteam.github.io/HostlistsRegistry/assets/services.json");
        int _updateIntervalHours;
        int _updateIntervalMinutes;

        Dictionary<string, ServiceDefinition> _allServices = new Dictionary<string, ServiceDefinition>(StringComparer.OrdinalIgnoreCase);

        string _servicesJsonFilePath = "";
        DateTime _servicesJsonLastUpdatedOn;
        Timer? _updateTimer;
        const int UPDATE_TIMER_INTERVAL = 60000; // 1 minute

        #endregion

        #region IDisposable

        public void Dispose()
        {
            if (_updateTimer is not null)
            {
                _updateTimer.Dispose();
                _updateTimer = null;
            }
        }

        #endregion

        #region private

        private static string? GetParentZone(string domain)
        {
            int i = domain.IndexOf('.');
            if (i > -1)
                return domain.Substring(i + 1);

            return null;
        }

        private static bool IsDomainBlocked(HashSet<string> blockedDomains, string domain, out string? foundDomain)
        {
            do
            {
                if (blockedDomains.Contains(domain))
                {
                    foundDomain = domain;
                    return true;
                }

                domain = GetParentZone(domain)!;
            }
            while (domain is not null);

            foundDomain = null;
            return false;
        }

        private static bool IsDomainBlockedByRegex(Dictionary<string, Regex> blockedRegexPatterns, string domain, out string? matchingPattern)
        {
            foreach (KeyValuePair<string, Regex> pattern in blockedRegexPatterns)
            {
                if (pattern.Value.IsMatch(domain))
                {
                    matchingPattern = pattern.Key;
                    return true;
                }
            }

            matchingPattern = null;
            return false;
        }

        private static string ParseAdGuardRule(string rule, out bool isRegex)
        {
            isRegex = false;

            // AdGuardHome rules format: ||domain^
            // This means: block domain and all its subdomains
            if (rule.StartsWith("||") && rule.EndsWith("^"))
            {
                string domain = rule.Substring(2, rule.Length - 3); // Remove || and ^
                return domain.ToLowerInvariant();
            }

            // Handle regex patterns (if any)
            if (rule.StartsWith("/") && rule.EndsWith("/"))
            {
                isRegex = true;
                return rule.Substring(1, rule.Length - 2); // Remove leading and trailing /
            }

            // Simple domain rule
            if (rule.StartsWith("||"))
            {
                string domain = rule.Substring(2);
                if (domain.EndsWith("^"))
                    domain = domain.Substring(0, domain.Length - 1);
                return domain.ToLowerInvariant();
            }

            // Plain domain
            return rule.ToLowerInvariant();
        }

        private void BuildBlockedDomainsListForGroup(Group group)
        {
            HashSet<string> blockedDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, Regex> blockedRegexPatterns = new Dictionary<string, Regex>();

            foreach (string serviceId in group.EnabledServices)
            {
                if (_allServices.TryGetValue(serviceId, out ServiceDefinition? service))
                {
                    foreach (string rule in service.Rules)
                    {
                        string parsedRule = ParseAdGuardRule(rule, out bool isRegex);

                        if (isRegex)
                        {
                            try
                            {
                                Regex regex = new Regex(parsedRule, RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
                                blockedRegexPatterns[rule] = regex;
                            }
                            catch (Exception ex)
                            {
                                _dnsServer?.WriteLog("Blocked Services app failed to parse regex rule: " + rule + "\r\n" + ex.ToString());
                            }
                        }
                        else
                        {
                            if (!string.IsNullOrEmpty(parsedRule) && DnsClient.IsDomainNameValid(parsedRule))
                            {
                                blockedDomains.Add(parsedRule);
                            }
                        }
                    }
                }
            }

            group.BlockedDomains = blockedDomains;
            group.BlockedRegexPatterns = blockedRegexPatterns;

            _dnsServer?.WriteLog("Blocked Services app built blocking list for group '" + group.Name + "': " + blockedDomains.Count + " domains, " + blockedRegexPatterns.Count + " regex patterns");
        }

        private void BuildAllGroupsBlockedDomainsList()
        {
            if (_groups is null)
                return;

            foreach (KeyValuePair<string, Group> group in _groups)
            {
                BuildBlockedDomainsListForGroup(group.Value);
            }
        }

        private async Task<bool> DownloadServicesJsonAsync()
        {
            try
            {
                _dnsServer?.WriteLog("Blocked Services app is downloading services.json from: " + _servicesJsonUrl.AbsoluteUri);

                HttpClientNetworkHandler handler = new HttpClientNetworkHandler();
                handler.Proxy = _dnsServer!.Proxy;
                handler.NetworkType = HttpClientNetworkHandler.GetNetworkType(_dnsServer.IPv6Mode);
                handler.DnsClient = _dnsServer;

                using (HttpClient http = new HttpClient(handler))
                {
                    if (File.Exists(_servicesJsonFilePath))
                        http.DefaultRequestHeaders.IfModifiedSince = File.GetLastWriteTimeUtc(_servicesJsonFilePath);

                    HttpResponseMessage httpResponse = await http.GetAsync(_servicesJsonUrl);
                    switch (httpResponse.StatusCode)
                    {
                        case HttpStatusCode.OK:
                            string downloadFilePath = _servicesJsonFilePath + ".downloading";

                            using (FileStream fS = new FileStream(downloadFilePath, FileMode.Create, FileAccess.Write))
                            {
                                using (Stream httpStream = await httpResponse.Content.ReadAsStreamAsync())
                                {
                                    await httpStream.CopyToAsync(fS);
                                }
                            }

                            File.Move(downloadFilePath, _servicesJsonFilePath, true);

                            if (httpResponse.Content.Headers.LastModified is null)
                            {
                                _servicesJsonLastUpdatedOn = DateTime.UtcNow;
                            }
                            else
                            {
                                _servicesJsonLastUpdatedOn = httpResponse.Content.Headers.LastModified.Value.UtcDateTime;
                                File.SetLastWriteTimeUtc(_servicesJsonFilePath, _servicesJsonLastUpdatedOn);
                            }

                            _dnsServer?.WriteLog("Blocked Services app successfully downloaded services.json (" + WebUtilities.GetFormattedSize(new FileInfo(_servicesJsonFilePath).Length) + ")");
                            return true;

                        case HttpStatusCode.NotModified:
                            _dnsServer?.WriteLog("Blocked Services app services.json is up to date");
                            return false;

                        default:
                            throw new HttpRequestException((int)httpResponse.StatusCode + " " + httpResponse.ReasonPhrase);
                    }
                }
            }
            catch (Exception ex)
            {
                _dnsServer?.WriteLog("Blocked Services app failed to download services.json and will use previously downloaded file (if available): " + _servicesJsonUrl.AbsoluteUri + "\r\n" + ex.ToString());
                return false;
            }
        }

        private void LoadServicesJson()
        {
            try
            {
                if (!File.Exists(_servicesJsonFilePath))
                {
                    _dnsServer?.WriteLog("Blocked Services app services.json file not found: " + _servicesJsonFilePath);
                    return;
                }

                _dnsServer?.WriteLog("Blocked Services app is reading services.json from: " + _servicesJsonFilePath);

                string jsonContent = File.ReadAllText(_servicesJsonFilePath);
                using JsonDocument jsonDocument = JsonDocument.Parse(jsonContent);
                JsonElement root = jsonDocument.RootElement;

                Dictionary<string, ServiceDefinition> allServices = new Dictionary<string, ServiceDefinition>(StringComparer.OrdinalIgnoreCase);

                if (root.TryGetProperty("blocked_services", out JsonElement blockedServices))
                {
                    foreach (JsonElement service in blockedServices.EnumerateArray())
                    {
                        string? id = service.GetProperty("id").GetString();
                        if (string.IsNullOrEmpty(id))
                            continue;

                        string? name = service.GetProperty("name").GetString();
                        List<string> rules = new List<string>();

                        if (service.TryGetProperty("rules", out JsonElement rulesArray))
                        {
                            foreach (JsonElement rule in rulesArray.EnumerateArray())
                            {
                                string? ruleStr = rule.GetString();
                                if (!string.IsNullOrEmpty(ruleStr))
                                    rules.Add(ruleStr);
                            }
                        }

                        allServices[id] = new ServiceDefinition
                        {
                            Id = id,
                            Name = name ?? id,
                            Rules = rules
                        };
                    }
                }

                _allServices = allServices;
                _servicesJsonLastUpdatedOn = File.GetLastWriteTimeUtc(_servicesJsonFilePath);

                _dnsServer?.WriteLog("Blocked Services app loaded " + allServices.Count + " services from services.json");
            }
            catch (Exception ex)
            {
                _dnsServer?.WriteLog("Blocked Services app failed to read services.json: " + _servicesJsonFilePath + "\r\n" + ex.ToString());
            }
        }

        private async void UpdateTimerCallbackAsync(object? state)
        {
            try
            {
                if (DateTime.UtcNow > _servicesJsonLastUpdatedOn.AddHours(_updateIntervalHours).AddMinutes(_updateIntervalMinutes))
                {
                    if (await DownloadServicesJsonAsync())
                    {
                        LoadServicesJson();
                        BuildAllGroupsBlockedDomainsList();
                    }
                }
            }
            catch (Exception ex)
            {
                _dnsServer?.WriteLog(ex);
            }
        }

        private string? GetGroupName(DnsDatagram request, IPEndPoint remoteEP)
        {
            if ((request.Metadata is not null) && (request.Metadata.NameServer is not null))
            {
                Uri requestLocalUriEP = request.Metadata.NameServer.DoHEndPoint;
                if (requestLocalUriEP is not null)
                {
                    foreach (KeyValuePair<EndPoint, string> entry in _localEndPointGroupMap!)
                    {
                        if (entry.Key is DomainEndPoint ep)
                        {
                            if (((ep.Port == 0) || (ep.Port == requestLocalUriEP.Port)) && ep.Address.Equals(requestLocalUriEP.Host, StringComparison.OrdinalIgnoreCase))
                                return entry.Value;
                        }
                    }
                }

                DomainEndPoint requestLocalDomainEP = request.Metadata.NameServer.DomainEndPoint;
                if (requestLocalDomainEP is not null)
                {
                    foreach (KeyValuePair<EndPoint, string> entry in _localEndPointGroupMap!)
                    {
                        if (entry.Key is DomainEndPoint ep)
                        {
                            if (((ep.Port == 0) || (ep.Port == requestLocalDomainEP.Port)) && ep.Address.Equals(requestLocalDomainEP.Address, StringComparison.OrdinalIgnoreCase))
                                return entry.Value;
                        }
                    }
                }

                IPEndPoint requestLocalEP = request.Metadata.NameServer.IPEndPoint;
                if (requestLocalEP is not null)
                {
                    foreach (KeyValuePair<EndPoint, string> entry in _localEndPointGroupMap!)
                    {
                        if (entry.Key is IPEndPoint ep)
                        {
                            if (((ep.Port == 0) || (ep.Port == requestLocalEP.Port)) && ep.Address.Equals(requestLocalEP.Address))
                                return entry.Value;
                        }
                    }
                }
            }

            string? groupName = null;
            IPAddress remoteIP = remoteEP.Address;
            NetworkAddress? network = null;

            foreach (KeyValuePair<NetworkAddress, string> entry in _networkGroupMap!)
            {
                if (entry.Key.Contains(remoteIP) && ((network is null) || (entry.Key.PrefixLength > network.PrefixLength)))
                {
                    network = entry.Key;
                    groupName = entry.Value;
                }
            }

            return groupName;
        }

        #endregion

        #region public

        public async Task InitializeAsync(IDnsServer dnsServer, string config)
        {
            _dnsServer = dnsServer;

            _servicesJsonFilePath = Path.Combine(_dnsServer.ApplicationFolder, "services.json");

            using JsonDocument jsonDocument = JsonDocument.Parse(config);
            JsonElement jsonConfig = jsonDocument.RootElement;

            _enableBlocking = jsonConfig.GetPropertyValue("enableBlocking", true);
            _blockingAnswerTtl = jsonConfig.GetPropertyValue("blockingAnswerTtl", 30u);

            _soaRecord = new DnsSOARecordData(_dnsServer.ServerDomain, _dnsServer.ResponsiblePerson.Address, 1, 14400, 3600, 604800, _blockingAnswerTtl);
            _nsRecord = new DnsNSRecordData(_dnsServer.ServerDomain);

            string servicesJsonUrlStr = jsonConfig.GetPropertyValue("servicesJsonUrl", "https://adguardteam.github.io/HostlistsRegistry/assets/services.json");
            _servicesJsonUrl = new Uri(servicesJsonUrlStr);

            _updateIntervalHours = jsonConfig.GetPropertyValue("updateIntervalHours", 24);
            _updateIntervalMinutes = jsonConfig.GetPropertyValue("updateIntervalMinutes", 0);

            if (jsonConfig.TryReadObjectAsMap("localEndPointGroupMap",
                delegate (string localEP, JsonElement jsonGroup)
                {
                    if (!EndPointExtensions.TryParse(localEP, out EndPoint ep))
                        throw new InvalidOperationException("Local end point group map contains an invalid end point: " + localEP);

                    return new Tuple<EndPoint, string>(ep, jsonGroup.GetString() ?? "");
                },
                out Dictionary<EndPoint, string> localEndPointGroupMap))
            {
                _localEndPointGroupMap = localEndPointGroupMap;
            }
            else
            {
                _localEndPointGroupMap = new Dictionary<EndPoint, string>();
            }

            _networkGroupMap = jsonConfig.ReadObjectAsMap("networkGroupMap", delegate (string network, JsonElement jsonGroup)
            {
                if (!NetworkAddress.TryParse(network, out NetworkAddress networkAddress))
                    throw new InvalidOperationException("Network group map contains an invalid network address: " + network);

                return new Tuple<NetworkAddress, string>(networkAddress, jsonGroup.GetString() ?? "");
            });

            _groups = jsonConfig.ReadArrayAsMap("groups", delegate (JsonElement jsonGroup)
            {
                Group group = new Group(jsonGroup);
                return new Tuple<string, Group>(group.Name, group);
            });

            foreach (KeyValuePair<string, Group> group in _groups)
            {
                _dnsServer.WriteLog("Blocked Services app loaded group: " + group.Key + " with " + group.Value.EnabledServices.Count + " enabled services");
            }

            // Load services.json
            ThreadPool.QueueUserWorkItem(async delegate (object? state)
            {
                try
                {
                    if (File.Exists(_servicesJsonFilePath))
                    {
                        _servicesJsonLastUpdatedOn = File.GetLastWriteTimeUtc(_servicesJsonFilePath);
                        LoadServicesJson();
                        BuildAllGroupsBlockedDomainsList();
                    }
                    else
                    {
                        if (await DownloadServicesJsonAsync())
                        {
                            LoadServicesJson();
                            BuildAllGroupsBlockedDomainsList();
                        }
                    }

                    if (_updateTimer is null)
                    {
                        _updateTimer = new Timer(UpdateTimerCallbackAsync, null, Timeout.Infinite, Timeout.Infinite);
                        _updateTimer.Change(UPDATE_TIMER_INTERVAL, UPDATE_TIMER_INTERVAL);
                    }
                }
                catch (Exception ex)
                {
                    _dnsServer?.WriteLog(ex);
                }
            });

            // Add missing config properties
            if (!jsonConfig.TryGetProperty("localEndPointGroupMap", out _))
            {
                config = config.Replace("\"networkGroupMap\"", "\"localEndPointGroupMap\": {\r\n  },\r\n  \"networkGroupMap\"");

                await File.WriteAllTextAsync(Path.Combine(dnsServer.ApplicationFolder, "dnsApp.config"), config);
            }
        }

        public Task<bool> IsAllowedAsync(DnsDatagram request, IPEndPoint remoteEP)
        {
            // This app doesn't provide allow list functionality
            return Task.FromResult(false);
        }

        public Task<DnsDatagram?> ProcessRequestAsync(DnsDatagram request, IPEndPoint remoteEP)
        {
            if (!_enableBlocking)
                return Task.FromResult<DnsDatagram?>(null);

            string? groupName = GetGroupName(request, remoteEP);
            if ((groupName is null) || !_groups!.TryGetValue(groupName, out Group? group) || !group.EnableBlocking)
                return Task.FromResult<DnsDatagram?>(null);

            DnsQuestionRecord question = request.Question[0];
            string domain = question.Name.ToLowerInvariant();

            // Check if domain is blocked
            bool isBlocked = false;
            string? blockedDomain = null;
            string? blockedRegex = null;

            if (IsDomainBlocked(group.BlockedDomains, domain, out blockedDomain))
            {
                isBlocked = true;
            }
            else if (IsDomainBlockedByRegex(group.BlockedRegexPatterns, domain, out blockedRegex))
            {
                isBlocked = true;
            }

            if (!isBlocked)
                return Task.FromResult<DnsDatagram?>(null);

            // Domain is blocked - return blocking response
            string GetBlockingReport()
            {
                string blockingReport = "source=blocked-services-app; group=" + group.Name;

                if (blockedRegex is null)
                    blockingReport += "; domain=" + blockedDomain;
                else
                    blockingReport += "; regex=" + blockedRegex;

                return blockingReport;
            }

            if (group.AllowTxtBlockingReport && (question.Type == DnsResourceRecordType.TXT))
            {
                //return meta data
                string blockingReport = GetBlockingReport();

                DnsResourceRecord[] txtAnswer = [new DnsResourceRecord(question.Name, DnsResourceRecordType.TXT, question.Class, _blockingAnswerTtl, new DnsTXTRecordData(blockingReport))];

                return Task.FromResult<DnsDatagram?>(new DnsDatagram(request.Identifier, true, DnsOpcode.StandardQuery, false, false, request.RecursionDesired, false, false, false, DnsResponseCode.NoError, request.Question, txtAnswer));
            }

            EDnsOption[]? options = null;

            if (group.AllowTxtBlockingReport && (request.EDNS is not null))
            {
                string blockingReport = GetBlockingReport();

                options = [new EDnsOption(EDnsOptionCode.EXTENDED_DNS_ERROR, new EDnsExtendedDnsErrorOptionData(EDnsExtendedDnsErrorCode.Blocked, blockingReport))];
            }

            DnsResponseCode rcode;
            IReadOnlyList<DnsResourceRecord>? answer = null;
            IReadOnlyList<DnsResourceRecord>? authority = null;

            if (group.BlockAsNxDomain)
            {
                rcode = DnsResponseCode.NxDomain;

                if (blockedDomain is null)
                    blockedDomain = domain;

                string? parentDomain = GetParentZone(blockedDomain);
                if (parentDomain is null)
                    parentDomain = string.Empty;

                authority = [new DnsResourceRecord(parentDomain, DnsResourceRecordType.SOA, question.Class, _blockingAnswerTtl, _soaRecord!)];
            }
            else
            {
                rcode = DnsResponseCode.NoError;

                switch (question.Type)
                {
                    case DnsResourceRecordType.A:
                        {
                            List<DnsResourceRecord> rrList = new List<DnsResourceRecord>(group.ARecords.Count);

                            foreach (DnsARecordData record in group.ARecords)
                                rrList.Add(new DnsResourceRecord(domain, DnsResourceRecordType.A, question.Class, _blockingAnswerTtl, record));

                            answer = rrList;
                        }
                        break;

                    case DnsResourceRecordType.AAAA:
                        {
                            List<DnsResourceRecord> rrList = new List<DnsResourceRecord>(group.AAAARecords.Count);

                            foreach (DnsAAAARecordData record in group.AAAARecords)
                                rrList.Add(new DnsResourceRecord(domain, DnsResourceRecordType.AAAA, question.Class, _blockingAnswerTtl, record));

                            answer = rrList;
                        }
                        break;

                    case DnsResourceRecordType.NS:
                        if (blockedDomain is null)
                            blockedDomain = domain;

                        if (domain.Equals(blockedDomain, StringComparison.OrdinalIgnoreCase))
                            answer = [new DnsResourceRecord(blockedDomain, DnsResourceRecordType.NS, question.Class, _blockingAnswerTtl, _nsRecord!)];
                        else
                            authority = [new DnsResourceRecord(blockedDomain, DnsResourceRecordType.SOA, question.Class, _blockingAnswerTtl, _soaRecord!)];

                        break;

                    case DnsResourceRecordType.SOA:
                        if (blockedDomain is null)
                            blockedDomain = domain;

                        answer = [new DnsResourceRecord(blockedDomain, DnsResourceRecordType.SOA, question.Class, _blockingAnswerTtl, _soaRecord!)];
                        break;

                    default:
                        if (blockedDomain is null)
                            blockedDomain = domain;

                        authority = [new DnsResourceRecord(blockedDomain, DnsResourceRecordType.SOA, question.Class, _blockingAnswerTtl, _soaRecord!)];
                        break;
                }
            }

            return Task.FromResult<DnsDatagram?>(new DnsDatagram(request.Identifier, true, DnsOpcode.StandardQuery, false, false, request.RecursionDesired, false, false, false, rcode, request.Question, answer, authority, null, request.EDNS is null ? ushort.MinValue : _dnsServer!.UdpPayloadSize, EDnsHeaderFlags.None, options));
        }

        #endregion

        #region properties

        public string Description
        { get { return "Blocks domain names based on AdGuardHome blocked services. Supports creating groups based on client's IP address or subnet to enforce different blocked services for each group. Services are automatically updated from the AdGuard Hostlists Registry."; } }

        #endregion

        #region classes

        class ServiceDefinition
        {
            public string Id { get; set; } = "";
            public string Name { get; set; } = "";
            public List<string> Rules { get; set; } = new List<string>();
        }

        class Group
        {
            #region variables

            readonly string _name;
            readonly bool _enableBlocking;
            readonly bool _allowTxtBlockingReport;
            readonly bool _blockAsNxDomain;

            readonly List<DnsARecordData> _aRecords;
            readonly List<DnsAAAARecordData> _aaaaRecords;

            readonly HashSet<string> _enabledServices;

            HashSet<string> _blockedDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, Regex> _blockedRegexPatterns = new Dictionary<string, Regex>();

            #endregion

            #region constructor

            public Group(JsonElement jsonGroup)
            {
                _name = jsonGroup.GetProperty("name").GetString()!;
                _enableBlocking = jsonGroup.GetPropertyValue("enableBlocking", true);
                _allowTxtBlockingReport = jsonGroup.GetPropertyValue("allowTxtBlockingReport", true);
                _blockAsNxDomain = jsonGroup.GetPropertyValue("blockAsNxDomain", false);

                if (jsonGroup.TryGetProperty("blockingAddresses", out JsonElement jsonBlockingAddresses))
                {
                    List<DnsARecordData> aRecords = new List<DnsARecordData>();
                    List<DnsAAAARecordData> aaaaRecords = new List<DnsAAAARecordData>();

                    foreach (JsonElement jsonBlockingAddress in jsonBlockingAddresses.EnumerateArray())
                    {
                        string? strAddress = jsonBlockingAddress.GetString();

                        if (IPAddress.TryParse(strAddress, out IPAddress? address))
                        {
                            switch (address.AddressFamily)
                            {
                                case AddressFamily.InterNetwork:
                                    aRecords.Add(new DnsARecordData(address));
                                    break;

                                case AddressFamily.InterNetworkV6:
                                    aaaaRecords.Add(new DnsAAAARecordData(address));
                                    break;
                            }
                        }
                    }

                    _aRecords = aRecords.Count > 0 ? aRecords : [new DnsARecordData(IPAddress.Parse("0.0.0.0"))];
                    _aaaaRecords = aaaaRecords.Count > 0 ? aaaaRecords : [new DnsAAAARecordData(IPAddress.Parse("::"))];
                }
                else
                {
                    _aRecords = [new DnsARecordData(IPAddress.Parse("0.0.0.0"))];
                    _aaaaRecords = [new DnsAAAARecordData(IPAddress.Parse("::"))];
                }

                _enabledServices = new HashSet<string>(jsonGroup.ReadArrayAsSet("enabledServices"), StringComparer.OrdinalIgnoreCase);
            }

            #endregion

            #region properties

            public string Name
            { get { return _name; } }

            public bool EnableBlocking
            { get { return _enableBlocking; } }

            public bool AllowTxtBlockingReport
            { get { return _allowTxtBlockingReport; } }

            public bool BlockAsNxDomain
            { get { return _blockAsNxDomain; } }

            public List<DnsARecordData> ARecords
            { get { return _aRecords; } }

            public List<DnsAAAARecordData> AAAARecords
            { get { return _aaaaRecords; } }

            public HashSet<string> EnabledServices
            { get { return _enabledServices; } }

            public HashSet<string> BlockedDomains
            {
                get { return _blockedDomains; }
                set { _blockedDomains = value; }
            }

            public Dictionary<string, Regex> BlockedRegexPatterns
            {
                get { return _blockedRegexPatterns; }
                set { _blockedRegexPatterns = value; }
            }

            #endregion
        }

        #endregion
    }
}
