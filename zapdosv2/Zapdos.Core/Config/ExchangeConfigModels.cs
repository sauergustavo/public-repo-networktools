namespace Zapdos.Config;

using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

/// <summary>
/// Root configuration for an exchange loaded from YAML.
/// </summary>
public sealed class ExchangeConfig
{
    public string Exchange { get; set; } = string.Empty;
    public bool IsManualMode { get; set; }
    public List<string> Flows { get; set; } = new();

    /// <summary>
    /// Channels keyed by "Canal N" format.
    /// </summary>
    public Dictionary<string, ChannelFlows> Channels { get; set; } = [];

    /// <summary>
    /// Gets all channel names sorted numerically.
    /// </summary>
    public IReadOnlyList<string> GetSortedChannelNames()
    {
        return Channels.Keys
            .OrderBy(ExtractChannelNumber)
            .ToList();
    }

    /// <summary>
    /// Gets all unique flow types defined across all channels.
    /// </summary>
    public IReadOnlyList<string> GetAllFlowTypes()
    {
        return Channels.Values
            .SelectMany(c => c.Keys)
            .Distinct()
            .ToList();
    }

    /// <summary>
    /// Extracts the numeric part from a channel name like "Canal 1".
    /// Returns int.MaxValue if pattern doesn't match.
    /// </summary>
    public static int ExtractChannelNumber(string channelName)
    {
        var match = Regex.Match(channelName, @"\d+");
        if (match.Success && int.TryParse(match.Value, out var num))
            return num;
        return int.MaxValue;
    }
}

/// <summary>
/// Dynamic flow types per channel - supports any flow type defined in YAML.
/// </summary>
public sealed class ChannelFlows : Dictionary<string, FlowEndpointConfig>
{
    /// <summary>
    /// Gets flow endpoint by type name (case-insensitive).
    /// </summary>
    public FlowEndpointConfig? GetFlowByType(string flowType)
    {
        var key = Keys.FirstOrDefault(k => k.Equals(flowType, StringComparison.OrdinalIgnoreCase));
        return key != null ? this[key] : null;
    }

    /// <summary>
    /// Gets all flows with their type names.
    /// </summary>
    public IEnumerable<(string FlowType, FlowEndpointConfig Endpoint)> GetAllFlows()
    {
        foreach (var kvp in this)
        {
            yield return (kvp.Key, kvp.Value);
        }
    }

    /// <summary>
    /// Gets all flow type names defined in this channel.
    /// </summary>
    public IReadOnlyList<string> GetFlowTypes() => Keys.ToList();
}

/// <summary>
/// Single flow endpoint: multicast_ip + port.
/// IPv4 multicast only (224.0.0.0 - 239.255.255.255).
/// </summary>
public sealed class FlowEndpointConfig
{
    public string MulticastIp { get; set; } = string.Empty;
    public int Port { get; set; }

    /// <summary>
    /// Validates this endpoint configuration.
    /// Ensures the IP is a valid IPv4 multicast address.
    /// </summary>
    public bool IsValid()
    {
        if (string.IsNullOrWhiteSpace(MulticastIp))
            return false;

        if (Port < 1 || Port > 65535)
            return false;

        // Validate IPv4 multicast address
        if (!IPAddress.TryParse(MulticastIp, out var addr))
            return false;

        // Reject IPv6 - only IPv4 allowed
        if (addr.AddressFamily != AddressFamily.InterNetwork)
            return false;

        // Validate multicast range: 224.0.0.0 - 239.255.255.255
        var bytes = addr.GetAddressBytes();
        return bytes[0] >= 224 && bytes[0] <= 239;
    }
}
