# Zapdos v2 - Referência Técnica do Código

**Versão**: 2.2.0
**Data**: 2026-01-28
**Público-alvo**: Desenvolvedores, Arquitetos de Software

---

## 📑 Índice

1. [Estrutura do Projeto](#1-estrutura-do-projeto)
2. [Zapdos.Core - Business Logic](#2-zapdoscore---business-logic)
3. [Zapdos (WPF) - User Interface](#3-zapdos-wpf---user-interface)
4. [Alocações de Recursos](#4-alocações-de-recursos)
5. [Fluxos de Execução](#5-fluxos-de-execução)
6. [Padrões de Design](#6-padrões-de-design)
7. [Thread Safety](#7-thread-safety)
8. [Performance e Otimizações](#8-performance-e-otimizações)

---

## 1. Estrutura do Projeto

### 1.1 Hierarquia de Diretórios

```
zapdosv2/
├── Zapdos.Core/                          # Class Library (.NET 8.0)
│   ├── Config/                           # Configuração e logging
│   │   ├── FileLogger.cs                 # Logger thread-safe
│   │   ├── YamlConfigLoader.cs           # Parser YAML seguro
│   │   └── ExchangeConfigModels.cs       # DTOs de configuração
│   └── Runtime/Multicast/                # Runtime de multicast
│       ├── MulticastRuntime.cs           # Gerenciador de flows
│       ├── SocketManager.cs              # Pooling de sockets
│       ├── MulticastFlowListener.cs      # Listener por flow
│       ├── MetricsWindow.cs              # Janela deslizante de métricas
│       └── FlowModels.cs                 # DTOs de runtime
│
├── src/                                  # WPF Application (.NET 8.0-windows)
│   ├── App.xaml / App.xaml.cs            # Application entry point
│   ├── MainWindow.xaml / .cs             # Janela principal
│   ├── ExchangeWindow.xaml / .cs         # Janela de exchange
│   ├── ViewModels/                       # MVVM ViewModels
│   │   ├── ViewModelBase.cs              # Base class + Commands
│   │   ├── SenderViewModel.cs            # ViewModel do Sender
│   │   ├── ExchangeViewModel.cs          # ViewModel do Receiver
│   │   └── ExchangeUIModels.cs           # Models de UI
│   ├── Modules/MulticastSender/
│   │   └── MulticastTester.cs            # Lógica de envio
│   ├── Converters/
│   │   └── InverseBoolToVisibilityConverter.cs
│   └── ValueConverters.cs                # Conversores XAML
│
├── exchanges/                            # Arquivos YAML de configuração
│   ├── B3/
│   │   └── B3_UMDF.yaml
│   └── CME/
│       └── CME_MDP3.yaml
│
└── docs/                                 # Documentação
    ├── README.md                         # Índice de documentação
    ├── QA-DOCUMENTATION.md               # Guia de QA
    ├── ARCHITECTURE.md                   # Arquitetura técnica
    ├── RELEASE-NOTES-v2.2.0.md           # Release notes
    ├── QA-VALIDATION-CHECKLIST.md        # Checklist de testes
    └── CODE-REFERENCE.md                 # Este documento
```

### 1.2 Projetos e Dependências

```
Zapdos.csproj (WPF App)
  └─> Zapdos.Core.csproj (Class Library)

Zapdos.Tests.csproj (xUnit Tests)
  └─> Zapdos.Core.csproj
```

**Dependências NuGet**:
- Nenhuma (projeto usa apenas .NET 8.0 SDK)

---

## 2. Zapdos.Core - Business Logic

### 2.1 Config/FileLogger.cs

**Responsabilidade**: Logging assíncrono thread-safe para runtime errors.

#### Classe: `FileLogger` (static)

**Padrão**: Producer-Consumer Pattern com `BlockingCollection<T>`

**Campos Privados**:
```csharp
private const long MaxFileSizeBytes = 10 * 1024 * 1024; // 10 MB
private const int MaxLogFiles = 5;

private static readonly object _logLock = new object();
private static readonly BlockingCollection<string> _logQueue = new(1000);
private static readonly CancellationTokenSource _cts = new();
private static readonly Task _writerTask;
```

**Alocações**:
- **BlockingCollection**: Queue com capacidade de 1000 mensagens
- **Background Thread**: 1 thread dedicado para processar a fila (`_writerTask`)
- **Disk I/O**: Writes síncronos em `lock`, mas non-blocking para producers

**Métodos Principais**:

##### `Log(string message)`
```csharp
public static void Log(string message)
{
    var logEntry = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} | {message}";

    // Try non-blocking add (100ms timeout)
    if (!_logQueue.TryAdd(logEntry, 100))
    {
        // Fallback: sync write if queue is full
        lock (_logLock)
        {
            File.AppendAllText(LogPath, logEntry + Environment.NewLine);
        }
    }
}
```

**Fluxo**:
1. Producer (qualquer thread) chama `Log(message)`
2. Tenta adicionar à fila (timeout 100ms)
3. Se fila cheia → fallback para escrita síncrona com lock
4. Consumer (background thread) processa fila:
   - `GetConsumingEnumerable(_cts.Token)` → blocking wait
   - `File.AppendAllText` com lock
   - A cada 100 escritas → `CheckAndRotateLog()`

##### `Shutdown()`
```csharp
public static void Shutdown()
{
    try
    {
        _logQueue.CompleteAdding();  // Impede novos adds
        _cts.Cancel();               // Sinaliza cancellation
        _writerTask.Wait(TimeSpan.FromSeconds(5)); // Flush
    }
    catch { }
}
```

**Chamado por**: `App.OnApplicationExit()`

##### `CheckAndRotateLog()`
```csharp
private static void CheckAndRotateLog()
{
    lock (_logLock)
    {
        if (fileInfo.Length < MaxFileSizeBytes)
            return;

        // Rotate: filelog.txt → filelog_YYYYMMDD_HHmmss.txt
        File.Move(LogPath, archivePath);

        // Cleanup old archives (keep only 5)
        var archives = Directory.GetFiles(baseDir, "filelog_*.txt")
            .OrderByDescending(f => f)
            .Skip(MaxLogFiles - 1);

        foreach (var oldFile in archives)
            File.Delete(oldFile);
    }
}
```

**Thread Safety**: ✅
- Queue: `BlockingCollection` é thread-safe
- File I/O: Protegido por `_logLock`
- Shutdown: Coordenado via `CompleteAdding()` + `CancellationToken`

---

### 2.2 Config/YamlConfigLoader.cs

**Responsabilidade**: Parse de arquivos YAML com validações de segurança.

#### Classe: `YamlConfigLoader` (static)

**Padrão**: Static Utility Class

**Validações de Segurança**:

##### 1. Path Traversal Prevention
```csharp
var fullPath = Path.GetFullPath(filePath);
var baseDir = Path.GetFullPath(GetExchangesFolder());

if (!fullPath.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase))
    throw new UnauthorizedAccessException("...");
```

##### 2. Symlink Detection
```csharp
var fileInfo = new FileInfo(fullPath);
if ((fileInfo.Attributes & FileAttributes.ReparsePoint) != 0)
    throw new UnauthorizedAccessException("Symbolic links not allowed");
```

##### 3. DoS Protection
```csharp
const long MaxFileSizeBytes = 5 * 1024 * 1024;   // 5 MB
const int MaxLineCount = 50000;
const int MaxIndentLevel = 20;
const int MaxChannelsPerExchange = 1000;
```

**Métodos Principais**:

##### `LoadFromFile(string filePath)` → `ExchangeConfig`
```csharp
public static ExchangeConfig LoadFromFile(string filePath)
{
    // 1. Canonicalize paths
    // 2. Validate containment in exchanges/ folder
    // 3. Validate extension (.yaml, .yml)
    // 4. Block symlinks
    // 5. File size limit check
    // 6. Line count limit check

    var lines = File.ReadAllLines(fullPath);
    return ParseYaml(lines);
}
```

##### `ParseYaml(string[] lines)` → `ExchangeConfig`

**Algoritmo de Parsing**:
```
exchange: B3
channels:
  "Canal 1":              # indent 2
    Incremental:          # indent 4
      multicast_ip: ...   # indent 6
      port: ...

Estado da máquina:
- indent 0: exchange name ou "channels:"
- indent 2: "Canal N:" (channel name)
- indent 4: "FlowType:" (Incremental, Snapshot, etc.)
- indent 6: multicast_ip, port
```

**Estrutura de dados construída**:
```csharp
ExchangeConfig
{
    Exchange: "B3",
    Channels: {
        "Canal 1": ChannelFlows {
            "Incremental": FlowEndpointConfig { MulticastIp: "239.1.1.1", Port: 5000 },
            "Snapshot": FlowEndpointConfig { ... }
        }
    }
}
```

**Thread Safety**: ⚠️ Não necessária (parsing é síncrono, chamado antes de threads serem criadas)

---

### 2.3 Config/ExchangeConfigModels.cs

**Responsabilidade**: DTOs para configuração de exchanges.

#### Classes:

##### `ExchangeConfig`
```csharp
public sealed class ExchangeConfig
{
    public string Exchange { get; set; }
    public bool IsManualMode { get; set; }
    public Dictionary<string, ChannelFlows> Channels { get; set; }

    public IReadOnlyList<string> GetSortedChannelNames();
    public IReadOnlyList<string> GetAllFlowTypes();
}
```

##### `ChannelFlows : Dictionary<string, FlowEndpointConfig>`
```csharp
public sealed class ChannelFlows : Dictionary<string, FlowEndpointConfig>
{
    public FlowEndpointConfig? GetFlowByType(string flowType);
    public IEnumerable<(string FlowType, FlowEndpointConfig)> GetAllFlows();
}
```

##### `FlowEndpointConfig`
```csharp
public sealed class FlowEndpointConfig
{
    public string MulticastIp { get; set; }
    public int Port { get; set; }

    // Valida IPv4 multicast range (224-239)
    public bool IsValid();
}
```

**Validação IPv4 Multicast**:
```csharp
public bool IsValid()
{
    if (!IPAddress.TryParse(MulticastIp, out var addr))
        return false;

    // Reject IPv6
    if (addr.AddressFamily != AddressFamily.InterNetwork)
        return false;

    // Validate multicast range: 224.0.0.0 - 239.255.255.255
    var bytes = addr.GetAddressBytes();
    return bytes[0] >= 224 && bytes[0] <= 239;
}
```

---

### 2.4 Runtime/Multicast/FlowModels.cs

**Responsabilidade**: DTOs para runtime de multicast.

#### Structs (Value Types):

##### `FlowKey`
```csharp
public readonly record struct FlowKey(
    string ExchangeName,
    int ChannelId,
    string FlowType
);
```

**Identificador único** de um flow: `B3_1_Incremental`

##### `FlowEndpoint`
```csharp
public readonly record struct FlowEndpoint(
    string MulticastIp,  // 239.x.x.x
    int Port,
    string LocalNicIp    // IP da NIC local
);
```

##### `FlowSpec`
```csharp
public readonly record struct FlowSpec(
    FlowKey Key,
    FlowEndpoint Endpoint
);
```

Combinação de **identidade** + **configuração de rede**.

##### `SocketKey`
```csharp
public readonly record struct SocketKey(string NicIp, int Port);
```

**Chave para pooling de sockets**: 1 socket por `(NIC, Porta)`.

#### Enums:

##### `FlowStatus`
```csharp
public enum FlowStatus
{
    Stopped,
    Running,
    Error
}
```

#### Record Structs:

##### `FlowMetricsSnapshot`
```csharp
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
```

**Snapshot imutável** para consumo da UI (thread-safe read).

#### Static Class: `MulticastValidation`

##### `IsValidMulticastIp(string ip)` → `bool`
```csharp
public static bool IsValidMulticastIp(string ip)
{
    if (!IPAddress.TryParse(ip, out var addr))
        return false;

    // IPv4 only
    if (addr.AddressFamily != AddressFamily.InterNetwork)
        return false;

    // Validate multicast range
    var bytes = addr.GetAddressBytes();
    return bytes[0] >= 224 && bytes[0] <= 239;
}
```

---

### 2.5 Runtime/Multicast/MetricsWindow.cs

**Responsabilidade**: Janela deslizante para cálculo de bytes/sec e packets/sec.

#### Classe: `MetricsWindow`

**Padrão**: Sliding Window com Fixed-Size Circular Buffer

**Estrutura de Dados**:
```csharp
private const int BucketCount = 5;           // 5 buckets
private const int BucketDurationMs = 100;    // 100ms each
private const int WindowDurationMs = 500;    // Total: 500ms

private readonly long[] _bucketBytes = new long[BucketCount];
private readonly long[] _bucketPackets = new long[BucketCount];
private readonly long[] _bucketTimestamps = new long[BucketCount]; // Ticks

private long _packetsTotal;
private DateTimeOffset? _lastPacketTimestamp;
private long _lastSeqNumber;
```

**Alocações**:
- **3 arrays de 5 elementos** (15 longs = 120 bytes)
- **Sem alocações dinâmicas** no hot path (zero-allocation)

**Algoritmo de Bucket Rotation**:
```csharp
private static int GetBucketIndex(long ticks)
{
    var ms = ticks / TimeSpan.TicksPerMillisecond;
    return (int)((ms / BucketDurationMs) % BucketCount);
}
```

**Exemplo**:
- Timestamp: `14:32:10.123` → `1234567890123 ms`
- Bucket index: `(1234567890123 / 100) % 5 = 3`

**Métodos Principais**:

##### `RecordPacket(int byteCount, DateTimeOffset timestamp, long? seqNumber)`
```csharp
public void RecordPacket(int byteCount, DateTimeOffset timestamp, long? seqNumber = null)
{
    var ticksNow = timestamp.UtcTicks;
    var bucketIndex = GetBucketIndex(ticksNow);

    lock (_lock)
    {
        var bucketTicks = _bucketTimestamps[bucketIndex];
        var msDiff = (ticksNow - bucketTicks) / TimeSpan.TicksPerMillisecond;

        if (msDiff >= BucketDurationMs)
        {
            // Bucket stale → reset
            _bucketBytes[bucketIndex] = byteCount;
            _bucketPackets[bucketIndex] = 1;
            _bucketTimestamps[bucketIndex] = ticksNow;
        }
        else
        {
            // Bucket current → accumulate
            _bucketBytes[bucketIndex] += byteCount;
            _bucketPackets[bucketIndex]++;
        }

        _packetsTotal++;
        _lastPacketTimestamp = timestamp;
        if (seqNumber.HasValue)
            _lastSeqNumber = seqNumber.Value;
    }
}
```

##### `GetBytesPerSecond()` → `double`
```csharp
public double GetBytesPerSecond()
{
    var now = _timeProvider.GetUtcNow().UtcTicks;
    long totalBytes = 0;
    long oldestBucketTicks = long.MaxValue;
    long newestBucketTicks = 0;
    int activeBuckets = 0;

    lock (_lock)
    {
        for (int i = 0; i < BucketCount; i++)
        {
            var age = (now - _bucketTimestamps[i]) / TimeSpan.TicksPerMillisecond;
            if (age < WindowDurationMs)
            {
                totalBytes += _bucketBytes[i];
                activeBuckets++;
                oldestBucketTicks = Math.Min(oldestBucketTicks, _bucketTimestamps[i]);
                newestBucketTicks = Math.Max(newestBucketTicks, _bucketTimestamps[i]);
            }
        }
    }

    if (activeBuckets == 0)
        return 0.0;

    var actualWindowMs = (newestBucketTicks - oldestBucketTicks) / TimeSpan.TicksPerMillisecond;
    actualWindowMs += BucketDurationMs;
    actualWindowMs = Math.Max(actualWindowMs, BucketDurationMs);

    return totalBytes / (actualWindowMs / 1000.0);
}
```

**Algoritmo**:
1. Iterar buckets e somar apenas os que estão dentro da janela (age < 500ms)
2. Calcular tempo real coberto: `(newest - oldest) + bucketDuration`
3. Taxa = `totalBytes / (actualWindowMs / 1000.0)`

**Thread Safety**: ✅ Protegido por `lock (_lock)`

---

### 2.6 Runtime/Multicast/MulticastFlowListener.cs

**Responsabilidade**: Listener para um único flow, rastreando métricas.

#### Classe: `MulticastFlowListener : IDisposable`

**Campos Privados**:
```csharp
private readonly FlowSpec _spec;
private readonly MetricsWindow _metrics;
private readonly object _stateLock = new();

private FlowStatus _status = FlowStatus.Stopped;
private string? _error;
private bool _disposed;
```

**Métodos Principais**:

##### `Start()`
```csharp
public void Start()
{
    var (isValid, validationError) = MulticastValidation.ValidateFlowSpec(_spec);
    if (!isValid)
    {
        SetError(validationError!);
        return;
    }

    SetStatus(FlowStatus.Running);
}
```

##### `RecordPacket(int byteCount, DateTimeOffset timestamp, ReadOnlyMemory<byte> payload)`
```csharp
public void RecordPacket(int byteCount, DateTimeOffset timestamp, ReadOnlyMemory<byte> payload = default)
{
    if (_disposed) return;

    long? seqNumber = null;

    // Parse sequence number from payload
    if (!payload.IsEmpty)
    {
        try
        {
            int len = Math.Min(payload.Length, 64);
            var span = payload.Span.Slice(0, len);

            // Check for "SEQ:" (ASCII: S=83, E=69, Q=81, :=58)
            if (len > 4 && span[0] == 83 && span[1] == 69 && span[2] == 81 && span[3] == 58)
            {
                string header = Encoding.ASCII.GetString(span);
                int bufEnd = header.IndexOf(" - ", StringComparison.Ordinal);
                if (bufEnd > 4)
                {
                    var numPart = header.Substring(4, bufEnd - 4);
                    if (long.TryParse(numPart, out long parsedSeq))
                    {
                        seqNumber = parsedSeq;
                    }
                }
            }
        }
        catch { }
    }

    lock (_stateLock)
    {
        if (_status == FlowStatus.Running)
        {
            _metrics.RecordPacket(byteCount, timestamp, seqNumber);
        }
    }
}
```

**Otimização**: Parse apenas primeiros 64 bytes do payload para extrair "SEQ:123".

##### `GetSnapshot()` → `FlowMetricsSnapshot`
```csharp
public FlowMetricsSnapshot GetSnapshot()
{
    lock (_stateLock)
    {
        return new FlowMetricsSnapshot(
            Key: _spec.Key,
            BytesPerSecond: _metrics.GetBytesPerSecond(),
            PacketsPerSecond: _metrics.GetPacketsPerSecond(),
            PacketsTotal: _metrics.GetPacketsTotal(),
            LastPacketTimestampUtc: _metrics.GetLastPacketTimestamp(),
            LastSeqNumber: _metrics.GetLastSeqNumber(),
            Status: _status,
            Error: _error
        );
    }
}
```

**Thread Safety**: ✅ Protegido por `lock (_stateLock)` para estado + `MetricsWindow` lock interno

---

### 2.7 Runtime/Multicast/SocketManager.cs

**Responsabilidade**: Gerenciamento de sockets compartilhados (pooling).

#### Classe: `SocketManager : IDisposable`

**Padrão**: Object Pool + IP_PKTINFO Demultiplexing

**Estrutura de Dados**:
```csharp
private const int ReceiveBufferSize = 8 * 1024 * 1024;  // 8 MB
private const int MaxDatagramSize = 65535;

private readonly ConcurrentDictionary<SocketKey, ManagedSocket> _sockets = new();
```

**Alocações**:
- **1 socket por `(NIC, Port)`** (não 1 por flow)
- **8 MB buffer por socket** (configurado no SO)
- **ArrayPool para receive buffer** (zero-allocation)

**Métodos Principais**:

##### `AddFlow(FlowSpec spec)`
```csharp
public void AddFlow(FlowSpec spec)
{
    var socketKey = new SocketKey(spec.Endpoint.LocalNicIp, spec.Endpoint.Port);

    var managedSocket = _sockets.GetOrAdd(socketKey, key =>
    {
        var socket = CreateAndBindSocket(key.NicIp, key.Port);
        return new ManagedSocket(socket, key.NicIp);
    });

    managedSocket.JoinMulticastGroup(spec.Endpoint.MulticastIp, spec.Key);
}
```

**Otimização**: Socket é criado apenas se não existir para a chave `(NIC, Port)`.

##### `CreateAndBindSocket(string nicIp, int port)` → `Socket`
```csharp
private static Socket CreateAndBindSocket(string nicIp, int port)
{
    var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);

    socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
    socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReceiveBuffer, 8MB);

    // CRITICAL: Enable IP_PKTINFO for destination address demux
    socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.PacketInformation, true);

    socket.Bind(new IPEndPoint(IPAddress.Any, port));
    return socket;
}
```

**IP_PKTINFO**: Retorna destination IP no `ReceiveMessageFromAsync` → usado para demux.

##### `StartReceiving(CancellationToken ct)`
```csharp
public void StartReceiving(CancellationToken ct)
{
    foreach (var managedSocket in _sockets.Values)
    {
        managedSocket.StartReceiving(ct, OnPacketReceived, OnSocketError);
    }
}
```

---

#### Classe Interna: `ManagedSocket : IDisposable`

**Responsabilidade**: Encapsula 1 socket + múltiplos multicast groups.

**Campos Privados**:
```csharp
private readonly Socket _socket;
private readonly string _nicIp;
private readonly IPAddress _nicAddress;
private readonly ConcurrentDictionary<IPAddress, FlowKey> _multicastToFlow = new();
private readonly List<IPAddress> _joinedGroups = new();
private readonly object _lock = new();
private bool _receiving;
```

**Mapeamento**:
- `_multicastToFlow`: `239.1.1.1 → FlowKey("B3", 1, "Incremental")`
- `_joinedGroups`: Lista de grupos multicast já joined

##### `JoinMulticastGroup(string multicastIp, FlowKey flowKey)`
```csharp
public void JoinMulticastGroup(string multicastIp, FlowKey flowKey)
{
    lock (_lock)
    {
        var groupAddress = IPAddress.Parse(multicastIp);

        // Register mapping
        _multicastToFlow[groupAddress] = flowKey;

        // Join multicast group if not already joined
        if (!_joinedGroups.Contains(groupAddress))
        {
            var option = new MulticastOption(groupAddress, _nicAddress);
            _socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, option);
            _joinedGroups.Add(groupAddress);
        }
    }
}
```

##### `ReceiveLoopAsync(...)` (private)
```csharp
private async Task ReceiveLoopAsync(CancellationToken ct, ...)
{
    var buffer = ArrayPool<byte>.Shared.Rent(MaxDatagramSize);

    try
    {
        var memory = new Memory<byte>(buffer, 0, MaxDatagramSize);
        var remoteEndpoint = new IPEndPoint(IPAddress.Any, 0);

        while (!ct.IsCancellationRequested && _receiving)
        {
            // Receive with IP_PKTINFO
            var result = await _socket.ReceiveMessageFromAsync(
                memory,
                SocketFlags.None,
                remoteEndpoint,
                ct
            );

            var bytesReceived = result.ReceivedBytes;
            if (bytesReceived > 0)
            {
                var timestamp = DateTimeOffset.UtcNow;

                // Extract destination IP (multicast group)
                var destIp = result.PacketInformation.Address;

                // Route to correct flow
                if (_multicastToFlow.TryGetValue(destIp, out var flowKey))
                {
                    onPacketReceived(flowKey, bytesReceived, timestamp, memory.Slice(0, bytesReceived));
                }
            }
        }
    }
    finally
    {
        ArrayPool<byte>.Shared.Return(buffer);
    }
}
```

**Demultiplexing**:
1. Socket recebe pacote de **qualquer grupo multicast**
2. `result.PacketInformation.Address` retorna o **destination IP** (grupo multicast)
3. Lookup `_multicastToFlow[destIp]` → encontra o `FlowKey` correto
4. Callback `onPacketReceived(flowKey, ...)` roteia para o flow listener

**Thread Safety**: ✅
- `_sockets`: `ConcurrentDictionary`
- `_multicastToFlow`: `ConcurrentDictionary`
- Multicast membership: Protegido por `lock (_lock)`

---

### 2.8 Runtime/Multicast/MulticastRuntime.cs

**Responsabilidade**: Gerenciador de alto nível para múltiplos flows.

#### Classe: `MulticastRuntime : IDisposable`

**Campos Privados**:
```csharp
private readonly ConcurrentDictionary<FlowKey, MulticastFlowListener> _listeners = new();
private readonly object _lifecycleLock = new();

private SocketManager? _socketManager;
private CancellationTokenSource? _cts;
private bool _disposed;
```

**Métodos Principais**:

##### `StartAsync(IEnumerable<FlowSpec> flows, CancellationToken ct)`
```csharp
public Task StartAsync(IEnumerable<FlowSpec> flows, CancellationToken ct = default)
{
    lock (_lifecycleLock)
    {
        if (_cts is not null)
            throw new InvalidOperationException("Runtime already running");

        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
    }

    // Dispose previous socket manager
    _socketManager?.Dispose();
    _socketManager = new SocketManager();

    // Create listeners for each flow
    foreach (var spec in flows)
    {
        var listener = _listeners.GetOrAdd(spec.Key, _ => new MulticastFlowListener(spec));
        listener.ResetMetrics();
        listener.Start();

        // Add flow to socket manager
        _socketManager.AddFlow(spec);
    }

    // Set up packet routing callback
    _socketManager.OnPacketReceived = (flowKey, byteCount, timestamp, payload) =>
    {
        if (_listeners.TryGetValue(flowKey, out var listener))
        {
            listener.RecordPacket(byteCount, timestamp, payload);
        }
    };

    // Set up error callback
    _socketManager.OnSocketError = (flowKey, ex) =>
    {
        OnRuntimeError?.Invoke(this, ex);
    };

    // Start receiving packets
    _socketManager.StartReceiving(_cts.Token);

    return Task.CompletedTask;
}
```

**Fluxo**:
1. Cria `SocketManager`
2. Para cada `FlowSpec`:
   - Cria/reutiliza `MulticastFlowListener`
   - Reseta métricas
   - Adiciona flow ao `SocketManager` (join multicast group)
3. Configura callback de packet routing
4. Inicia receive loops

##### `StopAsync()`
```csharp
public async Task StopAsync()
{
    CancellationTokenSource? cts;
    SocketManager? socketManager;

    lock (_lifecycleLock)
    {
        cts = _cts;
        _cts = null;
        socketManager = _socketManager;
        _socketManager = null;
    }

    // Signal cancellation
    if (cts is not null)
    {
        await cts.CancelAsync();
        cts.Dispose();
    }

    // Stop socket manager
    socketManager?.StopAll();
    socketManager?.Dispose();

    // Mark all listeners as stopped (metrics preserved)
    foreach (var listener in _listeners.Values)
    {
        listener.Stop();
    }
}
```

##### `GetAllSnapshots()` → `IReadOnlyList<FlowMetricsSnapshot>`
```csharp
public IReadOnlyList<FlowMetricsSnapshot> GetAllSnapshots()
{
    var snapshots = new List<FlowMetricsSnapshot>(_listeners.Count);

    foreach (var listener in _listeners.Values)
    {
        snapshots.Add(listener.GetSnapshot());
    }

    return snapshots;
}
```

**Chamado por**: `ExchangeViewModel.OnMetricsTick()` a cada 100ms

**Thread Safety**: ✅
- `_listeners`: `ConcurrentDictionary`
- Lifecycle: Protegido por `_lifecycleLock`

---

## 3. Zapdos (WPF) - User Interface

### 3.1 App.xaml.cs

**Responsabilidade**: Entry point da aplicação WPF.

#### Classe: `App : Application`

**Hooks de Exceções Globais**:
```csharp
public App()
{
    // Unhandled exceptions
    AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

    // Dispatcher exceptions (UI thread)
    DispatcherUnhandledException += OnDispatcherUnhandledException;

    // Task exceptions
    TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

    // Graceful shutdown
    Exit += OnApplicationExit;
}
```

**Shutdown Hook**:
```csharp
private void OnApplicationExit(object sender, ExitEventArgs e)
{
    FileLogger.Shutdown();  // Flush pending logs
}
```

**Importância**: Garante que logs sejam flushed antes do processo terminar.

---

### 3.2 ViewModels/ViewModelBase.cs

**Responsabilidade**: Base class para ViewModels + implementação de commands.

#### Classe: `ViewModelBase : INotifyPropertyChanged`

```csharp
public abstract class ViewModelBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}
```

**Padrão**: MVVM Property Change Notification

#### Classe: `RelayCommand : ICommand`

```csharp
public class RelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;

    public void Execute(object? parameter) => _execute();

    public void RaiseCanExecuteChanged()
    {
        CommandManager.InvalidateRequerySuggested();
    }
}
```

#### Classe: `AsyncRelayCommand : ICommand`

```csharp
public class AsyncRelayCommand : ICommand
{
    private readonly Func<Task> _execute;
    private readonly Func<bool>? _canExecute;
    private bool _isExecuting;

    public bool CanExecute(object? parameter) => !_isExecuting && (_canExecute?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        if (_isExecuting) return;

        _isExecuting = true;
        RaiseCanExecuteChanged();

        try
        {
            await _execute();
        }
        catch (Exception ex)
        {
            FileLogger.Log($"AsyncRelayCommand EXCEPTION: {ex}");
            MessageBox.Show($"Erro: {ex.Message}");
        }
        finally
        {
            _isExecuting = false;
            RaiseCanExecuteChanged();
        }
    }
}
```

**Proteção**: `_isExecuting` impede múltiplas execuções simultâneas.

---

### 3.3 ViewModels/ExchangeViewModel.cs

**Responsabilidade**: ViewModel para a janela de monitoramento de exchange.

#### Classe: `ExchangeViewModel : ViewModelBase, IDisposable`

**Campos Privados**:
```csharp
private readonly ExchangeConfig _config;
private MulticastRuntime _runtime;
private DispatcherTimer _metricsTimer;
private readonly Dictionary<string, ChannelContainer> _channelContainers = new();
private readonly List<string> _flowTypes;

private string _interfaceIpAddress = "";
private bool _isRunning;
```

**Propriedades Públicas**:
```csharp
public ObservableCollection<ChannelItem> Channels { get; }         // Canal selection
public ObservableCollection<ChannelRow> ChannelRows { get; }       // 2-column layout
public ObservableCollection<GlobalFlowToggle> GlobalFlowToggles { get; }

public ICommand StartCommand { get; }
public ICommand StopCommand { get; }
public SenderViewModel SenderViewModel { get; }
```

**Construtor**:
```csharp
public ExchangeViewModel(string configFilePath)
{
    _config = YamlConfigLoader.LoadFromFile(configFilePath);
    _flowTypes = _config.GetAllFlowTypes().ToList();

    _runtime = new MulticastRuntime();
    _runtime.OnRuntimeError += (s, ex) =>
    {
        Application.Current.Dispatcher.InvokeAsync(async () =>
        {
            if (IsRunning)
            {
                await ExecuteStop();
                MessageBox.Show($"Erro crítico: {ex.Message}");
            }
        });
    };

    SenderViewModel = new SenderViewModel(() => InterfaceIpAddress);

    _metricsTimer = new DispatcherTimer
    {
        Interval = TimeSpan.FromMilliseconds(100) // 10 FPS
    };
    _metricsTimer.Tick += OnMetricsTick;

    LoadGlobalFlowToggles();
    LoadChannels();
}
```

**Métodos Principais**:

##### `ExecuteStart()` → `Task`
```csharp
private async Task ExecuteStart()
{
    if (!IsValidIPv4(InterfaceIpAddress))
    {
        MessageBox.Show("Endereço IPv4 inválido");
        return;
    }

    var flowSpecs = new List<FlowSpec>();

    foreach (var channel in Channels.Where(c => c.IsSelected))
    {
        foreach (var (flowType, endpoint) in _config.Channels[channel.Name].GetAllFlows())
        {
            if (!endpoint.IsValid())
                continue;

            var flowSelection = channel.GetFlow(flowType);
            if (flowSelection == null || !flowSelection.IsSelected)
                continue;

            var flowKey = new FlowKey(_config.Exchange, channel.ChannelNumber, flowType);
            var flowEndpoint = new FlowEndpoint(endpoint.MulticastIp, endpoint.Port, InterfaceIpAddress);
            flowSpecs.Add(new FlowSpec(flowKey, flowEndpoint));
        }
    }

    if (flowSpecs.Count == 0)
    {
        MessageBox.Show("Nenhum flow válido");
        return;
    }

    BuildChannelRows(Channels.Where(c => c.IsSelected).ToList());

    await _runtime.StartAsync(flowSpecs);

    IsRunning = true;
    _metricsTimer.Start();
}
```

##### `OnMetricsTick(object? sender, EventArgs e)`
```csharp
private void OnMetricsTick(object? sender, EventArgs e)
{
    if (!IsRunning) return;

    var snapshots = _runtime.GetAllSnapshots();
    var now = DateTimeOffset.UtcNow;

    foreach (var snapshot in snapshots)
    {
        var channelName = Channels
            .FirstOrDefault(c => c.ChannelNumber == snapshot.Key.ChannelId)?.Name;

        if (!_channelContainers.TryGetValue(channelName, out var container))
            continue;

        var flowDisplay = container.GetFlow(snapshot.Key.FlowType);
        if (flowDisplay == null || !flowDisplay.IsMonitored)
            continue;

        // Update metrics
        flowDisplay.BytesPerSecond = snapshot.BytesPerSecond;
        flowDisplay.PacketsPerSecond = snapshot.PacketsPerSecond;
        flowDisplay.LastSeqNumber = snapshot.LastSeqNumber;
        flowDisplay.LastTimestamp = snapshot.LastPacketTimestampUtc;

        // Determine status
        if (snapshot.Status == FlowStatus.Error)
        {
            flowDisplay.Status = "Erro";
            flowDisplay.IsReceiving = false;
        }
        else if (snapshot.Status == FlowStatus.Running)
        {
            if (snapshot.LastPacketTimestampUtc.HasValue)
            {
                var elapsed = now - snapshot.LastPacketTimestampUtc.Value;
                if (elapsed.TotalSeconds <= 2)
                {
                    flowDisplay.Status = "Recebendo";
                    flowDisplay.IsReceiving = true;
                }
                else
                {
                    flowDisplay.Status = "Sem dados";
                    flowDisplay.IsReceiving = false;
                }
            }
            else
            {
                flowDisplay.Status = "Aguardando";
                flowDisplay.IsReceiving = false;
            }
        }
    }
}
```

**Lógica de Status**:
- **Recebendo**: Último pacote < 2 segundos atrás
- **Sem dados**: Último pacote > 2 segundos atrás
- **Aguardando**: Nunca recebeu pacote
- **Erro**: Erro de validação ou socket

**Thread**: UI thread (Dispatcher timer)

---

### 3.4 ViewModels/SenderViewModel.cs

**Responsabilidade**: ViewModel para envio de testes multicast.

#### Classe: `SenderViewModel : ViewModelBase, IDisposable`

**Campos Privados**:
```csharp
private readonly Func<string> _getInterfaceIp;
private CancellationTokenSource? _cts;
private bool _isSending;

private string _multicastAddress = "";
private string _port = "5000";
private string _durationSeconds = "10";
private string _intervalMs = "1000";
private string _ttl = "1";
private string _packetSize = "512";
```

**Comandos**:
```csharp
public ICommand StartCommand { get; }
public ICommand StopCommand { get; }
public ICommand RequestAdvancedOptionsCommand { get; }
```

**Método Principal**:

##### `ExecuteStart()` → `Task`
```csharp
private async Task ExecuteStart()
{
    var interfaceIp = _getInterfaceIp();

    if (string.IsNullOrWhiteSpace(interfaceIp))
    {
        MessageBox.Show("Informe o IP da interface");
        return;
    }

    if (!int.TryParse(Port, out var port) || port <= 0 || port > 65535)
    {
        MessageBox.Show("Porta inválida");
        return;
    }

    // Parse outros parâmetros...

    _cts = new CancellationTokenSource();
    IsSending = true;

    // Logging estruturado
    FileLogger.LogSection("Sender Start");
    FileLogger.Log($"Interface: {interfaceIp}, Multicast: {MulticastAddress}:{port}, " +
                  $"Duration: {duration}s, Interval: {interval}ms, TTL: {ttl}, PacketSize: {packetSize}");

    var tester = new MulticastTester();
    var progress = new Progress<int>(remaining =>
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            StatusText = $"Enviando... {remaining}s restantes";
        });
    });

    var result = await tester.RunSenderAsync(
        interfaceIp, MulticastAddress, port, duration, interval, ttl, packetSize,
        _cts.Token, progress
    );

    if (result.Success)
    {
        StatusText = $"Completo - {result.PacketsSent} pacotes enviados";
        StatusColor = Brushes.Green;
    }
    else
    {
        StatusText = result.SystemMessage;
        StatusColor = Brushes.Red;

        // Logging de erro
        FileLogger.Log($"[SenderViewModel] Start failed - " +
                      $"Interface: {interfaceIp}, Multicast: {MulticastAddress}:{port}, " +
                      $"Exception: {result.ErrorType}, Message: {result.SystemMessage}");
    }

    IsSending = false;
}
```

**Integração com Logging**: Logs estruturados com contexto completo.

---

### 3.5 Modules/MulticastSender/MulticastTester.cs

**Responsabilidade**: Lógica de envio de pacotes multicast.

#### Classe: `MulticastTester`

**Constantes**:
```csharp
private const int MinIntervalMs = 10;          // Rate limiting
private const int MaxSafePacketSize = 1472;    // MTU warning
```

**Método Principal**:

##### `RunSenderAsync(...)` → `Task<SenderTestResult>`
```csharp
public async Task<SenderTestResult> RunSenderAsync(
    string interfaceIp, string multicastAddress, int port,
    int durationSeconds, int intervalMs = 1000, int ttl = 1, int packetSize = 32,
    CancellationToken ct = default, IProgress<int>? progress = null)
{
    var result = new SenderTestResult { Success = false };
    UdpClient? client = null;

    try
    {
        // 1. Validate interface IP format
        if (!IPAddress.TryParse(interfaceIp, out IPAddress? localAddr))
        {
            result.ErrorType = SenderErrorType.InvalidIPFormat;
            result.SystemMessage = $"'{interfaceIp}' não é um IP válido";
            return result;
        }

        // 2. Validate multicast IP
        if (!IPAddress.TryParse(multicastAddress, out IPAddress? mcastAddr))
        {
            result.ErrorType = SenderErrorType.InvalidIPFormat;
            result.SystemMessage = $"Multicast '{multicastAddress}' inválido";
            return result;
        }

        // 3. Validate IPv4 multicast range (224-239)
        if (mcastAddr.AddressFamily != AddressFamily.InterNetwork)
        {
            result.ErrorType = SenderErrorType.InvalidIPFormat;
            result.SystemMessage = "Apenas endereços IPv4 são suportados";
            return result;
        }

        var addrBytes = mcastAddr.GetAddressBytes();
        if (addrBytes[0] < 224 || addrBytes[0] > 239)
        {
            result.ErrorType = SenderErrorType.InvalidIPFormat;
            result.SystemMessage = $"Endereço '{multicastAddress}' não é multicast. " +
                                  "Range válido: 224.0.0.0 a 239.255.255.255";
            return result;
        }

        // 4. Rate limiting validation
        if (intervalMs < MinIntervalMs)
        {
            result.ErrorType = SenderErrorType.InvalidParameter;
            result.SystemMessage = $"Intervalo mínimo: {MinIntervalMs}ms (máx 100 pps)";
            return result;
        }

        // 5. MTU warning (não bloqueia)
        if (packetSize > MaxSafePacketSize)
        {
            FileLogger.Log($"[MulticastTester] Warning: Packet size {packetSize} exceeds MTU {MaxSafePacketSize}");
        }

        // 6. Bind to interface
        IPEndPoint localEp = new IPEndPoint(localAddr, 0); // Port 0 = any
        client = new UdpClient(localEp);
        client.Ttl = (short)ttl;

        IPEndPoint remoteEp = new IPEndPoint(mcastAddr, port);

        // 7. Send loop
        DateTime endTime = DateTime.Now.AddSeconds(durationSeconds);
        int count = 0;
        byte[] buffer = new byte[Math.Max(packetSize, 1)];

        while (DateTime.Now < endTime && !ct.IsCancellationRequested)
        {
            count++;

            if (progress != null)
            {
                var remaining = (int)Math.Ceiling((endTime - DateTime.Now).TotalSeconds);
                progress.Report(Math.Max(0, remaining));
            }

            // Payload: "SEQ:123 - HH:mm:ss.fff"
            string timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
            string msgText = $"SEQ:{count} - {timestamp}";

            Array.Clear(buffer, 0, buffer.Length); // Zero padding
            Encoding.ASCII.GetBytes(msgText, 0, Math.Min(msgText.Length, buffer.Length), buffer, 0);

            await client.SendAsync(buffer, buffer.Length, remoteEp);

            try
            {
                await Task.Delay(intervalMs, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        result.Success = true;
        result.PacketsSent = count;
        result.LastSeqNumber = count;
    }
    catch (SocketException ex)
    {
        FileLogger.Log($"[MulticastTester] SocketException - Interface: {interfaceIp}, " +
                      $"Multicast: {multicastAddress}:{port}, " +
                      $"Error: {ex.Message}, ErrorCode: {ex.SocketErrorCode}");

        result.ErrorType = SenderErrorType.InterfaceNotFound;
        result.SystemMessage = "Interface não disponível ou sem permissão";
    }
    catch (Exception ex)
    {
        FileLogger.Log($"[MulticastTester] Exception: {ex.GetType().Name}, " +
                      $"Message: {ex.Message}, StackTrace: {ex.StackTrace}");

        result.ErrorType = SenderErrorType.GeneralError;
        result.SystemMessage = "Erro inesperado. Verifique os logs";
    }
    finally
    {
        client?.Close();
        client?.Dispose();
    }

    return result;
}
```

**Validações**:
1. Interface IP format
2. Multicast IP format
3. IPv4 only (rejeita IPv6)
4. Multicast range (224-239)
5. Rate limiting (≥ 10ms)
6. MTU warning (> 1472 bytes)

---

## 4. Alocações de Recursos

### 4.1 Memória

#### FileLogger
- **BlockingCollection**: 1000 × ~100 bytes/mensagem = ~100 KB queue
- **Background Thread**: 1 thread × ~1 MB stack = 1 MB

#### MetricsWindow (por flow)
- **3 arrays × 5 longs**: 15 × 8 bytes = 120 bytes
- **Total para 100 flows**: 100 × 120 bytes = 12 KB

#### SocketManager
- **ManagedSocket buffer**: ArrayPool (65 KB) × num_sockets
- **Exemplo**: 10 sockets = 650 KB buffers

**Total estimado para 100 flows em 10 portas**: ~2 MB

### 4.2 Sockets

#### Sem Pooling
- 100 flows = 100 sockets

#### Com Pooling
- 100 flows em 10 portas = **10 sockets**
- **Economia**: 90%

#### Socket Options
- `ReceiveBuffer`: 8 MB (configurado no SO)
- `ReuseAddress`: true (permite múltiplos binds)
- `PacketInformation`: true (IP_PKTINFO)

### 4.3 Threads

#### FileLogger
- **1 background thread** (ProcessLogQueue)

#### SocketManager
- **1 async task por socket** (ReceiveLoopAsync)
- **10 sockets** = 10 tasks no ThreadPool

#### UI
- **1 Dispatcher thread** (WPF UI thread)
- **DispatcherTimer** (OnMetricsTick): 100ms interval

**Total**: ~12-15 threads ativos

### 4.4 Handles de Arquivo

- `filelog.txt`: 1 handle (aberto em append mode com lock)
- Rotated logs: Nenhum handle (arquivados)

---

## 5. Fluxos de Execução

### 5.1 Startup Flow

```
1. App.ctor()
   └─> Registra global exception handlers
   └─> FileLogger static constructor → inicia background thread

2. MainWindow.xaml
   └─> Lista exchanges disponíveis (YamlConfigLoader.GetAvailableExchanges)

3. User seleciona exchange
   └─> new ExchangeViewModel(configFilePath)
       ├─> YamlConfigLoader.LoadFromFile(configFilePath)
       │   └─> Validações de segurança
       │   └─> ParseYaml()
       │       └─> Constrói ExchangeConfig
       │
       ├─> new MulticastRuntime()
       ├─> new SenderViewModel()
       └─> LoadChannels() → preenche ObservableCollection<ChannelItem>

4. ExchangeWindow.xaml renderiza UI
```

### 5.2 Receiver Start Flow

```
1. User clica "Start"
   └─> ExchangeViewModel.ExecuteStart()
       │
       ├─> Valida InterfaceIpAddress
       │
       ├─> Itera canais selecionados
       │   └─> Constrói List<FlowSpec>
       │
       ├─> MulticastRuntime.StartAsync(flowSpecs)
       │   │
       │   ├─> SocketManager.AddFlow(spec) para cada flow
       │   │   └─> GetOrAdd socket por (NIC, Port)
       │   │       └─> JoinMulticastGroup(multicastIp)
       │   │
       │   ├─> SocketManager.StartReceiving(ct)
       │   │   └─> ManagedSocket.ReceiveLoopAsync() por socket
       │   │       └─> async loop:
       │   │           ├─> ReceiveMessageFromAsync()
       │   │           ├─> Extract destIp from IP_PKTINFO
       │   │           ├─> Lookup _multicastToFlow[destIp] → flowKey
       │   │           └─> Callback OnPacketReceived(flowKey, bytes, timestamp, payload)
       │   │
       │   └─> Callback roteia para MulticastFlowListener.RecordPacket()
       │       └─> MetricsWindow.RecordPacket()
       │           └─> Atualiza buckets
       │
       └─> DispatcherTimer.Start()
           └─> OnMetricsTick() a cada 100ms
               ├─> MulticastRuntime.GetAllSnapshots()
               └─> Atualiza FlowMetricsDisplay na UI
```

### 5.3 Packet Receive Flow

```
Socket Receive Thread:
1. ReceiveMessageFromAsync() bloqueia aguardando pacote

2. Pacote chega
   └─> result.ReceivedBytes
   └─> result.PacketInformation.Address → destIp (multicast group)

3. Lookup: _multicastToFlow[destIp] → FlowKey

4. Callback: OnPacketReceived(flowKey, byteCount, timestamp, payload)
   └─> MulticastRuntime roteiaúltimo callback registrado

5. MulticastFlowListener.RecordPacket(byteCount, timestamp, payload)
   ├─> Parse sequence number do payload ("SEQ:123")
   └─> MetricsWindow.RecordPacket(byteCount, timestamp, seqNumber)
       ├─> Determina bucket index
       ├─> Atualiza _bucketBytes[index]
       ├─> Atualiza _bucketPackets[index]
       └─> Atualiza _lastSeqNumber

UI Thread (100ms timer):
6. OnMetricsTick()
   └─> MulticastRuntime.GetAllSnapshots()
       └─> MulticastFlowListener.GetSnapshot()
           └─> MetricsWindow.GetBytesPerSecond()
               ├─> Soma buckets ativos (age < 500ms)
               └─> Calcula taxa: totalBytes / windowDuration

7. Atualiza FlowMetricsDisplay properties
   └─> INotifyPropertyChanged → XAML binding atualiza UI
```

### 5.4 Sender Flow

```
1. User clica "Start" no Sender
   └─> SenderViewModel.ExecuteStart()
       │
       ├─> Valida parâmetros (IP, porta, interval ≥ 10ms)
       │
       ├─> FileLogger.LogSection("Sender Start")
       │   └─> Log com contexto completo
       │
       ├─> new CancellationTokenSource()
       │
       ├─> MulticastTester.RunSenderAsync(...)
       │   │
       │   ├─> Valida multicast range (224-239)
       │   ├─> Rate limiting check (≥ 10ms)
       │   ├─> MTU warning (> 1472 bytes)
       │   │
       │   ├─> new UdpClient(localEp)
       │   │   └─> Bind to interface IP
       │   │
       │   └─> Loop (duration):
       │       ├─> count++
       │       ├─> Payload: "SEQ:{count} - HH:mm:ss.fff"
       │       ├─> Array.Clear(buffer) → zero padding
       │       ├─> Encoding.ASCII.GetBytes(msgText → buffer)
       │       ├─> SendAsync(buffer, remoteEp)
       │       └─> Task.Delay(intervalMs, ct)
       │
       └─> Retorna SenderTestResult
           ├─> Success: true/false
           ├─> PacketsSent: count
           └─> ErrorType: None/InvalidIPFormat/InterfaceNotFound/etc
```

### 5.5 Shutdown Flow

```
1. User fecha aplicação (Alt+F4 ou Window Close)
   └─> App.OnApplicationExit()
       └─> FileLogger.Shutdown()
           ├─> _logQueue.CompleteAdding()  // Impede novos adds
           ├─> _cts.Cancel()               // Cancela consumer loop
           └─> _writerTask.Wait(5s)        // Aguarda flush

2. ExchangeViewModel.Dispose()
   └─> MulticastRuntime.Dispose()
       ├─> _cts?.Cancel()
       ├─> SocketManager.Dispose()
       │   └─> ManagedSocket.Dispose() para cada socket
       │       ├─> Leave multicast groups (DropMembership)
       │       ├─> socket.Close()
       │       └─> socket.Dispose()
       │
       └─> MulticastFlowListener.Dispose() para cada listener
           └─> listener.Stop()
```

---

## 6. Padrões de Design

### 6.1 Producer-Consumer (FileLogger)

**Componentes**:
- **Producer**: Qualquer thread chamando `FileLogger.Log()`
- **Queue**: `BlockingCollection<string>` (bounded, 1000 items)
- **Consumer**: Background thread (`ProcessLogQueue`)

**Benefícios**:
- Non-blocking para producers (exceto queue full)
- Serializa escritas em disco (evita contenção)

### 6.2 Object Pool (SocketManager)

**Componentes**:
- **Pool**: `ConcurrentDictionary<SocketKey, ManagedSocket>`
- **Key**: `(NIC IP, Port)`
- **Object**: `ManagedSocket` (encapsula `Socket`)

**Benefícios**:
- **90% redução** de sockets (100 flows → 10 sockets)
- **90% redução** de memória (buffers de 8 MB)
- **90% redução** de threads (receive loops)

### 6.3 MVVM (WPF)

**Camadas**:
- **Model**: `ExchangeConfig`, `FlowSpec`, `FlowMetricsSnapshot`
- **ViewModel**: `ExchangeViewModel`, `SenderViewModel`
- **View**: `ExchangeWindow.xaml`, XAML bindings

**Binding Example**:
```xml
<TextBlock Text="{Binding BytesPerSecond, StringFormat='BW: {0:F2} MB/s'}" />
```

```csharp
// ViewModel
public double BytesPerSecond
{
    get => _bytesPerSecond;
    set
    {
        if (SetProperty(ref _bytesPerSecond, value))
            OnPropertyChanged(nameof(BandwidthDisplay));
    }
}
```

### 6.4 Strategy Pattern (IP_PKTINFO Demultiplexing)

**Problema**: 1 socket recebe pacotes de múltiplos grupos multicast.
**Solução**: Use `IP_PKTINFO` para obter destination IP → rotear para flow correto.

**Implementação**:
```csharp
// Enable IP_PKTINFO
socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.PacketInformation, true);

// Receive with control info
var result = await socket.ReceiveMessageFromAsync(...);
var destIp = result.PacketInformation.Address;

// Strategy: route by destination IP
if (_multicastToFlow.TryGetValue(destIp, out var flowKey))
{
    onPacketReceived(flowKey, ...);
}
```

### 6.5 Sliding Window (MetricsWindow)

**Algoritmo**:
- **Buckets**: 5 × 100ms = 500ms window
- **Circular buffer**: Index = `(timestamp_ms / 100) % 5`
- **Stale bucket reset**: Se bucket age ≥ 100ms → reset

**Vantagem**: Cálculo de taxa em O(BucketCount) = O(5) = **constante**.

---

## 7. Thread Safety

### 7.1 FileLogger

**Sincronização**:
- `BlockingCollection<string>`: Thread-safe queue
- `lock (_logLock)`: Protege `File.AppendAllText()`
- `CancellationToken`: Coordenação de shutdown

**Garantias**:
- ✅ Multiple producers podem chamar `Log()` simultaneamente
- ✅ Queue evita contention (apenas fallback usa lock)
- ✅ Shutdown graceful com flush

### 7.2 MetricsWindow

**Sincronização**:
- `lock (_lock)`: Protege todos os arrays e contadores

**Hot Path**: `RecordPacket()` é chamado a cada pacote recebido (~10,000 pps).

**Otimizações**:
- Lock granular (apenas arrays, não I/O)
- Zero-allocation (arrays fixos)

### 7.3 SocketManager

**Sincronização**:
- `ConcurrentDictionary<SocketKey, ManagedSocket>`: Thread-safe socket pool
- `lock (_lock)` em `ManagedSocket`: Protege multicast membership

**Garantias**:
- ✅ Múltiplos flows podem chamar `AddFlow()` simultaneamente
- ✅ Receive loops são independentes (1 por socket)

### 7.4 MulticastRuntime

**Sincronização**:
- `ConcurrentDictionary<FlowKey, MulticastFlowListener>`: Thread-safe listener map
- `lock (_lifecycleLock)`: Protege Start/Stop lifecycle

**Garantias**:
- ✅ Start/Stop são atomic
- ✅ GetAllSnapshots() é thread-safe (listeners usam locks internos)

### 7.5 MulticastFlowListener

**Sincronização**:
- `lock (_stateLock)`: Protege status + acesso a `MetricsWindow`

**Garantias**:
- ✅ RecordPacket() pode ser chamado de receive thread
- ✅ GetSnapshot() pode ser chamado de UI thread
- ✅ Sem race conditions

---

## 8. Performance e Otimizações

### 8.1 Zero-Allocation Patterns

#### ArrayPool (SocketManager)
```csharp
var buffer = ArrayPool<byte>.Shared.Rent(65535);
try
{
    // Use buffer
}
finally
{
    ArrayPool<byte>.Shared.Return(buffer);
}
```

**Vantagem**: Elimina alocações de buffers de 65 KB a cada receive.

#### Fixed-Size Arrays (MetricsWindow)
```csharp
private readonly long[] _bucketBytes = new long[5];
```

**Vantagem**: Alocado uma vez no construtor, nunca realocado.

#### Span<T> (MulticastFlowListener)
```csharp
var span = payload.Span.Slice(0, 64);
if (span[0] == 83 && span[1] == 69 && span[2] == 81 && span[3] == 58)
{
    // Parse "SEQ:..."
}
```

**Vantagem**: Parse sem alocar strings (exceto final).

### 8.2 Socket Pooling

**Sem Pooling**:
- 100 flows = 100 sockets × 8 MB buffer = 800 MB RAM
- 100 receive loops

**Com Pooling**:
- 100 flows em 10 portas = 10 sockets × 8 MB = 80 MB RAM
- 10 receive loops

**Economia**: **90%**

### 8.3 Metrics Calculation

**Sliding Window**:
- Cálculo de bytes/sec em O(5) = constante
- Sem realocações de buffers

**Alternativa ingênua**:
- Armazenar todos os pacotes em lista → O(N) memória
- Calcular taxa iterando lista → O(N) tempo

### 8.4 UI Throttling

**DispatcherTimer**: 100ms (10 FPS)

**Sem Throttling**:
- Atualizar UI a cada pacote → 10,000 updates/sec
- Overhead de binding + rendering

**Com Throttling**:
- 10 updates/sec → CPU idle < 5%

### 8.5 Async/Await

**Benefit**: Non-blocking I/O

**Examples**:
```csharp
// Socket receive (non-blocking)
var result = await socket.ReceiveMessageFromAsync(...);

// Sender delay (non-blocking)
await Task.Delay(intervalMs, ct);

// File read (non-blocking)
var lines = await File.ReadAllLinesAsync(path);
```

**Vantagem**: Threads não ficam bloqueadas aguardando I/O.

---

## 9. Referências Rápidas

### 9.1 Principais Namespaces

| Namespace | Responsabilidade |
|-----------|------------------|
| `Zapdos.Config` | FileLogger, YamlConfigLoader, ExchangeConfigModels |
| `Zapdos.Core.Runtime.Multicast` | MulticastRuntime, SocketManager, MulticastFlowListener, MetricsWindow, FlowModels |
| `Zapdos` | ViewModels (ExchangeViewModel, SenderViewModel, ViewModelBase) |
| `Zapdos.Modules.MulticastSender` | MulticastTester |

### 9.2 Principais Classes

| Classe | Arquivo | LOC | Responsabilidade |
|--------|---------|-----|------------------|
| `FileLogger` | Zapdos.Core/Config/FileLogger.cs | ~150 | Logging thread-safe |
| `YamlConfigLoader` | Zapdos.Core/Config/YamlConfigLoader.cs | ~330 | Parser YAML seguro |
| `MulticastRuntime` | Zapdos.Core/Runtime/Multicast/MulticastRuntime.cs | ~210 | Gerenciador de flows |
| `SocketManager` | Zapdos.Core/Runtime/Multicast/SocketManager.cs | ~330 | Pooling de sockets |
| `MulticastFlowListener` | Zapdos.Core/Runtime/Multicast/MulticastFlowListener.cs | ~170 | Listener por flow |
| `MetricsWindow` | Zapdos.Core/Runtime/Multicast/MetricsWindow.cs | ~200 | Sliding window |
| `ExchangeViewModel` | src/ViewModels/ExchangeViewModel.cs | ~820 | ViewModel do Receiver |
| `SenderViewModel` | src/ViewModels/SenderViewModel.cs | ~300 | ViewModel do Sender |
| `MulticastTester` | src/Modules/MulticastSender/MulticastTester.cs | ~210 | Lógica de envio |

### 9.3 Principais Métodos

| Método | Classe | Descrição |
|--------|--------|-----------|
| `Log(string message)` | FileLogger | Adiciona mensagem à fila de log |
| `LoadFromFile(string filePath)` | YamlConfigLoader | Carrega e parse YAML |
| `StartAsync(IEnumerable<FlowSpec>)` | MulticastRuntime | Inicia monitoramento de flows |
| `AddFlow(FlowSpec)` | SocketManager | Adiciona flow ao pool de sockets |
| `RecordPacket(...)` | MulticastFlowListener | Registra pacote recebido |
| `GetBytesPerSecond()` | MetricsWindow | Calcula taxa de bytes/segundo |
| `ExecuteStart()` | ExchangeViewModel | Inicia recepção multicast |
| `RunSenderAsync(...)` | MulticastTester | Envia pacotes multicast |

### 9.4 Principais Structs/Records

| Tipo | Arquivo | Propósito |
|------|---------|-----------|
| `FlowKey` | FlowModels.cs | Identificador de flow: `(Exchange, ChannelId, FlowType)` |
| `FlowEndpoint` | FlowModels.cs | Endpoint de rede: `(MulticastIp, Port, LocalNicIp)` |
| `FlowSpec` | FlowModels.cs | Especificação completa: `(FlowKey, FlowEndpoint)` |
| `SocketKey` | FlowModels.cs | Chave de socket: `(NicIp, Port)` |
| `FlowMetricsSnapshot` | FlowModels.cs | Snapshot de métricas (imutável) |

---

**Fim da Referência Técnica do Código**

**Documentos Relacionados**:
- [ARCHITECTURE.md](ARCHITECTURE.md) - Visão arquitetural
- [QA-DOCUMENTATION.md](QA-DOCUMENTATION.md) - Guia de testes
- [RELEASE-NOTES-v2.2.0.md](RELEASE-NOTES-v2.2.0.md) - Notas de release
