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
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using TechnitiumLibrary;
using TechnitiumLibrary.Net;
using TechnitiumLibrary.Net.Dns;
using TechnitiumLibrary.Net.Dns.EDnsOptions;
using TechnitiumLibrary.Net.Dns.ResourceRecords;

namespace SafeSearch
{
    public sealed class App : IDnsApplication, IDnsPostProcessor
    {
        #region variables

        IDnsServer? _dnsServer;

        bool _enableSafeSearch;
        uint _safeSearchAnswerTtl;

        Dictionary<EndPoint, string>? _localEndPointGroupMap;
        Dictionary<NetworkAddress, string>? _networkGroupMap;
        Dictionary<string, SafeSearchGroup>? _groups;

        // Safe Search IP addresses (IPv4)
        static readonly IPAddress GoogleSafeSearchIPv4 = IPAddress.Parse("216.239.38.120");
        static readonly IPAddress BingSafeSearchIPv4 = IPAddress.Parse("204.79.197.220");
        static readonly IPAddress YouTubeSafeSearchIPv4 = IPAddress.Parse("216.239.38.120");
        static readonly IPAddress YandexSafeSearchIPv4 = IPAddress.Parse("213.180.193.56");
        static readonly IPAddress DuckDuckGoSafeSearchIPv4 = IPAddress.Parse("40.89.244.232");
        static readonly IPAddress EcosiaSafeSearchIPv4 = IPAddress.Parse("52.84.124.61");
        static readonly IPAddress PixabaySafeSearchIPv4 = IPAddress.Parse("104.16.85.20");

        // Safe Search IP addresses (IPv6)
        static readonly IPAddress GoogleSafeSearchIPv6 = IPAddress.Parse("2001:4860:4802:32::78");
        static readonly IPAddress BingSafeSearchIPv6 = IPAddress.Parse("2620:1ec:c11::200");
        static readonly IPAddress YouTubeSafeSearchIPv6 = IPAddress.Parse("2001:4860:4802:32::78");
        static readonly IPAddress YandexSafeSearchIPv6 = IPAddress.Parse("2a02:6b8::3a");
        static readonly IPAddress DuckDuckGoSafeSearchIPv6 = IPAddress.Parse("2620:10d:c000:8::c4");
        static readonly IPAddress EcosiaSafeSearchIPv6 = IPAddress.Parse("2600:1f18:63ef:7801::1");
        static readonly IPAddress PixabaySafeSearchIPv6 = IPAddress.Parse("2606:4700::6810:5514");

        // Search engine domain patterns
        static readonly HashSet<string> GoogleDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "google.com",
            "google.co.uk",
            "google.ca",
            "google.com.au",
            "google.de",
            "google.fr",
            "google.it",
            "google.es",
            "google.nl",
            "google.com.br",
            "google.co.jp",
            "google.co.in",
            "google.com.mx",
            "google.com.ar",
            "google.pl",
            "google.ru",
            "google.com.tr",
            "google.co.za",
            "google.com.sg",
            "google.com.hk",
            "google.com.tw",
            "google.co.kr",
            "google.com.vn",
            "google.com.ph",
            "google.com.my",
            "google.co.id",
            "google.com.th",
            "google.com.ua",
            "google.ro",
            "google.gr",
            "google.cz",
            "google.se",
            "google.no",
            "google.dk",
            "google.fi",
            "google.ie",
            "google.be",
            "google.at",
            "google.ch",
            "google.pt",
            "google.cl",
            "google.com.co",
            "google.com.pe",
            "google.com.ec",
            "google.com.uy",
            "google.com.py",
            "google.com.bo",
            "google.com.ve",
            "google.com.cu",
            "google.com.do",
            "google.com.gt",
            "google.com.hn",
            "google.com.ni",
            "google.com.pa",
            "google.com.sv",
            "google.com.cr",
            "google.com.pr",
            "google.com.uy"
        };

