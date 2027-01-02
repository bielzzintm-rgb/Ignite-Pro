using System;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;

/// <summary>
/// Zero-Exception Guru3D RivaTuner Statistics Server (RTSS) Shared Memory v2 bridge (v9.5).
/// - Uses Win32 OpenFileMapping P/Invoke to check RTSS presence with ZERO exceptions (no 2x/sec FileNotFoundException!).
/// - Applies a 5-second backoff when RTSS is not running, and reuses static byte[] buffers + cached slot index
///   when RTSS IS running (zero per-tick heap allocations!).
/// </summary>
public static class RtssSharedMemoryBridge
{
    private const string MapName = "RTSSSharedMemoryV2";
    private const string OwnerId = "IgniteProOSD";
    private const uint SigBig = 0x52545353;    // 'RTSS'
    private const uint SigLittle = 0x53535452; // 'SSTR'
    private const uint FILE_MAP_READ = 0x0004;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenFileMapping(uint dwDesiredAccess, bool bInheritHandle, string lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    private static DateTime _nextProbeUtc = DateTime.MinValue;
    private static bool _lastProbeAlive;
    private static uint _cachedSlot = 0;
    private static readonly byte[] _ownerScratch = new byte[256];
    private static readonly byte[] _osdLegacyScratch = new byte[256];
    private static readonly byte[] _osdExtScratch = new byte[4096];

    private static bool ProbeMappingExistsNoThrow()
    {
        IntPtr h = OpenFileMapping(FILE_MAP_READ, false, MapName);
        if (h == IntPtr.Zero) return false;
        CloseHandle(h);
        return true;
    }

    public static bool IsRtssRunning(bool forceProbe = false)
    {
        var now = DateTime.UtcNow;
        if (!forceProbe && now < _nextProbeUtc)
            return _lastProbeAlive;

        bool exists = ProbeMappingExistsNoThrow();
        _lastProbeAlive = exists;
        // If absent, back off 5 seconds before next zero-exception probe; if present, re-check every 2s
        _nextProbeUtc = now.AddSeconds(exists ? 2 : 5);
        if (!exists) _cachedSlot = 0;
        return exists;
    }

    public static bool TryUpdateOsd(string formattedText)
    {
        if (!IsRtssRunning()) return false;
        bool ok = UpdateOsdInternal(formattedText);
        if (!ok)
        {
            _lastProbeAlive = false;
            _cachedSlot = 0;
            _nextProbeUtc = DateTime.UtcNow.AddSeconds(5);
        }
        return ok;
    }

    public static bool UpdateOsd(string formattedText) => TryUpdateOsd(formattedText);

    private static bool UpdateOsdInternal(string formattedText)
    {
        try
        {
            using (var mmf = MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.ReadWrite))
            using (var hdr = mmf.CreateViewAccessor(0, 40, MemoryMappedFileAccess.ReadWrite))
            {
                uint sig = hdr.ReadUInt32(0);
                uint ver = hdr.ReadUInt32(4);
                if ((sig != SigBig && sig != SigLittle) || ver < 0x00020000) return false;

                uint osdEntrySize = hdr.ReadUInt32(20);
                uint osdArrOffset = hdr.ReadUInt32(24);
                uint osdArrSize = hdr.ReadUInt32(28);
                if (osdEntrySize < 512 || osdArrSize == 0 || osdArrSize > 64) return false;

                // Fast path: check cached slot first
                if (_cachedSlot >= 1 && _cachedSlot < osdArrSize)
                {
                    if (TryWriteSlot(mmf, hdr, ver, osdEntrySize, osdArrOffset, _cachedSlot, formattedText, expectOwnerOrEmpty: true))
                        return true;
                    _cachedSlot = 0;
                }

                for (int pass = 0; pass < 2; pass++)
                {
                    for (uint i = 1; i < osdArrSize; i++)
                    {
                        if (TryWriteSlot(mmf, hdr, ver, osdEntrySize, osdArrOffset, i, formattedText, expectOwnerOrEmpty: pass == 0))
                        {
                            _cachedSlot = i;
                            return true;
                        }
                    }
                }
            }
        }
        catch { }
        return false;
    }

