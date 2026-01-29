using System;
using System.Collections.ObjectModel;
using System.Net;
using System.Windows.Input;
using System.Windows.Threading;
using Zapdos.Core.Runtime.Multicast;
using System.Windows;

using Zapdos.Config;

using Zapdos.Modules.MulticastSender;

namespace Zapdos;

/// <summary>
/// ViewModel for the Exchange monitoring window.
/// Supports dynamic flow types based on YAML configuration.
/// </summary>
/// <remarks>
/// Sender functionality is delegated to <see cref="Zapdos.SenderViewModel"/>.
/// </remarks>
public class ExchangeViewModel : ViewModelBase, IDisposable
{
    #region Constants

    /// <summary>
    /// UI refresh interval for metrics display in milliseconds.
    /// </summary>
    /// <summary>
    /// UI refresh interval for metrics display in milliseconds.
    /// Throttled to 100ms (10 FPS) to reduce CPU usage.
    /// </summary>
    public const int UiRefreshIntervalMs = 100;

    /// <summary>
    /// Maximum MTU payload size for UDP without fragmentation.
    /// </summary>
    public const int MaxMtuPayloadSize = 1472;

    #endregion

    private readonly ExchangeConfig _config;
    private MulticastRuntime _runtime = null!;
    private DispatcherTimer _metricsTimer = null!;
    private readonly Dictionary<string, ChannelContainer> _channelContainers = new();
    private readonly List<string> _flowTypes;

    private string _interfaceIpAddress = "";
    private bool _isRunning;

    private bool _disposed;

    // Commands - Changed to private set to allow initialization in method
    public ICommand StartCommand { get; private set; } = null!;
    public ICommand StopCommand { get; private set; } = null!;
    public ICommand SelectAllCommand { get; private set; } = null!;
    public ICommand UnselectAllCommand { get; private set; } = null!;

    // Sender ViewModel
    public SenderViewModel SenderViewModel { get; private set; } = null!;

    // Properties
    public string ExchangeName => _config.Exchange;
    public string WindowTitle => $"Zapdos - {_config.Exchange}";

    public ObservableCollection<ChannelItem> Channels { get; } = new();
    public ObservableCollection<ChannelRow> ChannelRows { get; } = new();

    /// <summary>
    /// Dynamic collection of global flow toggles based on YAML configuration.
    /// </summary>
    public ObservableCollection<GlobalFlowToggle> GlobalFlowToggles { get; } = new();

