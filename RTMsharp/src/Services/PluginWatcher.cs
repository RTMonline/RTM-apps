using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace RTMsharp.Services;

/// <summary>
/// Watches plugin DLLs on disk and reports when they change (a rebuild). One FileSystemWatcher per
/// folder; events are debounced, because a single build touches the DLL several times and a
/// solution build may rebuild several plugins in a row — they're reported together once things go
/// quiet. <see cref="Changed"/> fires on a thread-pool thread.
/// </summary>
public sealed class PluginWatcher : IDisposable
{
    private readonly object _gate = new object();
    private readonly Dictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly Timer _debounce;
    private bool _disposed;

    /// <summary>Quiet time after the last change before <see cref="Changed"/> fires.</summary>
    public int DebounceMs { get; set; } = 1500;

    /// <summary>The watched plugin paths that changed (full paths, as passed to <see cref="Watch"/>).</summary>
    public event Action<IReadOnlyList<string>>? Changed;

    public PluginWatcher()
    {
        _debounce = new Timer(_ => Fire(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public IReadOnlyCollection<string> Watched { get { lock (_gate) return _files.ToList(); } }

    /// <summary>Replace the set of watched plugin DLLs (empty = watch nothing).</summary>
    public void Watch(IEnumerable<string> pluginPaths)
    {
        lock (_gate)
        {
            if (_disposed) return;
            _files = new HashSet<string>(pluginPaths.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
            var dirs = new HashSet<string>(_files.Select(f => Path.GetDirectoryName(f) ?? ""), StringComparer.OrdinalIgnoreCase);

            foreach (var gone in _watchers.Keys.Where(d => !dirs.Contains(d)).ToList())
            {
                _watchers[gone].Dispose();
                _watchers.Remove(gone);
            }

            foreach (var dir in dirs.Where(d => !_watchers.ContainsKey(d) && Directory.Exists(d)))
            {
                var w = new FileSystemWatcher(dir, "*.dll")
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                    IncludeSubdirectories = false,
                };
                w.Changed += (_, e) => OnPath(e.FullPath);
                w.Created += (_, e) => OnPath(e.FullPath);
                w.Renamed += (_, e) => OnPath(e.FullPath); // MSBuild/linkers often write a temp then rename
                w.EnableRaisingEvents = true;
                _watchers[dir] = w;
            }
        }
    }

    private void OnPath(string path)
    {
        lock (_gate)
        {
            if (_disposed || !_files.Contains(path)) return;
            _pending.Add(path);
            _debounce.Change(DebounceMs, Timeout.Infinite);
        }
    }

    private void Fire()
    {
        List<string> changed;
        lock (_gate)
        {
            changed = _pending.ToList();
            _pending.Clear();
        }
        if (changed.Count == 0) return;
        try { Changed?.Invoke(changed); }
        catch (Exception ex) { AppLog.Write($"Plugin watcher handler failed: {ex}"); }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            foreach (var w in _watchers.Values) w.Dispose();
            _watchers.Clear();
        }
        _debounce.Dispose();
    }
}
