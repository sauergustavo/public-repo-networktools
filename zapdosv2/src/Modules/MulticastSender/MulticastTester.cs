using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Zapdos.Config;

namespace Zapdos.Modules.MulticastSender;

// Enum para controle de erros
public enum SenderErrorType
{
    None,               // Sucesso
    InvalidIPFormat,    // Texto digitado não é IP
    InterfaceNotFound,  // IP válido, mas não existe nesta máquina
    InvalidParameter,   // Parâmetro fora do range permitido
    GeneralError        // Outros erros
}

// Objeto que retorna o resultado do teste
public class SenderTestResult
{
    public bool Success { get; set; }
    public SenderErrorType ErrorType { get; set; }
    public string SystemMessage { get; set; } = string.Empty; // Mensagem técnica original
    public int PacketsSent { get; set; }
    public long LastSeqNumber { get; set; }
}

public class MulticastTester
{
    /// <summary>
    /// Minimum interval between packets in milliseconds.
    /// Prevents network flooding (max 100 packets/second).
    /// </summary>
    private const int MinIntervalMs = 10;

    /// <summary>
    /// Maximum recommended packet size to avoid fragmentation.
    /// Standard MTU (1500) - IP header (20) - UDP header (8) = 1472 bytes.
    /// </summary>
    private const int MaxSafePacketSize = 1472;