    public string InterfaceIpAddress
    {
        get => _interfaceIpAddress;
        set
        {
            if (SetProperty(ref _interfaceIpAddress, value))
            {
                NotifyValidationChanged();
            }
        }
    }

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (SetProperty(ref _isRunning, value))
            {
                OnPropertyChanged(nameof(IsNotRunning));
            }
        }
    }

    public bool IsNotRunning => !IsRunning;

    // Window Dimensions
    private double _windowWidth = 1200;
    public double WindowWidth
    {
        get => _windowWidth;
        set => SetProperty(ref _windowWidth, value);
    }

    private double _windowHeight = 800;
    public double WindowHeight
    {
        get => _windowHeight;
        set => SetProperty(ref _windowHeight, value);
    }

    public bool IsConfigurationValid
    {
        get
        {
            if (!IsValidIPv4(InterfaceIpAddress)) return false;

            if (IsManualMode)
            {
                // Can start if at least one manual channel is selected AND has some input
                return ManualChannels.Any(c => c.IsSelected && !string.IsNullOrWhiteSpace(c.Ip) && !string.IsNullOrWhiteSpace(c.Port));
            }

            return Channels.Any(c => c.IsSelected && c.HasAnyFlowSelected);
        }
    }

    public bool IsStartBlockedOverlayVisible => !IsRunning && !IsConfigurationValid;

    public ICommand ShowStartWarningCommand { get; private set; } = null!;
    public ICommand DismissStartWarningCommand { get; private set; } = null!;

    // Selection Command
    public ICommand ToggleSelectionCommand { get; private set; } = null!;

    private string _selectionButtonText = "Selecionar todos canais";
    public string SelectionButtonText
    {
        get => _selectionButtonText;
        set => SetProperty(ref _selectionButtonText, value);
    }

    private bool _isGranularSelectionEnabled;
    public bool IsGranularSelectionEnabled
    {
        get => _isGranularSelectionEnabled;
        set => SetProperty(ref _isGranularSelectionEnabled, value);
    }

    private bool _isChannelSelectionExpanded = true;
    public bool IsChannelSelectionExpanded
    {
        get => _isChannelSelectionExpanded;
        set => SetProperty(ref _isChannelSelectionExpanded, value);
    }

    // Private constructor for factory methods
    private ExchangeViewModel(ExchangeConfig config)
    {
        _config = config;
        _flowTypes = _config.GetAllFlowTypes().ToList();

        InitializeCommon();
    }

    public static ExchangeViewModel CreateManual()
    {
        var config = new ExchangeConfig
        {
            Exchange = "Manual Test",
            IsManualMode = true,
            Flows = new List<string> { "Multicast" } // Default flow
        };
        var vm = new ExchangeViewModel(config);

        // Compact Dimensions for Static/Manual Mode
        vm.WindowWidth = 650; // Validation width
        vm.WindowHeight = 750; // Taller height

        return vm;
    }

    public ExchangeViewModel(string configFilePath)
    {
        if (string.Equals(configFilePath, "MANUAL_MODE", StringComparison.OrdinalIgnoreCase))
        {
            _config = new ExchangeConfig { Exchange = "Manual Test", IsManualMode = true, Flows = new List<string> { "Multicast" } };
            _flowTypes = new List<string> { "Manual" };

            // Force compact dimensions here too in case constructor is used directly
            WindowWidth = 650;
            WindowHeight = 750;
        }
        else
        {
            _config = YamlConfigLoader.LoadFromFile(configFilePath);
            _flowTypes = _config.GetAllFlowTypes().ToList();
        }

        InitializeCommon();
    }

    private void InitializeCommon()
    {
        _runtime = new MulticastRuntime();
        _runtime.OnRuntimeError += (s, ex) =>
        {
            // Must dispatch to UI thread
            System.Windows.Application.Current.Dispatcher.InvokeAsync(async () =>
            {
                if (IsRunning)
                {
                    await ExecuteStop();
                    MessageBox.Show($"Erro crítico no runtime de multicast: {ex.Message}", "Erro de Rede", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            });
        };

        SenderViewModel = new SenderViewModel(() => InterfaceIpAddress);

        StartCommand = new AsyncRelayCommand(ExecuteStart, CanStart);
        StopCommand = new AsyncRelayCommand(ExecuteStop, CanStop);
        SelectAllCommand = new RelayCommand(ExecuteSelectAll, () => !IsRunning);
        UnselectAllCommand = new RelayCommand(ExecuteUnselectAll, () => !IsRunning);
        ToggleSelectionCommand = new RelayCommand(ExecuteToggleSelection, () => !IsRunning);

        ShowStartWarningCommand = new RelayCommand(ExecuteShowStartWarning);
        DismissStartWarningCommand = new RelayCommand(() => IsStartWarningVisible = false);

        _metricsTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(UiRefreshIntervalMs)
        };
        _metricsTimer.Tick += OnMetricsTick;

        LoadGlobalFlowToggles();
        LoadChannels();

        // Always populate manual channels placeholders
        ManualChannels.Add(new ManualChannelItem { ChannelNumber = 1 });
        ManualChannels.Add(new ManualChannelItem { ChannelNumber = 2 });
        ManualChannels.Add(new ManualChannelItem { ChannelNumber = 3 });

        foreach (var mc in ManualChannels)
        {
            mc.PropertyChanged += (s, e) => NotifyValidationChanged();
        }

        // Atualiza status inicial com info útil
        if (_flowTypes.Count == 0)
        {
            MessageBox.Show("ERRO: Nenhum FlowType carregado do YAML. Verifique o arquivo de configuração.", "Erro de Configuração", MessageBoxButton.OK, MessageBoxImage.Error);
        }

    }

    private void LoadGlobalFlowToggles()
    {
        foreach (var flowType in _flowTypes)
        {
            GlobalFlowToggles.Add(new GlobalFlowToggle(flowType, OnGlobalFlowToggleChanged));
        }
    }

    private void OnGlobalFlowToggleChanged(string flowType, bool isSelected)
    {
        // Apply to all channels (not just selected ones)
        foreach (var channel in Channels)
        {
            var flow = channel.GetFlow(flowType);
            if (flow != null)
            {
                flow.IsSelected = isSelected;
            }
        }
    }

    private void LoadChannels()
    {
        UnsubscribeFromAllChannels();
        Channels.Clear();

        var sortedChannels = _config.GetSortedChannelNames();
        foreach (var channelName in sortedChannels)
        {
            var channelNumber = ExchangeConfig.ExtractChannelNumber(channelName);
            var channelItem = new ChannelItem(channelName, channelNumber, _flowTypes);

            // Subscribe to channel selection changes
            channelItem.PropertyChanged += OnChannelPropertyChanged;

            // Subscribe to flow selection changes
            foreach (var flow in channelItem.Flows)
            {
                flow.PropertyChanged += OnFlowPropertyChanged;
            }

            Channels.Add(channelItem);
        }
    }

    private void ExecuteSelectAll()
    {
        foreach (var channel in Channels)
        {
            channel.IsSelected = true;
        }
        ApplyGlobalFlowStates();

        SelectionButtonText = "Desmarcar Todos";
        OnPropertyChanged(nameof(SelectionButtonText));
    }

    // Toggle Logic
    private void ExecuteToggleSelection()
    {
        bool hasUnselected = Channels.Any(c => !c.IsSelected);
        if (hasUnselected)
            ExecuteSelectAll();
        else
            ExecuteUnselectAll();
    }

    public bool IsManualMode => string.Equals(_config.Exchange, "Manual Test", StringComparison.OrdinalIgnoreCase);
    public ObservableCollection<ManualChannelItem> ManualChannels { get; } = new();

    private void ExecuteUnselectAll()
    {
        foreach (var channel in Channels)
        {
            channel.IsSelected = false;
        }

        SelectionButtonText = "Selecionar Todos";
        OnPropertyChanged(nameof(SelectionButtonText));
        NotifyValidationChanged();
    }

    private void UnsubscribeFromAllChannels()
    {
        foreach (var channel in Channels)
        {
            channel.PropertyChanged -= OnChannelPropertyChanged;

            foreach (var flow in channel.Flows)
            {
                flow.PropertyChanged -= OnFlowPropertyChanged;
            }
        }
    }

    // Event Handlers for Unsubscription compliance
    private void OnChannelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        NotifyValidationChanged();
    }

    private void OnFlowPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        NotifyValidationChanged();
    }

    public class ManualChannelItem : ViewModelBase
    {
        public int ChannelNumber { get; set; }
        public string Name => $"Canal {ChannelNumber}";

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        private string _ip = "";
        public string Ip
        {
            get => _ip;
            set => SetProperty(ref _ip, value);
        }

        private string _port = "";
        public string Port
        {
            get => _port;
            set => SetProperty(ref _port, value);
        }
    }

    private void ApplyGlobalFlowStates()
    {
        foreach (var channel in Channels.Where(c => c.IsSelected))
        {
            foreach (var toggle in GlobalFlowToggles.Where(t => t.IsSelected))
            {
                var flow = channel.GetFlow(toggle.FlowType);
                if (flow != null)
                {
                    flow.IsSelected = true;
                }
            }
        }
    }

    private bool CanStart()
    {
        if (IsRunning) return false;
        return IsConfigurationValid;
    }

    private void NotifyValidationChanged()
    {
        OnPropertyChanged(nameof(IsConfigurationValid));
        OnPropertyChanged(nameof(IsStartBlockedOverlayVisible));
        ((AsyncRelayCommand)StartCommand).RaiseCanExecuteChanged();
    }

    private static bool IsValidIPv4(string ipAddress)
    {
        if (string.IsNullOrWhiteSpace(ipAddress))
            return false;

        return IPAddress.TryParse(ipAddress, out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork;
    }

    private bool CanStop() => IsRunning;

    private async Task ExecuteStart()
    {
        if (!IsValidIPv4(InterfaceIpAddress))
        {
            MessageBox.Show("Endereço IPv4 inválido", "Erro de Validação", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        // Initialize collections
        _channelContainers.Clear();
        ChannelRows.Clear();
        var flowSpecs = new List<FlowSpec>();

        if (IsManualMode)
        {
            var selectedManual = ManualChannels.Where(c => c.IsSelected).ToList();
            if (selectedManual.Count == 0)
            {
                MessageBox.Show("Selecione pelo menos um canal manual", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            foreach (var item in selectedManual)
            {
                var ip = item.Ip?.Trim();
                var portStr = item.Port?.Trim();

                if (string.IsNullOrWhiteSpace(ip) || string.IsNullOrWhiteSpace(portStr)) continue;

                if (!IsValidIPv4(ip))
                {
                    MessageBox.Show($"IP inválido no Canal {item.ChannelNumber}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                if (!int.TryParse(portStr, out var portVal) || portVal <= 0 || portVal > 65535)
                {
                    MessageBox.Show($"Porta inválida no Canal {item.ChannelNumber}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                // Create container if not exists (Manual Mode uses static containers for 3 channels)
                if (!_channelContainers.ContainsKey(item.Name))
                {
                    var container = new ChannelContainer(item.Name, new[] { "Manual" }) { IsVisible = true };
                    // Pre-add the flow so it exists for update
                    container.GetFlow("Manual");
                    _channelContainers[item.Name] = container;
                }

                var flowKey = new FlowKey(_config.Exchange, item.ChannelNumber, "Manual");
                var flowEndpoint = new FlowEndpoint(ip, portVal, InterfaceIpAddress.Trim());
                flowSpecs.Add(new FlowSpec(flowKey, flowEndpoint));

                // Mark as monitored in UI
                var flowDisplay = _channelContainers[item.Name].GetFlow("Manual");
                if (flowDisplay != null)
                {
                    flowDisplay.IsMonitored = true;
                    flowDisplay.Status = "Aguardando";
                }
            }
        }
        else
        {
            var selectedChannels = Channels.Where(c => c.IsSelected).ToList();
            if (selectedChannels.Count == 0)
            {
                MessageBox.Show("Selecione pelo menos um canal", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Validate that all selected channels have at least one flow selected
            var channelsWithoutFlows = selectedChannels.Where(c => !c.HasAnyFlowSelected).ToList();
            if (channelsWithoutFlows.Count > 0)
            {
                MessageBox.Show($"Canal(is) sem flow selecionado: {string.Join(", ", channelsWithoutFlows.Select(c => c.Name))}", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            foreach (var channel in selectedChannels)
            {
                if (!_config.Channels.TryGetValue(channel.Name, out var configFlows))
                {
                    // Log only if critical logic fails, though validation should prevent this
                    continue;
                }

                // Create container with dynamic flow types
                var container = new ChannelContainer(channel.Name, _flowTypes) { IsVisible = true };
                _channelContainers[channel.Name] = container;

                // Set initial status for all flows based on selection
                foreach (var flowSelection in channel.Flows)
                {
                    var flowDisplay = container.GetFlow(flowSelection.FlowType);
                    if (flowDisplay != null)
                    {
                        flowDisplay.IsMonitored = flowSelection.IsSelected;

                        if (!flowSelection.IsSelected)
                        {
                            flowDisplay.Status = "Não monitorado";
                            flowDisplay.BytesPerSecond = 0;
                            flowDisplay.PacketsPerSecond = 0;
                            flowDisplay.LastTimestamp = null;
                        }
                    }
                }

                // Only create FlowSpecs for selected flows
                foreach (var (flowType, endpoint) in configFlows.GetAllFlows())
                {
                    if (!endpoint.IsValid())
                    {
                        continue;
                    }

                    // Check if this flow type is selected for monitoring
                    var flowSelection = channel.GetFlow(flowType);
                    if (flowSelection == null)
                    {
                        continue;
                    }
                    if (!flowSelection.IsSelected)
                    {
                        continue;
                    }

                    var flowKey = new FlowKey(_config.Exchange, channel.ChannelNumber, flowType);
                    var flowEndpoint = new FlowEndpoint(endpoint.MulticastIp, endpoint.Port, InterfaceIpAddress);
                    flowSpecs.Add(new FlowSpec(flowKey, flowEndpoint));
                }
            }

            // Re-assign validation list variable for row building if needed
            // Actually BuildChannelRows needs list of selectedChannels. 
            // Better to refactor BuildChannelRows to just iterate dictionary or pass the relevant Manual list.
            // But BuildChannelRows takes List<ChannelItem>. Manual is List<ManualChannelItem>.
            // I will fix BuildChannelRows call separately.
        }

        if (flowSpecs.Count == 0)
        {
            FileLogger.Log("ERRO: Nenhum FlowSpec válido criado!");
            MessageBox.Show($"ERRO: Nenhum FlowSpec válido. Veja log em: {FileLogger.LogPath}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        // Build 2-column layout
        BuildChannelRows(IsManualMode ? new List<ChannelItem>() : Channels.Where(c => c.IsSelected).ToList());

        try
        {
            // Ensure runtime is stopped before clearing (defensive programming against zombie states)
            if (_runtime.IsRunning)
            {
                await _runtime.StopAsync();
            }

            _runtime.ClearAll();
            await _runtime.StartAsync(flowSpecs);

            IsRunning = true;
            IsChannelSelectionExpanded = false;
            NotifyValidationChanged();
            _metricsTimer.Start();
        }
        catch (Exception ex)
        {
            FileLogger.Log($"ERRO ao iniciar runtime: {ex}");
            MessageBox.Show($"Erro ao iniciar: {ex.Message}", "Erro Crítico", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BuildChannelRows(List<ChannelItem> selectedChannels)
    {
        // For Manual Mode, use ManualChannels as source
        var channelsToDisplay = IsManualMode
            ? ManualChannels.Where(c => !string.IsNullOrWhiteSpace(c.Ip)).Select(c => c.Name).ToList()
            : selectedChannels.Select(c => c.Name).ToList();

        // Sort naturally or by channel number
        // Extract number again for safety
        var sorted = channelsToDisplay.OrderBy(name => ExchangeConfig.ExtractChannelNumber(name)).ToList();

        // Build rows with 2 channels each
        for (int i = 0; i < sorted.Count; i += 2)
        {
            var row = new ChannelRow();

            // Left column (odd position in pair)
            var leftName = sorted[i];
            if (_channelContainers.TryGetValue(leftName, out var leftContainer))
            {
                row.LeftChannel = leftContainer;
            }

            // Right column (even position in pair, if exists)
            if (i + 1 < sorted.Count)
            {
                var rightName = sorted[i + 1];
                if (_channelContainers.TryGetValue(rightName, out var rightContainer))
                {
                    row.RightChannel = rightContainer;
                }
            }

            ChannelRows.Add(row);
        }
    }

    private async Task ExecuteStop()
    {
        _metricsTimer.Stop();

        try
        {
            await _runtime.StopAsync();

            // Update only MONITORED flows to show Stopped status
            // Unmonitored flows remain as "Not monitored"
            foreach (var container in _channelContainers.Values)
            {
                foreach (var flow in container.Flows)
                {
                    if (flow.IsMonitored)
                    {
                        flow.Status = "Parado";
                        flow.IsReceiving = false;
                    }
                }
            }

            IsRunning = false;
            NotifyValidationChanged();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Erro ao parar: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnMetricsTick(object? sender, EventArgs e)
    {
        if (!IsRunning) return;

        var snapshots = _runtime.GetAllSnapshots();
        var now = DateTimeOffset.UtcNow;

        foreach (var snapshot in snapshots)
        {
            // Find the container for this channel
            var channelName = Channels
                .FirstOrDefault(c => c.ChannelNumber == snapshot.Key.ChannelId)?.Name;

            // Fallback for Manual Mode if standard Channels list is empty/mismatched
            if (channelName == null && IsManualMode)
            {
                channelName = ManualChannels.FirstOrDefault(c => c.ChannelNumber == snapshot.Key.ChannelId)?.Name;
            }

            if (channelName == null || !_channelContainers.TryGetValue(channelName, out var container))
                continue;

            var flowDisplay = container.GetFlow(snapshot.Key.FlowType);
            if (flowDisplay == null) continue;

            // Skip non-monitored flows
            if (!flowDisplay.IsMonitored) continue;

            // Update metrics
            flowDisplay.BytesPerSecond = snapshot.BytesPerSecond;
            flowDisplay.PacketsPerSecond = snapshot.PacketsPerSecond;
            flowDisplay.LastSeqNumber = snapshot.LastSeqNumber;
            flowDisplay.LastTimestamp = snapshot.LastPacketTimestampUtc;

            // Determine status based on rules
            if (snapshot.Status == FlowStatus.Error)
            {
                flowDisplay.Status = "Erro";
                flowDisplay.IsReceiving = false;
            }
            else if (snapshot.Status == FlowStatus.Running)
            {
                // Check if receiving (now - last_timestamp <= 2s)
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
            else
            {
                flowDisplay.Status = "Parado";
                flowDisplay.IsReceiving = false;
            }
        }
    }

    private void ExecuteShowStartWarning()
    {
        // Build warning message based on current state
        if (!IsValidIPv4(InterfaceIpAddress))
        {
            StartWarningMessage = "Informe um endereço IPv4 válido para a interface.";
        }
        else if (IsManualMode)
        {
            if (!ManualChannels.Any(c => c.IsSelected))
            {
                StartWarningMessage = "Selecione pelo menos um canal manual.";
            }
            else if (!ManualChannels.Any(c => c.IsSelected && !string.IsNullOrWhiteSpace(c.Ip) && !string.IsNullOrWhiteSpace(c.Port)))
            {
                StartWarningMessage = "Preencha IP e Porta nos canais selecionados.";
            }
            else
            {
                StartWarningMessage = "Configuração incompleta para iniciar.";
            }
        }
        else if (!Channels.Any(c => c.IsSelected))
        {
            StartWarningMessage = "Selecione pelo menos um canal.";
        }
        else if (!Channels.Any(c => c.IsSelected && c.HasAnyFlowSelected))
        {
            StartWarningMessage = "Selecione pelo menos um fluxo nos canais selecionados.";
        }
        else
        {
            StartWarningMessage = "Configuração incompleta para iniciar.";
        }

        IsStartWarningVisible = true;
    }

    // Start Warning Overlay
    private bool _isStartWarningVisible;
    public bool IsStartWarningVisible
    {
        get => _isStartWarningVisible;
        set => SetProperty(ref _isStartWarningVisible, value);
    }

    private string _startWarningMessage = string.Empty;
    public string StartWarningMessage
    {
        get => _startWarningMessage;
        set => SetProperty(ref _startWarningMessage, value);
    }


    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_metricsTimer != null)
        {
            _metricsTimer.Stop();
            _metricsTimer.Tick -= OnMetricsTick;
        }

        UnsubscribeFromAllChannels();

        SenderViewModel?.Dispose();

        _runtime.Dispose();
    }
}
