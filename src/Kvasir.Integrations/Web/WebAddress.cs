using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace Kvasir.Integrations.Web;

/// <summary>
/// Checks a link to a public web page before anything is sent, and the addresses its host
/// resolves to when the connection is made. This is what keeps the web page reader off the
/// machine it runs on and off private networks.
/// </summary>
public static class WebAddress
{
    private const int MaxLength = 2048;

    /// <summary>
    /// Accepts an https link on the default port, without a user name or password, and returns it
    /// without its fragment. Anything else gets a reason in plain words.
    /// </summary>
    public static bool TryNormalize(string? input, [NotNullWhen(true)] out Uri? address, [NotNullWhen(false)] out string? problem)
    {
        address = null;
        var text = input?.Trim() ?? "";
        if (text.Length == 0)
        {
            problem = "Paste a link first.";
            return false;
        }

        if (text.Length > MaxLength || !Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            problem = "That isn't a link Kvasir can read. Paste the whole link from your browser.";
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttps)
        {
            problem = "Kvasir reads links that start with https://. Anything else you can upload as a file.";
            return false;
        }

        if (!uri.IsDefaultPort || uri.UserInfo.Length > 0 || uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
        {
            problem = "Kvasir only reads ordinary https links, without a port number or a sign-in in them.";
            return false;
        }

        if (IPAddress.TryParse(uri.IdnHost.Trim('[', ']'), out var literal) && !IsPublic(literal))
        {
            problem = PrivateAddress;
            return false;
        }

        if (uri.IdnHost.Equals("localhost", StringComparison.OrdinalIgnoreCase) || uri.IdnHost.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
        {
            problem = PrivateAddress;
            return false;
        }

        address = new UriBuilder(uri) { Fragment = "" }.Uri;
        problem = null;
        return true;
    }

    /// <summary>What is said about a page on this computer or on a private network.</summary>
    public const string PrivateAddress =
        "Kvasir only reads public web pages, not pages on this computer or on a private network. Upload the page as a file instead.";

    /// <summary>
    /// True for an address on the public internet. False for loopback, private, link-local,
    /// shared (carrier-grade NAT), unique-local, multicast, documentation, benchmarking and
    /// unspecified addresses, and for IPv4 addresses written in IPv6 form that are any of these.
    /// </summary>
    public static bool IsPublic(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return !(b[0] == 0
                || b[0] == 10
                || b[0] == 127
                || (b[0] == 100 && b[1] >= 64 && b[1] <= 127)
                || (b[0] == 169 && b[1] == 254)
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                || (b[0] == 192 && b[1] == 0 && b[2] == 0)
                || (b[0] == 192 && b[1] == 0 && b[2] == 2)
                || (b[0] == 192 && b[1] == 88 && b[2] == 99)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 198 && (b[1] == 18 || b[1] == 19))
                || (b[0] == 198 && b[1] == 51 && b[2] == 100)
                || (b[0] == 203 && b[1] == 0 && b[2] == 113)
                || b[0] >= 224);
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return false;
        }

        if (address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.IPv6Loopback) || address.Equals(IPAddress.IPv6None)
            || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast || address.IsIPv6UniqueLocal || address.IsIPv4MappedToIPv6)
        {
            return false;
        }

        var bytes = address.GetAddressBytes();

        // 2001:db8::/32 is for documentation; 64:ff9b::/96 and 2002::/16 carry IPv4 addresses
        // that could be private, so they are refused rather than unpacked.
        if ((bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0d && bytes[3] == 0xb8)
            || (bytes[0] == 0x00 && bytes[1] == 0x64 && bytes[2] == 0xff && bytes[3] == 0x9b)
            || (bytes[0] == 0x20 && bytes[1] == 0x02))
        {
            return false;
        }

        // Only the global unicast range, 2000::/3, is public.
        return (bytes[0] & 0xE0) == 0x20;
    }
}
