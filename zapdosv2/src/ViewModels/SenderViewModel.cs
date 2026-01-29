using System;
using System.Windows;
using System.Windows.Input;
using Zapdos.Config;
using Zapdos.Modules.MulticastSender;

namespace Zapdos;

/// <summary>
/// ViewModel for Multicast Sender functionality.
/// Extracted from ExchangeViewModel for cleaner separation of concerns.
/// </summary>
public class SenderViewModel : ViewModelBase, IDisposable
{
    #region Constants

    /// <summary>
    /// Maximum MTU payload size for UDP without fragmentation.
    /// </summary>
    public const int MaxMtuPayloadSize = 1472;

    /// <summary>
    /// Default interval between sent packets in milliseconds.
    /// </summary>
    public const int DefaultSenderIntervalMs = 1000;

    /// <summary>
    /// Default packet payload size in bytes.
    /// </summary>
    public const int DefaultPacketSize = 32;

    #endregion

    #region Private Fields

    private readonly MulticastTester _senderTester;
    private readonly Func<string> _getInterfaceIp;
    private CancellationTokenSource? _senderCts;

    private string _multicastAddress = "239.1.1.1";
    private string _port = "30003";
    private string _duration = "10";
    private string _ttl = "1";
    private string _packetSize = DefaultPacketSize.ToString();
    private string _interval = DefaultSenderIntervalMs.ToString();

    private bool _isRunning;
    private string _statusText = "Parado";
    private string _statusColor = "#BDBDBD";

    private bool _isAdvancedOptionsEnabled;
    private bool _isAdvancedWarningVisible;
    private bool _isIpMissingWarningVisible;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates a new SenderViewModel.
    /// </summary>
    /// <param name="getInterfaceIp">Function to get the current interface IP from parent ViewModel.</param>
    public SenderViewModel(Func<string> getInterfaceIp)
    {
        _getInterfaceIp = getInterfaceIp ?? throw new ArgumentNullException(nameof(getInterfaceIp));
        _senderTester = new MulticastTester();

        // Initialize Commands
        StartSenderCommand = new AsyncRelayCommand(ExecuteStart, () => !IsRunning);
        StopSenderCommand = new RelayCommand(ExecuteStop, () => IsRunning);
        ToggleSenderCommand = new AsyncRelayCommand(ExecuteToggleSender);
        RequestAdvancedOptionsCommand = new RelayCommand(ExecuteRequestAdvancedOptions);
        ConfirmAdvancedOptionsCommand = new RelayCommand(ExecuteConfirmAdvancedOptions);
        CancelAdvancedOptionsCommand = new RelayCommand(ExecuteCancelAdvancedOptions);
        DismissIpWarningCommand = new RelayCommand(() => IsIpMissingWarningVisible = false);
    }

    #endregion

    #region Properties

    public string MulticastAddress
    {
        get => _multicastAddress;
        set => SetProperty(ref _multicastAddress, value);
    }

    public string Port
    {
        get => _port;
        set => SetProperty(ref _port, value);
    }

    public string Duration
    {
        get => _duration;
        set => SetProperty(ref _duration, value);
    }

    public string Ttl
    {
        get => _ttl;
        set => SetProperty(ref _ttl, value);
    }

    public string PacketSize
    {
        get => _packetSize;
        set
        {
            if (SetProperty(ref _packetSize, value))
            {
                OnPropertyChanged(nameof(IsMtuUnsafe));
            }
        }
    }