    private static bool TryWriteSlot(
        MemoryMappedFile mmf, MemoryMappedViewAccessor hdr, uint ver,
        uint osdEntrySize, uint osdArrOffset, uint slotIdx,
        string formattedText, bool expectOwnerOrEmpty)
    {
        long entryOffset = osdArrOffset + (long)slotIdx * osdEntrySize;
        using (var entry = mmf.CreateViewAccessor(entryOffset, osdEntrySize, MemoryMappedFileAccess.ReadWrite))
        {
            entry.ReadArray(256, _ownerScratch, 0, 256);
            string owner = ReadNullTerminatedAscii(_ownerScratch);

            bool match = expectOwnerOrEmpty
                ? string.Equals(owner, OwnerId, StringComparison.Ordinal)
                : string.IsNullOrEmpty(owner);
            if (!match) return false;

            WriteFixedAscii(entry, 256, _ownerScratch, OwnerId);
            string safeText = formattedText ?? "";
            if (ver >= 0x00020007 && osdEntrySize >= 512 + 4096)
            {
                WriteFixedAscii(entry, 0, _osdLegacyScratch, safeText.Length > 255 ? safeText.Substring(0, 255) : safeText);
                WriteFixedAscii(entry, 512, _osdExtScratch, safeText);
            }
            else
            {
                WriteFixedAscii(entry, 0, _osdLegacyScratch, safeText);
            }

            uint frame = hdr.ReadUInt32(32);
            hdr.Write(32, unchecked(frame + 1));
            return true;
        }
    }

    public static void ReleaseOsd()
    {
        if (!ProbeMappingExistsNoThrow()) { _cachedSlot = 0; _lastProbeAlive = false; return; }
        try
        {
            using (var mmf = MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.ReadWrite))
            using (var hdr = mmf.CreateViewAccessor(0, 40, MemoryMappedFileAccess.ReadWrite))
            {
                uint sig = hdr.ReadUInt32(0);
                uint ver = hdr.ReadUInt32(4);
                if ((sig != SigBig && sig != SigLittle) || ver < 0x00020000) return;

                uint osdEntrySize = hdr.ReadUInt32(20);
                uint osdArrOffset = hdr.ReadUInt32(24);
                uint osdArrSize = hdr.ReadUInt32(28);
                if (osdEntrySize < 512 || osdArrSize == 0 || osdArrSize > 64) return;

                for (uint i = 1; i < osdArrSize; i++)
                {
                    long entryOffset = osdArrOffset + (long)i * osdEntrySize;
                    using (var entry = mmf.CreateViewAccessor(entryOffset, osdEntrySize, MemoryMappedFileAccess.ReadWrite))
                    {
                        entry.ReadArray(256, _ownerScratch, 0, 256);
                        if (!string.Equals(ReadNullTerminatedAscii(_ownerScratch), OwnerId, StringComparison.Ordinal))
                            continue;

                        WriteFixedAscii(entry, 0, _osdLegacyScratch, "");
                        WriteFixedAscii(entry, 256, _ownerScratch, "");
                        if (ver >= 0x00020007 && osdEntrySize >= 512 + 4096)
                            WriteFixedAscii(entry, 512, _osdExtScratch, "");

                        uint frame = hdr.ReadUInt32(32);
                        hdr.Write(32, unchecked(frame + 1));
                        break;
                    }
                }
            }
        }
        catch { }
        _cachedSlot = 0;
    }

    private static string ReadNullTerminatedAscii(byte[] buf)
    {
        int len = Array.IndexOf(buf, (byte)0);
        if (len < 0) len = buf.Length;
        return len == 0 ? "" : Encoding.ASCII.GetString(buf, 0, len);
    }

    private static void WriteFixedAscii(MemoryMappedViewAccessor acc, long offset, byte[] scratch, string value)
    {
        Array.Clear(scratch, 0, scratch.Length);
        if (!string.IsNullOrEmpty(value))
        {
            int copy = Encoding.ASCII.GetBytes(value, 0, Math.Min(value.Length, scratch.Length - 1), scratch, 0);
            if (copy < scratch.Length) scratch[copy] = 0;
        }
        acc.WriteArray(offset, scratch, 0, scratch.Length);
    }
}
