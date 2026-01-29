# Zapdos v2 - Arquitetura Técnica

## 1. Visão Geral da Arquitetura

### 1.1 Diagrama de Componentes

```
┌─────────────────────────────────────────────────────────────┐
│                      WPF Application                         │
│  ┌────────────────────────────────────────────────────────┐ │
│  │               ViewModels (MVVM)                        │ │
│  │  • SenderViewModel                                     │ │
│  │  • ReceiverViewModel                                   │ │
│  └────────────────┬───────────────────────────────────────┘ │
│                   │                                          │
│  ┌────────────────▼───────────────────────────────────────┐ │
│  │          Modules/MulticastSender                       │ │
│  │  • MulticastTester (sender logic)                      │ │
│  └────────────────┬───────────────────────────────────────┘ │
└───────────────────┼──────────────────────────────────────────┘
                    │
┌───────────────────▼──────────────────────────────────────────┐
│                    Zapdos.Core Library                        │
│  ┌──────────────────────────────────────────────────────────┐│
│  │  Config/                                                 ││
│  │    • FileLogger (async thread-safe logging)             ││
│  │    • YamlConfigLoader (security-hardened parser)        ││
│  └──────────────────────────────────────────────────────────┘│
│  ┌──────────────────────────────────────────────────────────┐│
│  │  Runtime/Multicast/                                      ││
│  │    • MulticastRuntime (flow manager)                     ││
│  │    • SocketManager (socket pooling, 1 per NIC+port)     ││
│  │    • MulticastFlowListener (per-flow metrics)           ││
│  └──────────────────────────────────────────────────────────┘│
└───────────────────────────────────────────────────────────────┘
                    │
┌───────────────────▼──────────────────────────────────────────┐
│                  .NET 8 Socket Layer                          │
│  • UdpClient (multicast send/receive)                        │
│  • IP_PKTINFO for destination address demux                  │
└───────────────────────────────────────────────────────────────┘
```

---

## 2. Componentes Principais

### 2.1 FileLogger (Zapdos.Core/Config/FileLogger.cs)

**Responsabilidade**: Logging assíncrono thread-safe para erros de runtime.

**Design Pattern**: Producer-Consumer com BlockingCollection

**Componentes**:
```csharp
private static readonly BlockingCollection<string> _logQueue = new(1000);
private static readonly object _logLock = new object();
private static readonly Task _writerTask;
```

**Fluxo**:
1. **Producer** (any thread):
   ```csharp
   FileLogger.Log(message)
     → TryAdd to _logQueue (100ms timeout)
     → If full: fallback to sync write with lock
   ```

2. **Consumer** (background thread):
   ```csharp
   ProcessLogQueue()
     → GetConsumingEnumerable(_cts.Token)
     → lock (_logLock) { File.AppendAllText(...) }
     → Every 100 writes: CheckAndRotateLog()
   ```

3. **Shutdown**:
   ```csharp
   FileLogger.Shutdown()
     → _logQueue.CompleteAdding()
     → _cts.Cancel()
     → _writerTask.Wait(5s)
   ```

**Garantias**:
- ✅ Thread-safe
- ✅ Non-blocking (exceto queue full)
- ✅ Graceful shutdown com flush
- ✅ Rotation automática (10MB, 5 files)

---

### 2.2 MulticastTester (src/Modules/MulticastSender/MulticastTester.cs)

**Responsabilidade**: Envio de pacotes multicast UDP para testes.

**Validações** (em ordem):
1. **Interface IP**: `IPAddress.Parse()` → `UdpClient(localEp)`
2. **Multicast IP**:
   - Parse válido
   - AddressFamily == InterNetwork (IPv4)
   - First byte: 224-239
3. **Interval**: ≥ 10ms
4. **PacketSize**: warn if > 1472

**Algoritmo de Envio**:
```csharp
var client = new UdpClient(new IPEndPoint(localAddr, 0));
client.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, ttl);

var endTime = DateTime.Now.AddSeconds(duration);
int count = 0;

while (DateTime.Now < endTime && !ct.IsCancellationRequested)
{
    var payload = Encoding.UTF8.GetBytes($"SEQ:{++count}");
    await client.SendAsync(payload, payload.Length, multicastEp);
    await Task.Delay(intervalMs, ct);
}
```

**Error Handling**:
- `SocketException` → `InterfaceNotFound` + log with ErrorCode
- `Exception` → `GeneralError` + full stacktrace

---

### 2.3 SocketManager (Zapdos.Core/Runtime/Multicast/SocketManager.cs)

**Responsabilidade**: Gerenciamento de sockets compartilhados para recepção multicast.

**Key Optimization**: 1 socket per `(NIC IP, Port)` → múltiplos multicast groups no mesmo socket.

**Socket Key**:
```csharp
public readonly record struct SocketKey(string NicIp, int Port);
```

**Socket Creation**:
```csharp
var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReceiveBuffer, 8MB);
socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.PacketInformation, true); // IP_PKTINFO
socket.Bind(new IPEndPoint(IPAddress.Any, port));
```