    public string Interval
    {
        get => _interval;
        set => SetProperty(ref _interval, value);
    }

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (SetProperty(ref _isRunning, value))
            {
                OnPropertyChanged(nameof(CanStart));
            }
        }
    }

    public bool CanStart => !IsRunning;

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }

    public string StatusColor
    {
        get => _statusColor;
        set => SetProperty(ref _statusColor, value);
    }

    public bool IsMtuUnsafe => int.TryParse(PacketSize, out int size) && size > MaxMtuPayloadSize;

    public bool IsAdvancedOptionsEnabled
    {
        get => _isAdvancedOptionsEnabled;
        set => SetProperty(ref _isAdvancedOptionsEnabled, value);
    }

    public bool IsAdvancedWarningVisible
    {
        get => _isAdvancedWarningVisible;
        set => SetProperty(ref _isAdvancedWarningVisible, value);
    }

    public bool IsIpMissingWarningVisible
    {
        get => _isIpMissingWarningVisible;
        set => SetProperty(ref _isIpMissingWarningVisible, value);
    }

    #endregion

    #region Commands

    public ICommand StartSenderCommand { get; }
    public ICommand StopSenderCommand { get; }
    public ICommand ToggleSenderCommand { get; }
    public ICommand RequestAdvancedOptionsCommand { get; }
    public ICommand ConfirmAdvancedOptionsCommand { get; }
    public ICommand CancelAdvancedOptionsCommand { get; }
    public ICommand DismissIpWarningCommand { get; }

    #endregion

    #region Command Implementations

    private async Task ExecuteToggleSender()
    {
        if (IsRunning)
            ExecuteStop();
        else
            await ExecuteStart();
    }

    private async Task ExecuteStart()
    {
        if (IsRunning) return;

        // Check Interface IP
        var interfaceIp = _getInterfaceIp();
        if (string.IsNullOrWhiteSpace(interfaceIp) || interfaceIp == "0.0.0.0" || !System.Net.IPAddress.TryParse(interfaceIp, out _))
        {
            IsIpMissingWarningVisible = true;
            return;
        }

        // Validate inputs
        if (!System.Net.IPAddress.TryParse(MulticastAddress, out _))
        {
            MessageBox.Show("Endereço IP Inválido", "Erro de Validação", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (!int.TryParse(Port, out int port) || port <= 0 || port > 65535)
        {
            MessageBox.Show("Porta Inválida", "Erro de Validação", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (!int.TryParse(Duration, out int duration) || duration <= 0)
        {
            MessageBox.Show("Duração Inválida", "Erro de Validação", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (!int.TryParse(Interval, out int interval) || interval < 10)
        {
            MessageBox.Show("Intervalo mínimo: 10ms (máx 100 pps)", "Valor Inválido", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!int.TryParse(Ttl, out int ttl) || ttl < 1 || ttl > 255)
        {
            MessageBox.Show("TTL deve ser entre 1 e 255", "Valor Inválido", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!int.TryParse(PacketSize, out int packetSize) || packetSize < 1 || packetSize > 65507)
        {
            MessageBox.Show("Tamanho do pacote inválido (Min 1, Max 65507)", "Valor Inválido", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        IsRunning = true;
        StatusText = "Enviando...";
        StatusColor = "#4CAF50"; // Green
        _senderCts = new CancellationTokenSource();

        ((AsyncRelayCommand)StartSenderCommand).RaiseCanExecuteChanged();
        ((RelayCommand)StopSenderCommand).RaiseCanExecuteChanged();

        // Log início da operação
        FileLogger.LogSection("Sender Start");
        FileLogger.Log($"Interface: {interfaceIp}, Multicast: {MulticastAddress}:{port}, " +
                      $"Duration: {duration}s, Interval: {interval}ms, TTL: {ttl}, PacketSize: {packetSize}");

        try
        {
            var startTime = DateTime.Now;
            // local interfaceIp captured from outer scope


            var result = await Task.Run(async () =>
            {
                var progress = new Progress<int>(remaining =>
                {
                    if (IsRunning)
                    {
                        StatusText = $"Enviando... ({remaining}s restantes)";
                    }
                });

                return await _senderTester.RunSenderAsync(
                    interfaceIp.Trim(),
                    MulticastAddress.Trim(),
                    port,
                    duration,
                    interval,
                    ttl,
                    packetSize,
                    _senderCts.Token,
                    progress
                );
            });

            var elapsed = (DateTime.Now - startTime).TotalSeconds;

            if (_senderCts.IsCancellationRequested)
            {
                StatusText = "Parado";
                StatusColor = "#BDBDBD";
            }
            else if (result.Success)
            {
                StatusText = $"Finalizado. Seq Final: {result.LastSeqNumber}. Tempo: {elapsed:F1}s";
                StatusColor = "#2196F3"; // Blue
            }
            else
            {
                StatusText = !string.IsNullOrEmpty(result.SystemMessage)
                    ? result.SystemMessage
                    : "Erro ao executar teste.";
                StatusColor = "#F44336"; // Red
            }
        }
        catch (OperationCanceledException)
        {
            StatusText = "Parado";
            StatusColor = "#BDBDBD";
        }
        catch (Exception ex)
        {
            FileLogger.Log($"[SenderViewModel] Start failed - " +
                          $"Interface: {interfaceIp}, " +
                          $"Multicast: {MulticastAddress}:{port}, " +
                          $"Duration: {duration}s, Interval: {interval}ms, " +
                          $"Exception: {ex.GetType().Name}, Message: {ex.Message}");

            StatusText = "Erro";
            StatusColor = "#F44336";
            MessageBox.Show("Erro inesperado ao iniciar envio. Verifique os logs para detalhes.",
                           "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsRunning = false;
            _senderCts?.Dispose();
            _senderCts = null;
        }
    }

    private void ExecuteStop()
    {
        try
        {
            _senderCts?.Cancel();
            StatusText = "Parado";
            StatusColor = "#BDBDBD";
        }
        catch (Exception ex)
        {
            FileLogger.Log($"[SenderViewModel] Error cancelling sender: {ex.GetType().Name} - {ex.Message}");
        }
    }

    private void ExecuteRequestAdvancedOptions()
    {
        if (IsAdvancedOptionsEnabled)
        {
            // If already enabled, just disable without confirmation
            IsAdvancedOptionsEnabled = false;
        }
        else
        {
            // If disabled, show warning before enabling
            IsAdvancedWarningVisible = true;
        }
    }

    private void ExecuteConfirmAdvancedOptions()
    {
        IsAdvancedOptionsEnabled = true;
        IsAdvancedWarningVisible = false;
    }

    private void ExecuteCancelAdvancedOptions()
    {
        IsAdvancedWarningVisible = false;
    }

    #endregion

    #region Cleanup

    /// <summary>
    /// Cancels any running sender operation.
    /// </summary>
    public void Cancel()
    {
        _senderCts?.Cancel();
        _senderCts?.Dispose();
        _senderCts = null;
    }

    public void Dispose()
    {
        Cancel();
    }

    #endregion
}
