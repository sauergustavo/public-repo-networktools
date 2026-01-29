namespace Zapdos.Core.Runtime.Multicast;

using System.Buffers;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

/// <summary>
/// Key for socket identification: one socket per (NIC IP, Port) combination.
/// IPv4 only.
/// </summary>
public readonly record struct SocketKey(string NicIp, int Port);

/// <summary>
/// Represents a multicast group membership on a socket.
/// IPv4 multicast only.
/// </summary>
public readonly record struct MulticastMembership(
    string MulticastIp,
    FlowKey FlowKey
);

/// <summary>
/// Manages shared sockets for IPv4 multicast reception.
/// One socket per (NIC, Port) combination, with multiple multicast group joins.
/// This class exclusively supports IPv4 - IPv6 is not supported.
/// </summary>
public sealed class SocketManager : IDisposable
{
    private const int ReceiveBufferSize = 8 * 1024 * 1024;  // 8 MB socket buffer
    private const int MaxDatagramSize = 65535;              // Max UDP payload

    private readonly ConcurrentDictionary<SocketKey, ManagedSocket> _sockets = new();
    private readonly object _lifecycleLock = new();
    private bool _disposed;

    /// <summary>
    /// Callback invoked when a packet is received.
    /// Parameters: FlowKey, byte count, timestamp, payload
    /// </summary>
    public Action<FlowKey, int, DateTimeOffset, ReadOnlyMemory<byte>>? OnPacketReceived { get; set; }

    /// <summary>
    /// Callback invoked when a socket error occurs.
    /// Parameters: FlowKey (or null if general), Exception
    /// </summary>
    public Action<FlowKey?, Exception>? OnSocketError { get; set; }

    /// <summary>
    /// Adds a flow to be monitored. Creates socket if needed, joins multicast group.
    /// </summary>
    public void AddFlow(FlowSpec spec)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var socketKey = new SocketKey(spec.Endpoint.LocalNicIp, spec.Endpoint.Port);

        var managedSocket = _sockets.GetOrAdd(socketKey, key =>
        {
            var socket = CreateAndBindSocket(key.NicIp, key.Port);
            return new ManagedSocket(socket, key.NicIp);
        });

