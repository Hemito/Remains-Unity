using System;
using System.Net;
using System.Net.Sockets;
using Mirror;

namespace Remains.Networking
{
    internal struct HostFollow : NetworkMessage { public string address,snapshot,transfer; }
    internal struct HostContinuation : NetworkMessage { public string snapshot,transfer; }

    // Only the address seen by the old server. The port stays local. Never interpret
    // a redirect as a hostname, URL or a route to an unrelated public server.
    internal static class HandoffRoute
    {
        static IPAddress Parse(string text)
        {
            if(!IPAddress.TryParse(text,out var ip))return null;
            return ip.IsIPv4MappedToIPv6?ip.MapToIPv4():ip;
        }

        static bool Private(byte[] b)=>b[0]==10 || b[0]==192 && b[1]==168 ||
            b[0]==172 && b[1]>=16 && b[1]<=31;

        internal static bool TryAddress(string source,string target,out string address)
        {
            address=null;
            var from=Parse(source);
            var to=Parse(target);
            if(from==null || to==null || from.AddressFamily!=to.AddressFamily)return false;
            if(IPAddress.IsLoopback(from))
            {
                if(!to.Equals(IPAddress.Loopback) && !to.Equals(IPAddress.IPv6Loopback))return false;
            }
            else
            {
                if(to.AddressFamily!=AddressFamily.InterNetwork || from.Equals(to))return false;
                var a=from.GetAddressBytes();
                var b=to.GetAddressBytes();
                if(!Private(a) || !Private(b) || a[0]!=b[0] || a[1]!=b[1] || a[2]!=b[2] ||
                    b[3]==0 || b[3]==255)return false;
            }
            address=to.ToString();
            return true;
        }

        // Guard against another game listening on this port. Not peer authentication.
        internal static bool Matches(HostContinuation expected,HostContinuation seen)=>
            Guid.TryParseExact(expected.transfer,"N",out _) && expected.transfer==seen.transfer &&
            expected.snapshot?.Length==64 && expected.snapshot==seen.snapshot;
    }
}