**Multicast Join**:
```csharp
var option = new MulticastOption(groupAddress, nicAddress);
socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, option);
```

**Receive Loop** (por socket):
```csharp
while (!ct.IsCancellationRequested)
{
    var result = await socket.ReceiveMessageFromAsync(memory, SocketFlags.None, remoteEp, ct);

    // IP_PKTINFO → destination IP (multicast group)
    var destIp = result.PacketInformation.Address;

    // Route to correct flow
    if (_multicastToFlow.TryGetValue(destIp, out var flowKey))
    {
        onPacketReceived(flowKey, bytesReceived, timestamp, payload);
    }
}
```

**Demultiplexing**: Usa `IP_PKTINFO` para obter destination IP e rotear pacotes para o flow correto.

---

### 2.4 YamlConfigLoader (Zapdos.Core/Config/YamlConfigLoader.cs)

**Responsabilidade**: Parse de arquivos YAML de exchanges com validações de segurança.

**Security Hardening**:

1. **Path Traversal Prevention**:
   ```csharp
   var fullPath = Path.GetFullPath(filePath);
   var baseDir = Path.GetFullPath(GetExchangesFolder());

   if (!fullPath.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase))
       throw new UnauthorizedAccessException("...");
   ```

2. **Symlink Detection**:
   ```csharp
   var fileInfo = new FileInfo(fullPath);
   if ((fileInfo.Attributes & FileAttributes.ReparsePoint) != 0)
       throw new UnauthorizedAccessException("Symbolic links not allowed");
   ```

3. **DoS Protection**:
   - Max file size: 5 MB
   - Max lines: 50,000
   - Max indent: 20 levels
   - Max channels: 1,000

**Parse Logic**:
```
exchange: B3
channels:
  "Canal 1":              # indent 2
    Incremental:          # indent 4
      multicast_ip: ...   # indent 6
      port: ...
```

---

## 3. Fluxos de Dados

### 3.1 Sender Flow

```
User Input (UI)
  │
  ├─ Validate IP format (SenderViewModel)
  │  └─ Reject if invalid
  │
  ├─ Validate interval ≥ 10ms (SenderViewModel)
  │  └─ Reject if too fast
  │
  ├─ Log start params (FileLogger)
  │  └─ Async enqueue
  │
  ├─ Call MulticastTester.SendMulticastAsync()
  │  │
  │  ├─ Validate multicast range (224-239)
  │  ├─ Bind to interface NIC
  │  ├─ Set TTL
  │  ├─ Send loop
  │  │   ├─ Payload: "SEQ:{count}"
  │  │   ├─ SendAsync to multicast group
  │  │   └─ Delay intervalMs
  │  │
  │  └─ Return SenderTestResult
  │
  ├─ Update UI (status, packet count)
  │
  └─ Log completion/error (FileLogger)
```

---

### 3.2 Receiver Flow

```
User Selects Exchange (UI)
  │
  ├─ YamlConfigLoader.LoadFromFile()
  │  ├─ Path traversal check
  │  ├─ Symlink check
  │  ├─ DoS limits check
  │  └─ Parse YAML → ExchangeConfig
  │
  ├─ MulticastRuntime.StartAsync(flows)
  │  │
  │  ├─ Create/Reset MulticastFlowListener per flow
  │  │
  │  ├─ SocketManager.AddFlow() per flow
  │  │  └─ Group by (NIC, Port) → create/reuse socket
  │  │     └─ Join multicast group
  │  │
  │  ├─ SocketManager.StartReceiving()
  │  │  └─ Launch receive loops per socket
  │  │
  │  └─ Set up packet routing callback
  │
  └─ UI Timer (250ms)
      └─ MulticastRuntime.GetAllSnapshots()
         └─ Update DataGrid with metrics
```

**Packet Routing**:
```
Socket ReceiveMessageFromAsync
  │
  ├─ Extract destIp from IP_PKTINFO
  │
  ├─ _multicastToFlow.TryGetValue(destIp, out flowKey)
  │
  ├─ OnPacketReceived(flowKey, byteCount, timestamp, payload)
  │  │
  │  └─ MulticastFlowListener.RecordPacket()
  │     ├─ Interlocked.Increment(_packetsReceived)
  │     ├─ Interlocked.Add(_bytesReceived, byteCount)
  │     ├─ Update _lastPacketTime
  │     └─ Parse + validate FIX payload
  │
  └─ UI reads snapshot (lock-free atomic reads)
```

---

## 4. Thread Safety

### 4.1 FileLogger
- **Sync**: `BlockingCollection` (thread-safe queue)
- **File I/O**: `lock (_logLock)`
- **Shutdown**: `CancellationToken` + `CompleteAdding()`

### 4.2 MulticastFlowListener
- **Metrics**: `Interlocked.*` for counters
- **Snapshots**: Read atomic fields (no locks)
- **Payload Buffer**: `ConcurrentQueue<string>`

### 4.3 SocketManager
- **Socket Dict**: `ConcurrentDictionary<SocketKey, ManagedSocket>`
- **Multicast Membership**: `lock (_lock)` per ManagedSocket
- **Receive Loop**: One async task per socket

