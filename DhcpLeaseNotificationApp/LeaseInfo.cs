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

using System;
using System.Net;

namespace DhcpLeaseNotification
{
    /// <summary>
    /// Contains information about a DHCP lease.
    /// </summary>
    public class LeaseInfo
    {
        public string HostName { get; set; }
        public IPAddress Address { get; set; }
        public byte[] HardwareAddress { get; set; }
        public DateTime LeaseObtained { get; set; }
        public DateTime LeaseExpires { get; set; }
        public string Comments { get; set; }

        public string GetHardwareAddressString()
        {
            if (HardwareAddress == null || HardwareAddress.Length == 0)
                return "";

            return BitConverter.ToString(HardwareAddress).Replace("-", ":");
        }
    }
}

