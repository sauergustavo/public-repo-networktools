using System.IO;

namespace Zapdos.Config;

/// <summary>
/// Simple YAML parser for exchange configuration files.
/// Parses the official B3 YAML schema with channels as "Canal N" keys.
/// </summary>
public static class YamlConfigLoader
{
    public static ExchangeConfig LoadFromFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Config file path cannot be empty", nameof(filePath));

        // 1. Canonicalize paths to detect traversal
        var fullPath = Path.GetFullPath(filePath);
        var baseDir = Path.GetFullPath(GetExchangesFolder());

        // 2. Validate strict containment in allowed folder
        if (!fullPath.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                $"Access denied: configuration files must be within the exchanges folder. " +
                $"Requested: {fullPath}, Allowed base: {baseDir}");
        }

        // 3. Validate extension
        var extension = Path.GetExtension(fullPath).ToLowerInvariant();
        if (extension != ".yaml" && extension != ".yml")
            throw new ArgumentException("Invalid file extension. Only .yaml or .yml files are allowed.", nameof(filePath));

        // 4. Block symbolic links (security)
        if (File.Exists(fullPath))
        {
            var fileInfo = new FileInfo(fullPath);
            if ((fileInfo.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new UnauthorizedAccessException("Symbolic links and junction points are not allowed for security reasons.");

            // 5. File size limit (Protection against DoS)
            const long MaxFileSizeBytes = 5 * 1024 * 1024; // 5 MB
            if (fileInfo.Length > MaxFileSizeBytes)
            {
                throw new InvalidOperationException(
                    $"Configuration file is too large ({fileInfo.Length} bytes). " +
                    $"Maximum allowed size is {MaxFileSizeBytes} bytes (5 MB).");
            }
        }
        else
        {
            throw new FileNotFoundException($"Exchange configuration file not found: {fullPath}");
        }

        var lines = File.ReadAllLines(fullPath);

        // 6. Line count limit (Protection against DoS)
        const int MaxLineCount = 50000;
        if (lines.Length > MaxLineCount)
        {
            throw new InvalidOperationException(
                $"Configuration file has too many lines ({lines.Length}). " +
                $"Maximum allowed is {MaxLineCount} lines.");
        }

        return ParseYaml(lines);
    }

    private static ExchangeConfig ParseYaml(string[] lines)
    {
        var config = new ExchangeConfig();
        string? currentChannelName = null;
        string? currentFlowType = null;

        // Limits for DoS protection
        const int MaxIndentLevel = 20;
        const int MaxChannelsPerExchange = 1000;

        foreach (var rawLine in lines)
        {
            var line = rawLine.TrimEnd();
            if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith('#'))
                continue;

            var indent = GetIndentLevel(line);

            // Validation: Excessive indentation
            if (indent > MaxIndentLevel * 2)
            {
                throw new InvalidOperationException(
                    $"Configuration file has excessive indentation (level {indent}). " +
                    $"Maximum allowed is {MaxIndentLevel * 2}. This may indicate a malformed file.");
            }

            var trimmed = line.Trim();

            // Root: exchange name
            if (indent == 0 && trimmed.StartsWith("exchange:"))
            {
                config.Exchange = ExtractValue(trimmed);
            }
            // Level 1: channels (skip, just a container)
            else if (indent == 0 && trimmed == "channels:")
            {
                continue;
            }
            // Level 2: Channel name (e.g., "Canal 1":, "Canal 2":)
            else if (indent == 2 && trimmed.EndsWith(':'))
            {
                // Extract channel name, removing quotes if present
                currentChannelName = ExtractKeyName(trimmed);

                // Validation: Duplicate channel
                if (config.Channels.ContainsKey(currentChannelName))
                {
                    throw new InvalidOperationException(
                        $"Duplicate channel name found: '{currentChannelName}'. " +
                        $"Each channel must have a unique name.");
                }

                config.Channels[currentChannelName] = new ChannelFlows();
                currentFlowType = null;
            }
            // Level 3: Flow type (any type defined in YAML - Incremental, Instrument, MarketRecovery, etc.)
            else if (indent == 4 && trimmed.EndsWith(':') && currentChannelName != null)
            {
                currentFlowType = ExtractKeyName(trimmed);
                var channel = config.Channels[currentChannelName];

                // Cria dinamicamente o endpoint se ainda não existir
                if (channel.GetFlowByType(currentFlowType) == null)
                {
                    channel[currentFlowType] = new FlowEndpointConfig();
                }
            }
            // Level 4: multicast_ip or port
            else if (indent == 6 && currentChannelName != null && currentFlowType != null)
            {
                var flowEndpoint = config.Channels[currentChannelName].GetFlowByType(currentFlowType);
                if (flowEndpoint == null) continue;

                if (trimmed.StartsWith("multicast_ip:"))
                {
                    flowEndpoint.MulticastIp = ExtractValue(trimmed);
                }
                else if (trimmed.StartsWith("port:"))
                {
                    if (int.TryParse(ExtractValue(trimmed), out var port))
                    {
                        flowEndpoint.Port = port;
                    }
                }
            }
        }

        // Validation: Too many channels
        if (config.Channels.Count > MaxChannelsPerExchange)
        {
            throw new InvalidOperationException(
                $"Configuration file defines too many channels ({config.Channels.Count}). " +
                $"Maximum allowed is {MaxChannelsPerExchange} channels.");
        }

        return config;
    }

    private static int GetIndentLevel(string line)
    {
        int indent = 0;
        foreach (var c in line)
        {
            if (c == ' ') indent++;
            else if (c == '\t') indent += 2; // Tab conta como 2 espaços
            else break;
        }
        return indent;
    }

    /// <summary>
    /// Extracts the key name from a YAML line like '"Canal 1":' or 'Incremental:'.
    /// </summary>
    private static string ExtractKeyName(string line)
    {
        var colonIndex = line.LastIndexOf(':');
        if (colonIndex < 0) return line.Trim();

        var key = line[..colonIndex].Trim();

        // Remove surrounding quotes if present
        if (key.StartsWith('"') && key.EndsWith('"'))
            key = key[1..^1];

        return key;
    }

    private static string ExtractValue(string line)
    {
        var colonIndex = line.IndexOf(':');
        if (colonIndex < 0) return string.Empty;

        var value = line[(colonIndex + 1)..].Trim();

        // Remove surrounding quotes if present
        if (value.StartsWith('"') && value.EndsWith('"'))
            value = value[1..^1];

        return value;
    }

    /// <summary>
    /// Gets the path to the exchanges folder.
    /// </summary>
    public static string GetExchangesFolder()
    {
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        var exchangesPath = Path.Combine(baseDir, "exchanges");

        if (!Directory.Exists(exchangesPath))
        {
            var current = new DirectoryInfo(baseDir);
            while (current != null)
            {
                var candidate = Path.Combine(current.FullName, "exchanges");
                if (Directory.Exists(candidate))
                {
                    exchangesPath = candidate;
                    break;
                }
                current = current.Parent;
            }
        }

        return exchangesPath;
    }

    /// <summary>
    /// Lists directories and yaml files in the specified relative path.
    /// </summary>
    public static IReadOnlyList<Zapdos.ViewModels.NavigationItem> GetNavigationItems(string relativePath = "")
    {
        var baseDir = GetExchangesFolder();
        var targetDir = Path.Combine(baseDir, relativePath);

        if (!Directory.Exists(targetDir))
            return [];

        var items = new List<Zapdos.ViewModels.NavigationItem>();

        // 1. Get Directories
        foreach (var dir in Directory.GetDirectories(targetDir))
        {
            items.Add(new Zapdos.ViewModels.NavigationItem
            {
                Name = new DirectoryInfo(dir).Name,
                FullPath = dir,
                Type = Zapdos.ViewModels.NavigationType.Folder
            });
        }

        // 2. Get YAML Files
        foreach (var file in Directory.GetFiles(targetDir, "*.yaml"))
        {
            items.Add(new Zapdos.ViewModels.NavigationItem
            {
                Name = Path.GetFileNameWithoutExtension(file),
                FullPath = file,
                Type = Zapdos.ViewModels.NavigationType.File
            });
        }

        // Sort: Folders first, then Files A-Z
        // Screen out "Manual Test" as it gets special UI placement
        return items
            .Where(i => !i.Name.Equals("Manual Test", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(i => i.Type == Zapdos.ViewModels.NavigationType.Folder)
            .ThenBy(i => i.Name)
            .ToList();
    }

    /// <summary>
    /// Lists available exchange names from YAML files (Legacy/Recursive search if needed, but keeping for compatibility).
    /// </summary>
    public static IReadOnlyList<string> GetAvailableExchanges()
    {
        var folder = GetExchangesFolder();
        if (!Directory.Exists(folder))
            return [];

        return Directory.GetFiles(folder, "*.yaml", SearchOption.AllDirectories) // Updated to recursive just in case legacy call needs it
            .Select(f => Path.GetFileNameWithoutExtension(f))
            .OrderBy(n => n)
            .ToList();
    }

    /// <summary>
    /// Loads an exchange configuration by name.
    /// </summary>
    public static ExchangeConfig LoadExchange(string exchangeName)
    {
        var folder = GetExchangesFolder();
        var filePath = Path.Combine(folder, $"{exchangeName}.yaml");
        return LoadFromFile(filePath);
    }

    /// <summary>
    /// Validates an exchange configuration.
    /// </summary>
    public static (bool IsValid, string? Error) ValidateConfig(ExchangeConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.Exchange))
            return (false, "Exchange name is empty");

        if (config.Channels.Count == 0)
            return (false, "No channels defined");

        foreach (var (channelName, flows) in config.Channels)
        {
            foreach (var (flowType, endpoint) in flows.GetAllFlows())
            {
                if (!endpoint.IsValid())
                {
                    return (false, $"Invalid endpoint for {channelName}/{flowType}");
                }
            }
        }

        return (true, null);
    }
}