        managedSocket.JoinMulticastGroup(spec.Endpoint.MulticastIp, spec.Key);
    }

    /// <summary>
    /// Starts receiving on all sockets.
    /// </summary>
    public void StartReceiving(CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        foreach (var managedSocket in _sockets.Values)
        {
            managedSocket.StartReceiving(ct, OnPacketReceived, OnSocketError);
        }
    }

    /// <summary>
    /// Stops all sockets and leaves all multicast groups.
    /// </summary>
    public void StopAll()
    {
        foreach (var managedSocket in _sockets.Values)
        {
            managedSocket.Stop();
        }
    }

    /// <summary>
    /// Disposes all sockets and clears state.
    /// </summary>
    public void DisposeAllSockets()
    {
        foreach (var managedSocket in _sockets.Values)
        {
            managedSocket.Dispose();
        }
        _sockets.Clear();
    }

    /// <summary>
    /// Creates and binds an IPv4 UDP socket for multicast reception.
    /// IPv6 is not supported - uses AddressFamily.InterNetwork exclusively.
    /// </summary>
    private static Socket CreateAndBindSocket(string nicIp, int port)
    {
        // IPv4 only - AddressFamily.InterNetwork ensures no IPv6 support
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);

        try
        {
            // Enable address reuse (required for multiple listeners on same port)
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);

            // Set receive buffer size for high-volume traffic
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReceiveBuffer, ReceiveBufferSize);

            // Enable IP_PKTINFO to receive destination address in control messages
            // This is critical for demultiplexing packets to correct flows by destination multicast IP
            // Uses SocketOptionLevel.IP (IPv4) - not SocketOptionLevel.IPv6
            socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.PacketInformation, true);

            // Bind to the port on any IPv4 address
            socket.Bind(new IPEndPoint(IPAddress.Any, port));

            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        DisposeAllSockets();
    }

    /// <summary>
    /// Encapsulates a single IPv4 socket with multiple multicast memberships.
    /// IPv6 is not supported.
    /// </summary>
    private sealed class ManagedSocket : IDisposable
    {
        private readonly Socket _socket;
        private readonly string _nicIp;
        private readonly IPAddress _nicAddress;
        private readonly ConcurrentDictionary<IPAddress, FlowKey> _multicastToFlow = new(); // MulticastIP -> FlowKey
        private readonly List<IPAddress> _joinedGroups = new();
        private readonly object _lock = new();
        private bool _receiving;
        private bool _disposed;

        public ManagedSocket(Socket socket, string nicIp)
        {
            _socket = socket;
            _nicIp = nicIp;
            _nicAddress = IPAddress.Parse(nicIp);
        }

        /// <summary>
        /// Joins an IPv4 multicast group. IPv6 is not supported.
        /// </summary>
        public void JoinMulticastGroup(string multicastIp, FlowKey flowKey)
        {
            lock (_lock)
            {
                if (_disposed) return;

                // Parse once and use for both mapping and join
                var groupAddress = IPAddress.Parse(multicastIp);

                // Register the mapping using IPAddress directly (no string allocation on lookup)
                _multicastToFlow[groupAddress] = flowKey;

                // Join the multicast group if not already joined
                // Uses MulticastOption (IPv4) - not IPv6MulticastOption
                if (!_joinedGroups.Contains(groupAddress))
                {
                    var option = new MulticastOption(groupAddress, _nicAddress);
                    _socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, option);
                    _joinedGroups.Add(groupAddress);
                }
            }
        }

        public void StartReceiving(CancellationToken ct,
            Action<FlowKey, int, DateTimeOffset, ReadOnlyMemory<byte>>? onPacketReceived,
            Action<FlowKey?, Exception>? onSocketError)
        {
            lock (_lock)
            {
                if (_receiving || _disposed) return;
                _receiving = true;
            }

            _ = ReceiveLoopAsync(ct, onPacketReceived, onSocketError);
        }

        public void Stop()
        {
            lock (_lock)
            {
                _receiving = false;
            }
        }

        /// <summary>
        /// Async receive loop for IPv4 multicast packets.
        /// </summary>
        private async Task ReceiveLoopAsync(CancellationToken ct,
            Action<FlowKey, int, DateTimeOffset, ReadOnlyMemory<byte>>? onPacketReceived,
            Action<FlowKey?, Exception>? onSocketError)
        {
            var buffer = ArrayPool<byte>.Shared.Rent(MaxDatagramSize);

            try
            {
                var memory = new Memory<byte>(buffer, 0, MaxDatagramSize);
                // IPv4 endpoint only
                var remoteEndpoint = new IPEndPoint(IPAddress.Any, 0);

                while (!ct.IsCancellationRequested)
                {
                    bool isReceiving;
                    lock (_lock)
                    {
                        isReceiving = _receiving && !_disposed;
                    }
                    if (!isReceiving) break;

                    try
                    {
                        // Use ReceiveMessageFromAsync to get IPPacketInformation
                        // This allows us to identify the destination multicast IP for proper demux
                        var result = await _socket.ReceiveMessageFromAsync(
                            memory,
                            SocketFlags.None,
                            remoteEndpoint,
                            ct
                        ).ConfigureAwait(false);

                        var bytesReceived = result.ReceivedBytes;
                        if (bytesReceived > 0 && onPacketReceived is not null)
                        {
                            var timestamp = DateTimeOffset.UtcNow;

                            // Extract destination IP from IPPacketInformation (no allocation)
                            // For multicast, this is the multicast group address the packet was sent to
                            var destIp = result.PacketInformation.Address;

                            // Route to the correct flow based on destination multicast IP
                            // IPAddress.Equals/GetHashCode compare by value, so lookup works correctly
                            if (_multicastToFlow.TryGetValue(destIp, out var flowKey))
                            {
                                onPacketReceived(flowKey, bytesReceived, timestamp, memory.Slice(0, bytesReceived));
                            }
                            // If no matching flow found, packet is dropped (should not happen with proper config)
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (SocketException ex) when (ex.SocketErrorCode == SocketError.Interrupted)
                    {
                        break;
                    }
                    catch (ObjectDisposedException)
                    {
                        break;
                    }
                    catch (SocketException ex)
                    {
                        // Socket error - stop receiving but report it first
                        onSocketError?.Invoke(null, ex);
                        break;
                    }
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                _receiving = false;
            }

            // Leave all multicast groups
            foreach (var group in _joinedGroups)
            {
                try
                {
                    var option = new MulticastOption(group, _nicAddress);
                    _socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.DropMembership, option);
                }
                catch
                {
                    // Ignore errors during cleanup
                }
            }

            try
            {
                _socket.Close();
                _socket.Dispose();
            }
            catch
            {
                // Ignore errors during cleanup
            }
        }
    }
}
