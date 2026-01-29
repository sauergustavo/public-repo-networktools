namespace Zapdos.Core.Runtime.Multicast;

using System.Net;
using System.Net.Sockets;

/// <summary>
/// Identifies a unique flow within an exchange.
/// </summary>
public readonly record struct FlowKey(
    string ExchangeName,
    int ChannelId,
    string FlowType
)
{
    public override string ToString() => $"{ExchangeName}_{ChannelId}_{FlowType}";
}

/// <summary>
/// Network endpoint for a multicast flow.
/// IPv4 only - IPv6 is not supported.
/// </summary>
public readonly record struct FlowEndpoint(
    string MulticastIp,  // IPv4 multicast address (224.0.0.0 - 239.255.255.255)
    int Port,
    string LocalNicIp    // IPv4 address of the local NIC to bind/join
);

/// <summary>
/// Complete specification for a flow: identity + endpoint.
/// </summary>
public readonly record struct FlowSpec(
    FlowKey Key,
    FlowEndpoint Endpoint
);

/// <summary>
/// Status of a flow listener.
/// </summary>
public enum FlowStatus
{
    Stopped,
    Running,
    Error
}

/// <summary>
/// Thread-safe snapshot of flow metrics for UI consumption.
/// </summary>
public readonly record struct FlowMetricsSnapshot(
    FlowKey Key,
    double BytesPerSecond,
    double PacketsPerSecond,
    long PacketsTotal,
    DateTimeOffset? LastPacketTimestampUtc,
    long LastSeqNumber,
    FlowStatus Status,
    string? Error
);

/// <summary>
/// Validation utilities for IPv4 multicast configuration.
/// This project exclusively supports IPv4 multicast - IPv6 is not supported.
/// </summary>
public static class MulticastValidation
{
    /// <summary>
    /// Validates that the IP is a valid IPv4 multicast address.
    /// Range: 224.0.0.0 - 239.255.255.255
    /// IPv6 multicast addresses are rejected.
    /// </summary>
    public static bool IsValidMulticastIp(string ip)
    {
        if (!IPAddress.TryParse(ip, out var addr))
            return false;

        // IPv4 only - reject IPv6
        if (addr.AddressFamily != AddressFamily.InterNetwork)
            return false;

        // Validate IPv4 multicast range
        var bytes = addr.GetAddressBytes();
        return bytes[0] >= 224 && bytes[0] <= 239;
    }

    /// <summary>
    /// Validates port is in valid range (1-65535).
    /// </summary>
    public static bool IsValidPort(int port) => port >= 1 && port <= 65535;

    /// <summary>
    /// Validates that the IP is a valid IPv4 address.
    /// IPv6 addresses are rejected.
    /// </summary>
    public static bool IsValidIPv4(string ip)
    {
        if (!IPAddress.TryParse(ip, out var addr))
            return false;

        // IPv4 only - reject IPv6
        return addr.AddressFamily == AddressFamily.InterNetwork;
    }

    /// <summary>
    /// Validates a complete FlowSpec for IPv4 multicast.
    /// Rejects any IPv6 configuration.
    /// </summary>
    public static (bool IsValid, string? Error) ValidateFlowSpec(FlowSpec spec)
    {
        if (string.IsNullOrWhiteSpace(spec.Key.ExchangeName))
            return (false, "ExchangeName cannot be empty");

        if (string.IsNullOrWhiteSpace(spec.Key.FlowType))
            return (false, "FlowType cannot be empty");

        if (!IsValidMulticastIp(spec.Endpoint.MulticastIp))
            return (false, $"Invalid IPv4 multicast IP: {spec.Endpoint.MulticastIp}");

        if (!IsValidPort(spec.Endpoint.Port))
            return (false, $"Invalid port: {spec.Endpoint.Port}");

        if (!IsValidIPv4(spec.Endpoint.LocalNicIp))
            return (false, $"Invalid IPv4 NIC IP: {spec.Endpoint.LocalNicIp}");

        return (true, null);
    }
}
