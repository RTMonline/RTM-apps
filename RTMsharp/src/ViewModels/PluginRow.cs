using System;

namespace RTMsharp.ViewModels;

/// <summary>A plugin as shown in the list: library details + whether it is enabled in the active profile.</summary>
public sealed class PluginRow : ObservableObject
{
    private bool _isEnabled;
    public string Id { get; }
    public string Name { get; }
    public string Version { get; }
    public string Path { get; }

    /// <summary>True when the plugin's .dll is missing on disk — surfaced in the UI like the original.</summary>
    public bool PathIsInvalid => !string.IsNullOrWhiteSpace(Path) && !System.IO.File.Exists(Path);

    /// <summary>Hover text for the row: the full path (the row shows it shortened), or why it's red.</summary>
    public string PathToolTip => PathIsInvalid ? $"File not found: {Path}" : Path;

    private readonly Action<PluginRow>? _onToggle;

    public PluginRow(string id, string name, string version, string path, bool enabled, Action<PluginRow>? onToggle)
    {
        Id = id;
        Name = name;
        Version = version;
        Path = path;
        _isEnabled = enabled;
        _onToggle = onToggle;
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (Set(ref _isEnabled, value))
                _onToggle?.Invoke(this);
        }
    }
}
