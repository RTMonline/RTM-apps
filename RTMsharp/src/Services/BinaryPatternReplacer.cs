using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RTMsharp.Services;

/// <summary>
/// Reproduces AOSharp's BinaryPatternReplacer. A pattern is space-separated bytes where "??" is a
/// wildcard, e.g. "E8 ?? ?? ?? ?? 84 C0 75 ?? 8B CF". Used by the Large-Address-Aware tweak to
/// disable the client's integrity check: it searches Anarchy.exe for the real find-pattern and
/// overwrites it with a NOP/jmp replace-pattern (wildcards in the replace keep the original byte).
///
/// Real patterns observed in AOSharp.Tweaks.LargeAddressAwareTweak (.ctor, token 0x06000093):
///   find    = "E8 ?? ?? ?? ?? 84 C0 75 ?? 39 1D ?? ?? ?? ?? 75 ?? 8B CF"
///   replace = "90 90 90 90 90 90 90 EB ?? 39 1D ?? ?? ?? ?? ?? ?? ?? ??"
/// </summary>
public sealed class BinaryPatternReplacer
{
    private readonly (byte value, bool wild)[] _find;
    private readonly (byte value, bool wild)[] _replace;

    public BinaryPatternReplacer(string findPattern, string replacePattern)
    {
        _find = Parse(findPattern);
        _replace = Parse(replacePattern);
    }

    private static (byte, bool)[] Parse(string pattern) =>
        pattern.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
               .Select(t => t == "??" ? ((byte)0, true) : (Convert.ToByte(t, 16), false))
               .ToArray();

    /// <summary>Offsets in <paramref name="data"/> where the find-pattern matches.</summary>
    public List<long> Find(byte[] data)
    {
        var hits = new List<long>();
        for (long i = 0; i + _find.Length <= data.LongLength; i++)
        {
            bool ok = true;
            for (int j = 0; j < _find.Length; j++)
            {
                var (v, w) = _find[j];
                if (!w && data[i + j] != v) { ok = false; break; }
            }
            if (ok) hits.Add(i);
        }
        return hits;
    }

    /// <summary>Find the pattern; if <paramref name="replace"/>, overwrite each hit with the replace-pattern.</summary>
    public List<long> FindAndReplace(byte[] data, bool replace)
    {
        var hits = Find(data);
        if (replace)
        {
            foreach (var off in hits)
                for (int j = 0; j < _replace.Length; j++)
                {
                    var (v, w) = _replace[j];
                    if (!w) data[off + j] = v;
                }
        }
        return hits;
    }

    /// <summary>File wrapper matching the original's FindAndReplace(path, bool).</summary>
    public List<long> FindAndReplace(string path, bool replace)
    {
        var data = File.ReadAllBytes(path);
        var hits = FindAndReplace(data, replace);
        if (replace && hits.Count > 0) File.WriteAllBytes(path, data);
        return hits;
    }
}
