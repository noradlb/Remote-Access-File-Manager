using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace RemoteFileManager.Server
{
    internal enum ListenAddressAction
    {
        BindDirect,
        BindAnyAndMapHost,
        Invalid
    }

    internal sealed class ListenAddressResolution
    {
        public ListenAddressAction Action;
        public IPAddress BindAddress;
        public string MappedHost = string.Empty;
        public string Error = string.Empty;
    }

    /// <summary>
    /// Decides how to handle a listen address typed in the UI.
    /// A public IPv4 address that belongs to the router (not to a local NIC) cannot
    /// be bound directly; in that case the server listens on 0.0.0.0 and the public
    /// address is used as the Builder connection host instead.
    /// </summary>
    internal static class ListenAddressPolicy
    {
        public static ListenAddressResolution Resolve(string addressText)
        {
            ListenAddressResolution result = new ListenAddressResolution();
            IPAddress address;
            if (!IPAddress.TryParse((addressText ?? string.Empty).Trim(), out address))
            {
                result.Action = ListenAddressAction.Invalid;
                result.Error = "عنوان الاستماع يجب أن يكون عنوان IP صالحًا، مثل 0.0.0.0 أو 127.0.0.1.";
                return result;
            }

            if (IsLocalOrWildcard(address))
            {
                result.Action = ListenAddressAction.BindDirect;
                result.BindAddress = address;
                return result;
            }

            if (IsPublicIPv4(address))
            {
                result.Action = ListenAddressAction.BindAnyAndMapHost;
                result.BindAddress = IPAddress.Any;
                result.MappedHost = address.ToString();
                return result;
            }

            result.Action = ListenAddressAction.Invalid;
            result.Error = "العنوان " + address + " ليس عنوانًا محليًا على هذا الجهاز. استخدم 0.0.0.0 أو عنوان IP من شرائح العناوين المحلية، أو أدخل IP العام لجهازك ليُستخدم كعنوان اتصال.";
            return result;
        }

        public static bool IsLocalOrWildcard(IPAddress address)
        {
            if (address == null) return false;
            if (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)) return true;
            if (IPAddress.IsLoopback(address)) return true;
            try
            {
                NetworkInterface[] interfaces = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < interfaces.Length; i++)
                {
                    NetworkInterface ni = interfaces[i];
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    UnicastIPAddressInformationCollection unicast = ni.GetIPProperties().UnicastAddresses;
                    for (int j = 0; j < unicast.Count; j++)
                    {
                        if (unicast[j].Address.Equals(address)) return true;
                    }
                }
            }
            catch
            {
                // If enumerating interfaces fails, only wildcard/loopback are accepted.
            }
            return false;
        }

        /// <summary>True for globally routable IPv4 addresses (excludes private, loopback, CGNAT and reserved ranges).</summary>
        public static bool IsPublicIPv4(IPAddress address)
        {
            if (address == null || address.AddressFamily != AddressFamily.InterNetwork) return false;
            byte[] b = address.GetAddressBytes();
            if (b.Length != 4) return false;
            int a = b[0], c = b[1], d = b[2];
            if (a == 0) return false;                              // 0.0.0.0/8
            if (a == 10) return false;                             // 10.0.0.0/8
            if (a == 100 && c >= 64 && c <= 127) return false;     // 100.64.0.0/10 (CGNAT)
            if (a == 127) return false;                            // loopback
            if (a == 169 && c == 254) return false;                // link-local
            if (a == 172 && c >= 16 && c <= 31) return false;      // 172.16.0.0/12
            if (a == 192 && c == 168) return false;                // 192.168.0.0/16
            if (a == 192 && c == 0 && (d == 0 || d == 2)) return false; // protocol assignments / TEST-NET-1
            if (a == 198 && (c == 18 || c == 19)) return false;    // benchmarking
            if (a == 198 && c == 51 && d == 100) return false;     // TEST-NET-2
            if (a == 203 && c == 0 && d == 113) return false;      // TEST-NET-3
            if (a >= 224) return false;                            // multicast, reserved, broadcast
            return true;
        }
    }
}
