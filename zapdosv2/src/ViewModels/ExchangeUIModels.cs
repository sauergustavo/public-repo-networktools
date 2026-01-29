using System.Collections.ObjectModel;

namespace Zapdos;

/// <summary>
/// Represents a selectable flow within a channel.
/// </summary>
public class FlowSelection : ViewModelBase
{
    private bool _isSelected;

    public string FlowType { get; }

    public string DisplayName => GetAbbreviation(FlowType);

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public FlowSelection(string flowType, bool isSelected = false)
    {
        FlowType = flowType;
        _isSelected = isSelected;
    }

    private static string GetAbbreviation(string flowType)
    {
        if (string.IsNullOrEmpty(flowType)) return string.Empty;

        if (flowType.Contains("Incremental", StringComparison.OrdinalIgnoreCase)) return "Inc";
        if (flowType.Contains("Snapshot", StringComparison.OrdinalIgnoreCase)) return "Snap";
        if (flowType.Contains("Instrument", StringComparison.OrdinalIgnoreCase)) return "Inst";
        if (flowType.Contains("Status", StringComparison.OrdinalIgnoreCase)) return "Sts";
        if (flowType.Contains("Recovery", StringComparison.OrdinalIgnoreCase)) return "Rec";
        if (flowType.Contains("Handshake", StringComparison.OrdinalIgnoreCase)) return "Hsk";

        // Fallback: First 3 chars
        return flowType.Length > 3 ? flowType.Substring(0, 3) : flowType;
    }
}

/// <summary>
/// Represents a selectable channel with dynamic flow-level monitoring options.
/// </summary>
public class ChannelItem : ViewModelBase
{
    private bool _isSelected;

    public string Name { get; }
    public int ChannelNumber { get; }

    /// <summary>
    /// Dynamic collection of flow selections for this channel.
    /// </summary>
    public ObservableCollection<FlowSelection> Flows { get; } = new();

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                // When deselecting, keep flow values as configured by global checkboxes
                OnPropertyChanged(nameof(CanSelectFlows));
            }
        }
    }

    /// <summary>
    /// Returns true if at least one flow is selected for monitoring.
    /// </summary>
    public bool HasAnyFlowSelected => Flows.Any(f => f.IsSelected);

    /// <summary>
    /// Returns true if flow checkboxes should be enabled (channel is selected).
    /// </summary>
    public bool CanSelectFlows => IsSelected;

    public ChannelItem(string name, int channelNumber, IEnumerable<string> flowTypes)
    {
        Name = name;
        ChannelNumber = channelNumber;

        foreach (var flowType in flowTypes)
        {
            Flows.Add(new FlowSelection(flowType));
        }
    }

    /// <summary>
    /// Gets the flow selection by type name.
    /// </summary>
    public FlowSelection? GetFlow(string flowType)
    {
        return Flows.FirstOrDefault(f => f.FlowType.Equals(flowType, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Gets all selected flow types.
    /// </summary>
    public IEnumerable<string> GetSelectedFlowTypes()
    {
        return Flows.Where(f => f.IsSelected).Select(f => f.FlowType);
    }
}

/// <summary>
/// Metrics display for a single flow.
/// </summary>
public class FlowMetricsDisplay : ViewModelBase
{
    private double _bytesPerSecond;
    private double _packetsPerSecond;
    private DateTimeOffset? _lastTimestamp;
    private string _status = "Not monitored";
    private bool _isReceiving;
    private bool _isMonitored;

    private long _lastSeqNumber;

    public string FlowType { get; }

    public double BytesPerSecond
    {
        get => _bytesPerSecond;
        set
        {
            if (SetProperty(ref _bytesPerSecond, value))
                OnPropertyChanged(nameof(BandwidthDisplay));
        }
    }

    public double PacketsPerSecond
    {
        get => _packetsPerSecond;
        set
        {
            if (SetProperty(ref _packetsPerSecond, value))
                OnPropertyChanged(nameof(PpsDisplay));
        }
    }

    public DateTimeOffset? LastTimestamp
    {
        get => _lastTimestamp;
        set => SetProperty(ref _lastTimestamp, value);
    }

    public long LastSeqNumber
    {
        get => _lastSeqNumber;
        set
        {
            if (SetProperty(ref _lastSeqNumber, value))
                OnPropertyChanged(nameof(LastPacketDisplay));
        }
    }

    public string Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
                OnPropertyChanged(nameof(StatusDisplay));
        }
    }

    public bool IsReceiving
    {
        get => _isReceiving;
        set => SetProperty(ref _isReceiving, value);
    }

    public bool IsMonitored
    {
        get => _isMonitored;
        set => SetProperty(ref _isMonitored, value);
    }

    public FlowMetricsDisplay(string flowType)
    {
        FlowType = flowType;
    }

    // Display properties
    public string PpsDisplay => $"PPS: {PacketsPerSecond:F0}";

    public string BandwidthDisplay
    {
        get
        {
            if (BytesPerSecond >= 1_000_000)
                return $"BW: {BytesPerSecond / 1_000_000:F2} MB/s";
            if (BytesPerSecond >= 1_000)
                return $"BW: {BytesPerSecond / 1_000:F1} KB/s";
            return $"BW: {BytesPerSecond:F0} B/s";
        }
    }

    public string LastPacketDisplay
    {
        get
        {
            if (LastSeqNumber == 0)
                return "Seq: --";

            return $"Seq: {LastSeqNumber}";
        }
    }

    public string StatusDisplay => $"Status: {Status}";
}

/// <summary>
/// Container for a single channel with dynamic flows.
/// </summary>
public class ChannelContainer : ViewModelBase
{
    private bool _isVisible;

    public string ChannelName { get; }

    /// <summary>
    /// Dynamic collection of flow metrics displays.
    /// </summary>
    public ObservableCollection<FlowMetricsDisplay> Flows { get; } = new();

    public bool IsVisible
    {
        get => _isVisible;
        set => SetProperty(ref _isVisible, value);
    }

    public ChannelContainer(string channelName, IEnumerable<string> flowTypes)
    {
        ChannelName = channelName;

        foreach (var flowType in flowTypes)
        {
            Flows.Add(new FlowMetricsDisplay(flowType));
        }
    }

    public FlowMetricsDisplay? GetFlow(string flowType)
    {
        return Flows.FirstOrDefault(f => f.FlowType.Equals(flowType, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// Row containing two channel containers (left and right columns).
/// </summary>
public class ChannelRow : ViewModelBase
{
    public ChannelContainer? LeftChannel { get; set; }
    public ChannelContainer? RightChannel { get; set; }
}

/// <summary>
/// Represents a global flow toggle that affects all channels.
/// </summary>
public class GlobalFlowToggle : ViewModelBase
{
    private bool _isSelected;
    private readonly Action<string, bool> _onToggleChanged;

    public string FlowType { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                _onToggleChanged(FlowType, value);
            }
        }
    }

    public GlobalFlowToggle(string flowType, Action<string, bool> onToggleChanged)
    {
        FlowType = flowType;
        _onToggleChanged = onToggleChanged;
    }
}
