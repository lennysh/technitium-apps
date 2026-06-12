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
using System.Text.Json;
using System.Threading.Tasks;

namespace DhcpLeaseNotification
{
    /// <summary>
    /// Interface for notification providers that can send notifications about new DHCP leases.
    /// </summary>
    public interface INotificationProvider : IDisposable
    {
        /// <summary>
        /// Gets the name of this notification provider.
        /// </summary>
        string Name { get; }

        /// <summary>
        /// Initializes the notification provider with configuration.
        /// </summary>
        /// <param name="config">The JSON configuration element for this provider.</param>
        Task InitializeAsync(JsonElement config);

        /// <summary>
        /// Reloads the notification provider configuration.
        /// </summary>
        /// <param name="config">The JSON configuration element for this provider.</param>
        void Reload(JsonElement config);

        /// <summary>
        /// Sends a notification about a new dynamic DHCP lease.
        /// </summary>
        /// <param name="scopeName">The name of the DHCP scope.</param>
        /// <param name="leaseInfo">Information about the new lease.</param>
        Task SendNotificationAsync(string scopeName, LeaseInfo leaseInfo);
    }
}