    /// <summary>
    /// Executa o teste de envio Multicast de forma assíncrona.
    /// </summary>
    /// <param name="interfaceIp">IP da interface de rede local (NIC) para envio.</param>
    /// <param name="multicastAddress">Endereço IPv4 do grupo multicast.</param>
    /// <param name="port">Porta de destino.</param>
    /// <param name="durationSeconds">Duração do teste em segundos.</param>
    /// <param name="intervalMs">Intervalo entre pacotes em milissegundos (padrão 1000ms).</param>
    /// <param name="ttl">Time To Live (TTL) do pacote.</param>
    /// <param name="packetSize">Tamanho total do pacote em bytes (Padding com zeros).</param>
    /// <param name="progress">Opcional: Reporta os segundos restantes.</param>
    public async Task<SenderTestResult> RunSenderAsync(string interfaceIp, string multicastAddress, int port, int durationSeconds, int intervalMs = 1000,
                                                       int ttl = 1, int packetSize = 32,
                                                       CancellationToken ct = default, IProgress<int>? progress = null)
    {
        var result = new SenderTestResult { Success = false, PacketsSent = 0, LastSeqNumber = 0 };

        // Usamos 'using' para garantir que o Socket seja fechado corretamente
        UdpClient? client = null;

        try
        {
            // 1. Validação de Formato de IP da Interface
            if (!IPAddress.TryParse(interfaceIp, out IPAddress? localAddr))
            {
                result.ErrorType = SenderErrorType.InvalidIPFormat;
                result.SystemMessage = $"O texto '{interfaceIp}' não é um endereço IP válido.";
                return result;
            }

            // Validação do Grupo Multicast
            if (!IPAddress.TryParse(multicastAddress, out IPAddress? mcastAddr))
            {
                result.ErrorType = SenderErrorType.InvalidIPFormat;
                result.SystemMessage = $"O endereço multicast '{multicastAddress}' inválido.";
                return result;
            }

            // Validação adicional: verificar se está no range multicast IPv4
            if (mcastAddr.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            {
                result.ErrorType = SenderErrorType.InvalidIPFormat;
                result.SystemMessage = "Apenas endereços IPv4 são suportados.";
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

            // Validação de intervalo mínimo (rate limiting)
            if (intervalMs < MinIntervalMs)
            {
                result.ErrorType = SenderErrorType.InvalidParameter;
                result.SystemMessage = $"Intervalo mínimo permitido: {MinIntervalMs}ms (máx 100 pps). " +
                                      $"Valor fornecido: {intervalMs}ms";
                return result;
            }

            // Warning sobre fragmentação (não bloqueia)
            if (packetSize > MaxSafePacketSize)
            {
                FileLogger.Log($"[MulticastTester] Warning: Packet size {packetSize} exceeds MTU safe size {MaxSafePacketSize}. Fragmentation may occur.");
            }

            // 2. Tentar vincular (Bind) à interface específica
            // A porta 0 indica ao Windows para usar qualquer porta de saída livre
            IPEndPoint localEp = new IPEndPoint(localAddr, 0);

            // Se o IP não existir na máquina, o erro estoura AQUI:
            client = new UdpClient(localEp);

            // Configura TTL
            client.Ttl = (short)ttl;

            // Configura o destino
            IPEndPoint remoteEp = new IPEndPoint(mcastAddr, port);

            // 3. Loop de Envio (Otimizado: Zero-Allocation Logic)
            DateTime endTime = DateTime.Now.AddSeconds(durationSeconds);
            int count = 0;

            // Aloca buffer fixo do tamanho solicitado
            // Se packetSize for muito pequeno, garantimos que caiba pelo menos o básico ou truncamos? 
            // O usuário pediu default 32. A string "SEQ:99999 - HH:mm:ss.fff" tem ~25 chars. Cabe.
            // Se for menor que a mensagem, truncará.
            byte[] buffer = new byte[Math.Max(packetSize, 1)];

            while (DateTime.Now < endTime && !ct.IsCancellationRequested)
            {
                count++;

                // Report progress
                if (progress != null)
                {
                    var remaining = (int)Math.Ceiling((endTime - DateTime.Now).TotalSeconds);
                    progress.Report(Math.Max(0, remaining));
                }

                // --- Payload Generation ---
                string timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
                string msgText = $"SEQ:{count} - {timestamp}";

                // Otimização: Limpar buffer se quisermos garantir "Padding com zeros" limpo a cada envio
                // Como reutilizamos e a string varia de tamanho, o resto pode ter lixo do anterior.
                // Resetar buffer é rápido para tamanhos pequenos.
                if (packetSize > 0) Array.Clear(buffer, 0, buffer.Length);

                int bytesToCopy = Encoding.ASCII.GetBytes(msgText, 0, Math.Min(msgText.Length, buffer.Length), buffer, 0);

                // Envio assíncrono
                if (client != null)
                {
                    // Envia o buffer CHEIO (payload + padding zeros)
                    await client.SendAsync(buffer, buffer.Length, remoteEp);
                }

                try
                {
                    await Task.Delay(intervalMs, ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            // Se chegou aqui, tudo funcionou
            result.Success = true;
            result.PacketsSent = count;
            result.LastSeqNumber = count;
            result.ErrorType = SenderErrorType.None;
        }
        catch (SocketException ex)
        {
            // Erro de Socket geralmente significa que o IP não pertence à máquina
            // ou há um bloqueio severo de firewall local impedindo o Bind.
            FileLogger.Log($"[MulticastTester] SocketException - Interface: {interfaceIp}, " +
                          $"Multicast: {multicastAddress}:{port}, " +
                          $"Error: {ex.Message}, ErrorCode: {ex.SocketErrorCode}");

            result.ErrorType = SenderErrorType.InterfaceNotFound;
            result.SystemMessage = "Erro de rede: Interface não disponível ou sem permissão.";
        }
        catch (Exception ex)
        {
            // Qualquer outro erro não previsto
            FileLogger.Log($"[MulticastTester] Unexpected exception: {ex.GetType().Name}, " +
                          $"Message: {ex.Message}, StackTrace: {ex.StackTrace}");

            result.ErrorType = SenderErrorType.GeneralError;
            result.SystemMessage = "Erro inesperado ao enviar multicast. Verifique os logs.";
        }
        finally
        {
            client?.Close();
            client?.Dispose();
        }

        return result;
    }
}