### 4.4 MulticastRuntime
- **Lifecycle**: `lock (_lifecycleLock)` para Start/Stop
- **Listeners**: `ConcurrentDictionary<FlowKey, MulticastFlowListener>`

---

## 5. Performance Considerations

### 5.1 Socket Pooling Efficiency

**Sem pooling** (1 socket per flow):
- 100 flows = 100 sockets
- 100 receive loops
- 100 × 8 MB buffer = 800 MB RAM

**Com pooling** (1 socket per NIC+port):
- 100 flows em 10 portas = 10 sockets
- 10 receive loops
- 10 × 8 MB buffer = 80 MB RAM
- **90% reduction**

---

### 5.2 FileLogger Queue Sizing

**Queue capacity: 1000**
- Assume 100 logs/second
- Burst buffer: 10 seconds
- Fallback to sync write if exceeded

**Disk I/O batching**: Não implementado (1 write per log)
- **Otimização futura**: Batching com `StringBuilder`

---

### 5.3 Atomic Metrics

**Interlocked vs Lock**:
- `Interlocked.Increment`: ~10 ns
- `lock + increment`: ~50 ns
- **5x faster** para hot path (packet recording)

---

## 6. Deployment Architecture

### 6.1 Windows Server 2022

```
C:\Zapdos\
├── Zapdos.exe                    # WPF app
├── Zapdos.Core.dll               # Business logic
├── Zapdos.dll                    # Unused (legacy)
├── exchanges\
│   ├── B3\
│   │   └── B3_UMDF.yaml
│   └── CME\
│       └── CME_MDP3.yaml
├── filelog.txt                   # Current log
├── filelog_20260128_143210.txt  # Rotated
└── ...

%LOCALAPPDATA%\Zapdos\logs\
└── startup.log                   # App startup errors
```

### 6.2 Requisitos de Rede

**Firewall Rules**:
```powershell
# Multicast recepção (inbound)
New-NetFirewallRule -DisplayName "Zapdos Multicast In" `
  -Direction Inbound -Protocol UDP -LocalPort 5000-6000 -Action Allow

# Multicast envio (outbound) - geralmente permitido por padrão
New-NetFirewallRule -DisplayName "Zapdos Multicast Out" `
  -Direction Outbound -Protocol UDP -Action Allow
```

**IGMP**:
- Windows auto-gerencia IGMP Membership Reports
- TTL padrão: 1 (local subnet)
- Configurar TTL > 1 para roteamento

---

## 7. Observability

### 7.1 Logs

**Startup Log** (`%LOCALAPPDATA%\Zapdos\logs\startup.log`):
- AppDomain.UnhandledException
- DispatcherUnhandledException
- TaskScheduler.UnobservedTaskException
- App constructor trace

**Runtime Log** (`filelog.txt`):
- Sender start/stop
- Sender failures com contexto
- Socket errors
- Validações rejeitadas

---

### 7.2 Métricas (UI)

**Per Flow**:
- Packets Received (count)
- Bytes Received (total)
- Throughput (pps, mbps)
- Last Packet Time
- Sequence gaps (FIX SeqNum)

**System**:
- Active Flows
- Sockets Open
- Memory Usage (Process.WorkingSet64)

---

## 8. Limitações Conhecidas

1. **IPv4 Only**: IPv6 não suportado
2. **Windows Only**: WPF e SocketOptionName.PacketInformation (IP_PKTINFO)
3. **Single NIC per Flow**: Não suporta multihoming no mesmo flow
4. **No Retransmission**: UDP best-effort, sem ARQ
5. **No Encryption**: Plaintext multicast

---

## 9. Decisões Arquiteturais

### 9.1 Por que BlockingCollection?

**Alternativas**:
- `Channel<T>`: Mais moderno, mas overkill para caso simples
- `ConcurrentQueue<T>`: Requer polling ativo (desperdício de CPU)
- `BlockingCollection<T>`: ✅ Blocking wait eficiente com `GetConsumingEnumerable`

---

### 9.2 Por que Lock no File I/O?

**Alternativa**: `FileStream` com `FileShare.None`
**Problema**: Impede tail/notepad de ler logs em tempo real
**Solução**: ✅ Lock granular + `FileShare.Read` implícito em `AppendAllText`

---

### 9.3 Por que IP_PKTINFO?

**Problema**: Socket bound em `IPAddress.Any` recebe pacotes de todos os grupos multicast
**Alternativa**: 1 socket per multicast group (não escala)
**Solução**: ✅ `IP_PKTINFO` retorna destination IP → demux eficiente

---

## 10. Roadmap Técnico

### Fase 3 (Opcional)
- [ ] Unit tests (xUnit + Moq)
- [ ] PowerShell deployment scripts
- [ ] Grafana/Prometheus metrics export
- [ ] YAML schema validation (JSON Schema)

### Futuro
- [ ] gRPC API para controle remoto
- [ ] Docker containerização
- [ ] Distributed tracing (OpenTelemetry)
- [ ] FIX message decoding engine
