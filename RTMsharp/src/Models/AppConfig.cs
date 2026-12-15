using System.Collections.Generic;
using System.ComponentModel;
using Newtonsoft.Json;

namespace RTMsharp.Models;

/// <summary>
/// On-disk launcher configuration, in AOSharp's config.json shape: a Plugins map keyed by plugin id
/// and a list of named Profiles that reference plugin ids. (Serialized with Newtonsoft.Json, as the
/// original did.)
/// </summary>
public sealed class AppConfig
{
    [JsonProperty("Plugins")]
    public Dictionary<string, PluginEntry> Plugins { get; set; } = new Dictionary<string, PluginEntry>();

    [JsonProperty("Profiles")]
    public List<Profile> Profiles { get; set; } = new List<Profile>();

    /// <summary>Optional RTMsharp addition: remembered path to the Anarchy Online client.</summary>
    [JsonProperty("ClientPath", NullValueHandling = NullValueHandling.Ignore)]
    public string? ClientPath { get; set; }

    /// <summary>
    /// RTMsharp addition: load copies of the plugins (shadow\...) instead of the build output, so the
    /// DLLs aren't locked and can be rebuilt while injected.
    /// </summary>
    [JsonProperty("ShadowCopy", DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool ShadowCopy { get; set; }

    /// <summary>RTMsharp addition: reload injected plugins automatically when their DLL is rebuilt (needs ShadowCopy).</summary>
    [JsonProperty("AutoReload", DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool AutoReload { get; set; }

    /// <summary>
    /// RTMsharp addition (1.5): unload a client's plugins when its character logs out to character
    /// select, and restore them when the same character logs back in. On by default (also for older
    /// config files): AOSharp's hooks crash the client when it goes Back to account selection.
    /// </summary>
    [JsonProperty("EjectOnLogout")]
    public bool EjectOnLogout { get; set; } = true;

    /// <summary>
    /// RTMsharp addition (1.5): start parameters for the AO button, e.g. "IA&lt;address&gt; IP&lt;port&gt; DU".
    /// Empty or missing starts the game without parameters.
    /// </summary>
    [JsonProperty("LaunchArguments", NullValueHandling = NullValueHandling.Ignore)]
    public string? LaunchArguments { get; set; }

    /// <summary>RTMsharp addition (1.5): the main window's last size and position.</summary>
    [JsonProperty("Window", NullValueHandling = NullValueHandling.Ignore)]
    public WindowPlacement? Window { get; set; }
}

/// <summary>Where the main window was when RTMsharp last closed (normal-state bounds).</summary>
public sealed class WindowPlacement
{
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public bool Maximized { get; set; }
}

public sealed class PluginEntry
{
    [JsonProperty("Name")]
    public string Name { get; set; } = "";

    [JsonProperty("Version")]
    public string Version { get; set; } = "1.0.0.0";

    [JsonProperty("Path")]
    public string Path { get; set; } = "";
}

public sealed class Profile : INotifyPropertyChanged
{
    private bool _autoInject;
    private bool _online;
    private string _name = "";

    /// <summary>Runtime only (not saved): this character is currently logged into the game.</summary>
    [JsonIgnore]
    public bool Online
    {
        get => _online;
        set
        {
            if (_online == value) return;
            _online = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Online)));
        }
    }

    private bool _injected;

    /// <summary>Runtime only (not saved): RTMsharp has an open IPC session with this character's client.</summary>
    [JsonIgnore]
    public bool Injected
    {
        get => _injected;
        set
        {
            if (_injected == value) return;
            _injected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Injected)));
        }
    }

    [JsonProperty("Name")]
    public string Name
    {
        get => _name;
        set
        {
            if (_name == value) return;
            _name = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
        }
    }

    [JsonProperty("EnabledPlugins")]
    public List<string> EnabledPlugins { get; set; } = new List<string>();

    /// <summary>
    /// When true, RTMsharp auto-injects this profile's plugins as soon as it detects this character's
    /// Anarchy Online client — no manual "Inject" click. Per-character on/off toggle; persisted.
    /// </summary>
    [JsonProperty("AutoInject")]
    public bool AutoInject
    {
        get => _autoInject;
        set
        {
            if (_autoInject == value) return;
            _autoInject = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AutoInject)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