        static readonly HashSet<string> BingDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "bing.com",
            "bing.co.uk",
            "bing.ca",
            "bing.com.au",
            "bing.de",
            "bing.fr",
            "bing.it",
            "bing.es",
            "bing.nl",
            "bing.com.br",
            "bing.co.jp",
            "bing.co.in",
            "bing.com.mx",
            "bing.com.ar",
            "bing.pl",
            "bing.ru",
            "bing.com.tr",
            "bing.co.za",
            "bing.com.sg",
            "bing.com.hk",
            "bing.com.tw",
            "bing.co.kr"
        };

        static readonly HashSet<string> YouTubeDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "youtube.com",
            "youtu.be",
            "m.youtube.com", // Mobile YouTube (as per Technitium blog)
            "youtube-nocookie.com", // YouTube embed domain (as per AdGuardHome)
            "youtube.co.uk",
            "youtube.ca",
            "youtube.com.au",
            "youtube.de",
            "youtube.fr",
            "youtube.it",
            "youtube.es",
            "youtube.nl",
            "youtube.com.br",
            "youtube.co.jp",
            "youtube.co.in",
            "youtube.com.mx",
            "youtube.com.ar",
            "youtube.pl",
            "youtube.ru",
            "youtube.com.tr",
            "youtube.co.za",
            "youtube.com.sg",
            "youtube.com.hk",
            "youtube.com.tw",
            "youtube.co.kr"
        };

        // YouTube mobile API domains (as per Technitium blog)
        static readonly HashSet<string> YouTubeApiDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "youtubei.googleapis.com",
            "youtube.googleapis.com"
        };

        static readonly HashSet<string> YandexDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "yandex.com",
            "yandex.ru",
            "yandex.ua",
            "yandex.by",
            "yandex.kz",
            "yandex.com.tr"
        };

        static readonly HashSet<string> DuckDuckGoDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "duckduckgo.com"
        };

        static readonly HashSet<string> EcosiaDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ecosia.org",
            "ecosia.com"
        };

        static readonly HashSet<string> PixabayDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "pixabay.com"
        };

        #endregion

        #region IDisposable

        public void Dispose()
        {
            // Cleanup if needed
        }

        #endregion

        #region private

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

        private static string GetParentZone(string domain)
        {
            int i = domain.IndexOf('.');
            if (i < 0)
                return string.Empty;

            return domain.Substring(i + 1);
        }

        private bool IsSearchEngineDomain(string domain, out string? engine)
        {
            engine = null;
            string normalizedDomain = domain.ToLowerInvariant();

            // Remove trailing dot if present
            if (normalizedDomain.EndsWith('.'))
                normalizedDomain = normalizedDomain.Substring(0, normalizedDomain.Length - 1);

            // Check exact match first
            if (GoogleDomains.Contains(normalizedDomain))
            {
                engine = "google";
                return true;
            }

            // Check if it's a subdomain of Google domains
            foreach (string googleDomain in GoogleDomains)
            {
                if (normalizedDomain == googleDomain || normalizedDomain.EndsWith("." + googleDomain, StringComparison.OrdinalIgnoreCase))
                {
                    engine = "google";
                    return true;
                }
            }

            if (BingDomains.Contains(normalizedDomain))
            {
                engine = "bing";
                return true;
            }

            foreach (string bingDomain in BingDomains)
            {
                if (normalizedDomain == bingDomain || normalizedDomain.EndsWith("." + bingDomain, StringComparison.OrdinalIgnoreCase))
                {
                    engine = "bing";
                    return true;
                }
            }

            if (YouTubeDomains.Contains(normalizedDomain))
            {
                engine = "youtube";
                return true;
            }

            foreach (string youtubeDomain in YouTubeDomains)
            {
                if (normalizedDomain == youtubeDomain || normalizedDomain.EndsWith("." + youtubeDomain, StringComparison.OrdinalIgnoreCase))
                {
                    engine = "youtube";
                    return true;
                }
            }

            // Check YouTube API domains (for mobile app support as per Technitium blog)
            if (YouTubeApiDomains.Contains(normalizedDomain))
            {
                engine = "youtube";
                return true;
            }

            foreach (string youtubeApiDomain in YouTubeApiDomains)
            {
                if (normalizedDomain == youtubeApiDomain || normalizedDomain.EndsWith("." + youtubeApiDomain, StringComparison.OrdinalIgnoreCase))
                {
                    engine = "youtube";
                    return true;
                }
            }

            if (YandexDomains.Contains(normalizedDomain))
            {
                engine = "yandex";
                return true;
            }

            foreach (string yandexDomain in YandexDomains)
            {
                if (normalizedDomain == yandexDomain || normalizedDomain.EndsWith("." + yandexDomain, StringComparison.OrdinalIgnoreCase))
                {
                    engine = "yandex";
                    return true;
                }
            }

            if (DuckDuckGoDomains.Contains(normalizedDomain))
            {
                engine = "duckduckgo";
                return true;
            }

            foreach (string duckduckgoDomain in DuckDuckGoDomains)
            {
                if (normalizedDomain == duckduckgoDomain || normalizedDomain.EndsWith("." + duckduckgoDomain, StringComparison.OrdinalIgnoreCase))
                {
                    engine = "duckduckgo";
                    return true;
                }
            }

            if (EcosiaDomains.Contains(normalizedDomain))
            {
                engine = "ecosia";
                return true;
            }

            foreach (string ecosiaDomain in EcosiaDomains)
            {
                if (normalizedDomain == ecosiaDomain || normalizedDomain.EndsWith("." + ecosiaDomain, StringComparison.OrdinalIgnoreCase))
                {
                    engine = "ecosia";
                    return true;
                }
            }

            if (PixabayDomains.Contains(normalizedDomain))
            {
                engine = "pixabay";
                return true;
            }

            foreach (string pixabayDomain in PixabayDomains)
            {
                if (normalizedDomain == pixabayDomain || normalizedDomain.EndsWith("." + pixabayDomain, StringComparison.OrdinalIgnoreCase))
                {
                    engine = "pixabay";
                    return true;
                }
            }

            return false;
        }

        private IPAddress? GetSafeSearchIP(string engine, bool isIPv6)
        {
            if (isIPv6)
            {
                return engine switch
                {
                    "google" => GoogleSafeSearchIPv6,
                    "bing" => BingSafeSearchIPv6,
                    "youtube" => YouTubeSafeSearchIPv6,
                    "yandex" => YandexSafeSearchIPv6,
                    "duckduckgo" => DuckDuckGoSafeSearchIPv6,
                    "ecosia" => EcosiaSafeSearchIPv6,
                    "pixabay" => PixabaySafeSearchIPv6,
                    _ => null
                };
            }

            return engine switch
            {
                "google" => GoogleSafeSearchIPv4,
                "bing" => BingSafeSearchIPv4,
                "youtube" => YouTubeSafeSearchIPv4,
                "yandex" => YandexSafeSearchIPv4,
                "duckduckgo" => DuckDuckGoSafeSearchIPv4,
                "ecosia" => EcosiaSafeSearchIPv4,
                "pixabay" => PixabaySafeSearchIPv4,
                _ => null
            };
        }

        private DnsDatagram RewriteResponseForSafeSearch(DnsDatagram response, DnsQuestionRecord question, string engine, uint ttl)
        {
            IPAddress? safeSearchIP = GetSafeSearchIP(engine, question.Type == DnsResourceRecordType.AAAA);
            if (safeSearchIP is null)
                return response;

            List<DnsResourceRecord> answer = new List<DnsResourceRecord>();

            switch (question.Type)
            {
                case DnsResourceRecordType.A:
                    if (safeSearchIP.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                    {
                        answer.Add(new DnsResourceRecord(question.Name, DnsResourceRecordType.A, question.Class, ttl, new DnsARecordData(safeSearchIP)));
                    }
                    break;

                case DnsResourceRecordType.AAAA:
                    if (safeSearchIP.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
                    {
                        answer.Add(new DnsResourceRecord(question.Name, DnsResourceRecordType.AAAA, question.Class, ttl, new DnsAAAARecordData(safeSearchIP)));
                    }
                    break;
            }

            if (answer.Count == 0)
                return response;

            // Create new response with Safe Search IPs
            ushort udpPayloadSize = response.EDNS is null ? ushort.MinValue : _dnsServer!.UdpPayloadSize;
            EDnsHeaderFlags ednsFlags = response.EDNS?.Flags ?? EDnsHeaderFlags.None;
            IReadOnlyList<EDnsOption>? ednsOptions = response.EDNS?.Options;

            DnsDatagram newResponse = new DnsDatagram(
                response.Identifier,
                true,
                response.OPCODE,
                response.AuthoritativeAnswer,
                response.Truncation,
                response.RecursionDesired,
                response.RecursionAvailable,
                response.AuthenticData,
                response.CheckingDisabled,
                DnsResponseCode.NoError,
                response.Question,
                answer,
                null, // Clear authority section
                null, // Clear additional section (EDNS will be added automatically if needed)
                udpPayloadSize,
                ednsFlags,
                ednsOptions);

            // Preserve metadata if it exists
            if (response.Metadata is not null)
                newResponse.SetMetadata(response.Metadata.NameServer, response.Metadata.RoundTripTime);

            return newResponse;
        }

        #endregion

        #region public

        public Task InitializeAsync(IDnsServer dnsServer, string config)
        {
            _dnsServer = dnsServer;

            using JsonDocument jsonDocument = JsonDocument.Parse(config);
            JsonElement jsonConfig = jsonDocument.RootElement;

            _enableSafeSearch = jsonConfig.GetPropertyValue("enableSafeSearch", true);
            _safeSearchAnswerTtl = jsonConfig.GetPropertyValue("safeSearchAnswerTtl", 30u);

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

            _networkGroupMap = jsonConfig.ReadObjectAsMap("networkGroupMap", delegate (string network, JsonElement jsonGroup)
            {
                if (!NetworkAddress.TryParse(network, out NetworkAddress networkAddress))
                    throw new InvalidOperationException("Network group map contains an invalid network address: " + network);

                return new Tuple<NetworkAddress, string>(networkAddress, jsonGroup.GetString() ?? "");
            });

            _groups = jsonConfig.ReadArrayAsMap<string, SafeSearchGroup>("groups", delegate (JsonElement jsonGroup)
            {
                SafeSearchGroup group = new SafeSearchGroup(jsonGroup);
                return new Tuple<string, SafeSearchGroup>(group.Name, group);
            });

            _dnsServer?.WriteLog("Safe Search app initialized with " + _groups.Count + " groups");
            return Task.CompletedTask;
        }

        public string Description
        { get { return "Enforces Safe Search for search engines (Google, Bing, YouTube, DuckDuckGo, Yandex, Ecosia, Pixabay) based on client groups. Supports creating groups based on client's IP address or subnet to enforce different Safe Search settings for each group. Includes support for YouTube mobile apps (m.youtube.com, youtubei.googleapis.com, youtube.googleapis.com) as recommended in the Technitium blog."; } }

        public Task<DnsDatagram> PostProcessAsync(DnsDatagram request, IPEndPoint remoteEP, DnsTransportProtocol protocol, DnsDatagram response)
        {
            if (!_enableSafeSearch || response is null)
                return Task.FromResult(response);

            // Only process successful responses with answers
            if (response.RCODE != DnsResponseCode.NoError || response.Answer.Count == 0)
                return Task.FromResult(response);

            // Get group for client
            string? groupName = GetGroupName(request, remoteEP);
            if (groupName is null || !_groups!.TryGetValue(groupName, out SafeSearchGroup? group))
                return Task.FromResult(response);

            if (!group.EnableSafeSearch)
                return Task.FromResult(response);

            // Check if this is a search engine domain
            DnsQuestionRecord question = request.Question[0];
            string domain = question.Name;

            if (!IsSearchEngineDomain(domain, out string? engine) || engine is null)
                return Task.FromResult(response);

            // Check if this engine is enabled for the group
            if (!group.IsEngineEnabled(engine))
                return Task.FromResult(response);

            // Only rewrite if the question type matches A, AAAA, or HTTPS (SVCB)
            // Note: HTTPS records are handled by rewriting IP hints, but for now we focus on A/AAAA
            // as HTTPS records require more complex handling of SVCB parameters
            if (question.Type != DnsResourceRecordType.A && question.Type != DnsResourceRecordType.AAAA)
                return Task.FromResult(response);

            // Rewrite response with Safe Search IP
            return Task.FromResult(RewriteResponseForSafeSearch(response, question, engine, _safeSearchAnswerTtl));
        }

        #endregion

        #region SafeSearchGroup

        sealed class SafeSearchGroup
        {
            #region variables

            public string Name { get; }
            public bool EnableSafeSearch { get; }
            public bool Google { get; }
            public bool Bing { get; }
            public bool YouTube { get; }
            public bool Yandex { get; }
            public bool DuckDuckGo { get; }
            public bool Ecosia { get; }
            public bool Pixabay { get; }

            #endregion

            #region constructor

            public SafeSearchGroup(JsonElement jsonGroup)
            {
                Name = jsonGroup.GetProperty("name").GetString() ?? throw new InvalidOperationException("Group name is required.");
                EnableSafeSearch = jsonGroup.GetPropertyValue("enableSafeSearch", true);
                Google = jsonGroup.GetPropertyValue("google", true);
                Bing = jsonGroup.GetPropertyValue("bing", true);
                YouTube = jsonGroup.GetPropertyValue("youtube", true);
                Yandex = jsonGroup.GetPropertyValue("yandex", true);
                DuckDuckGo = jsonGroup.GetPropertyValue("duckduckgo", true);
                Ecosia = jsonGroup.GetPropertyValue("ecosia", true);
                Pixabay = jsonGroup.GetPropertyValue("pixabay", true);
            }

            #endregion

            #region public

            public bool IsEngineEnabled(string engine)
            {
                if (!EnableSafeSearch)
                    return false;

                return engine switch
                {
                    "google" => Google,
                    "bing" => Bing,
                    "youtube" => YouTube,
                    "yandex" => Yandex,
                    "duckduckgo" => DuckDuckGo,
                    "ecosia" => Ecosia,
                    "pixabay" => Pixabay,
                    _ => false
                };
            }

            #endregion
        }

        #endregion
    }
}

