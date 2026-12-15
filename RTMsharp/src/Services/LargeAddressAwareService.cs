using System;
using System.IO;

namespace RTMsharp.Services;

/// <summary>
/// Reproduces AOSharp's "Large Address Aware" tweak. Anarchy Online is a 32-bit client; setting
/// the IMAGE_FILE_LARGE_ADDRESS_AWARE flag (0x0020) in the PE COFF header lets it use up to ~4 GB
/// of address space instead of ~2 GB. We flip exactly that bit in the target client exe.
///
/// PE layout used here:
///   - e_lfanew (DWORD) at file offset 0x3C points at the PE signature "PE\0\0".
///   - IMAGE_FILE_HEADER begins right after the 4-byte signature.
///   - Characteristics (WORD) sits 18 bytes into IMAGE_FILE_HEADER
///     => absolute offset = e_lfanew + 4 + 18 = e_lfanew + 22.
/// </summary>
public static class LargeAddressAwareService
{
    private const int E_LFANEW_OFFSET = 0x3C;
    private const int CHARACTERISTICS_FROM_SIGNATURE = 4 + 18; // signature + offsetof(Characteristics)
    private const ushort LARGE_ADDRESS_AWARE = 0x0020;

    public enum State { NotApplied, Applied, NotAPe }

    /// <summary>Read the current LAA state of a PE buffer without modifying it.</summary>
    public static State Inspect(byte[] pe)
    {
        if (!TryGetCharacteristicsOffset(pe, out int off)) return State.NotAPe;
        ushort ch = (ushort)(pe[off] | (pe[off + 1] << 8));
        return (ch & LARGE_ADDRESS_AWARE) != 0 ? State.Applied : State.NotApplied;
    }

    /// <summary>
    /// Set the LAA bit in a PE buffer. Returns true if the buffer changed (false if it was already
    /// set, or not a PE). Pure/in-memory so it is unit-testable.
    /// </summary>
    public static bool ApplyToBuffer(byte[] pe)
    {
        if (!TryGetCharacteristicsOffset(pe, out int off)) return false;
        ushort ch = (ushort)(pe[off] | (pe[off + 1] << 8));
        if ((ch & LARGE_ADDRESS_AWARE) != 0) return false;
        ch |= LARGE_ADDRESS_AWARE;
        pe[off] = (byte)(ch & 0xFF);
        pe[off + 1] = (byte)((ch >> 8) & 0xFF);
        return true;
    }

    /// <summary>Apply the tweak to a file on disk. Writes a .bak copy first. Returns the new state.</summary>
    public static State ApplyToFile(string path, bool backup = true)
    {
        var bytes = File.ReadAllBytes(path);
        var before = Inspect(bytes);
        if (before == State.NotAPe) return State.NotAPe;
        if (before == State.Applied) return State.Applied;

        if (backup)
        {
            var bak = path + ".bak";
            if (!File.Exists(bak)) File.Copy(path, bak);
        }
        ApplyToBuffer(bytes);
        File.WriteAllBytes(path, bytes);
        return State.Applied;
    }

    private static bool TryGetCharacteristicsOffset(byte[] pe, out int offset)
    {
        offset = 0;
        if (pe.Length < 0x40) return false;
        if (pe[0] != (byte)'M' || pe[1] != (byte)'Z') return false;

        int eLfanew = pe[E_LFANEW_OFFSET]
                      | (pe[E_LFANEW_OFFSET + 1] << 8)
                      | (pe[E_LFANEW_OFFSET + 2] << 16)
                      | (pe[E_LFANEW_OFFSET + 3] << 24);

        if (eLfanew <= 0 || eLfanew + 24 > pe.Length) return false;
        if (pe[eLfanew] != (byte)'P' || pe[eLfanew + 1] != (byte)'E'
            || pe[eLfanew + 2] != 0 || pe[eLfanew + 3] != 0) return false;

        offset = eLfanew + CHARACTERISTICS_FROM_SIGNATURE;
        return offset + 1 < pe.Length;
    }
}
