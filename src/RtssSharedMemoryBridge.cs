using System;
using System.IO.MemoryMappedFiles;
using System.Text;

/// <summary>
/// Official Guru3D RivaTuner Statistics Server (RTSS) Shared Memory v2 bridge ("RTSSSharedMemoryV2").
/// - Zero DLL injection performed by Ignite Pro (100% Vanguard / EAC / BattlEye safe).
/// - When RTSS is running on the PC (even without MSI Afterburner open!), Ignite Pro mirrors the
///   exact selected metrics straight into RTSS's whitelisted DirectX 9/11/12/Vulkan/OpenGL hook,
///   rendering ON TOP OF Exclusive Fullscreen games identically to MSI Afterburner!
/// - When RTSS is not running, Ignite Pro seamlessly uses its Native Topmost v2 OSD window.
/// </summary>
public static class RtssSharedMemoryBridge
{
    private const string MapName = "RTSSSharedMemoryV2";
    private const string OwnerId = "IgniteProOSD";
    private const uint SigBig = 0x52545353;    // 'RTSS'
    private const uint SigLittle = 0x53535452; // 'SSTR'

    public static bool IsRtssRunning()
    {
        try
        {
            using (var mmf = MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.Read))
            using (var acc = mmf.CreateViewAccessor(0, 36, MemoryMappedFileAccess.Read))
            {
                uint sig = acc.ReadUInt32(0);
                uint ver = acc.ReadUInt32(4);
                return (sig == SigBig || sig == SigLittle) && ver >= 0x00020000;
            }
        }
        catch { return false; }
    }

    public static bool UpdateOsd(string formattedText)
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

                // Two-pass search: pass 0 = existing IgniteProOSD slot, pass 1 = first free slot (skip slot 0 reserved for RTSS itself)
                for (int pass = 0; pass < 2; pass++)
                {
                    for (uint i = 1; i < osdArrSize; i++)
                    {
                        long entryOffset = osdArrOffset + (long)i * osdEntrySize;
                        using (var entry = mmf.CreateViewAccessor(entryOffset, osdEntrySize, MemoryMappedFileAccess.ReadWrite))
                        {
                            byte[] ownerBuf = new byte[256];
                            entry.ReadArray(256, ownerBuf, 0, 256);
                            string owner = ReadNullTerminatedAscii(ownerBuf);

                            bool match = (pass == 0 && string.Equals(owner, OwnerId, StringComparison.Ordinal))
                                      || (pass == 1 && string.IsNullOrEmpty(owner));
                            if (!match) continue;

                            // Claim owner
                            WriteFixedAscii(entry, 256, 256, OwnerId);

                            // Write legacy szOSD[256] (offset 0) + extended szOSDEx[4096] (offset 512) if v2.7+
                            string safeText = formattedText ?? "";
                            if (ver >= 0x00020007 && osdEntrySize >= 512 + 4096)
                            {
                                WriteFixedAscii(entry, 0, 256, safeText.Length > 255 ? safeText.Substring(0, 255) : safeText);
                                WriteFixedAscii(entry, 512, 4096, safeText);
                            }
                            else
                            {
                                WriteFixedAscii(entry, 0, 256, safeText);
                            }

                            // Increment dwOSDFrame (offset 32) so RTSS redraws immediately
                            uint frame = hdr.ReadUInt32(32);
                            hdr.Write(32, unchecked(frame + 1));
                            return true;
                        }
                    }
                }
            }
        }
        catch { }
        return false;
    }

    public static void ReleaseOsd()
    {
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
                        byte[] ownerBuf = new byte[256];
                        entry.ReadArray(256, ownerBuf, 0, 256);
                        if (!string.Equals(ReadNullTerminatedAscii(ownerBuf), OwnerId, StringComparison.Ordinal))
                            continue;

                        WriteFixedAscii(entry, 0, 256, "");
                        WriteFixedAscii(entry, 256, 256, "");
                        if (ver >= 0x00020007 && osdEntrySize >= 512 + 4096)
                            WriteFixedAscii(entry, 512, 4096, "");

                        uint frame = hdr.ReadUInt32(32);
                        hdr.Write(32, unchecked(frame + 1));
                        break;
                    }
                }
            }
        }
        catch { }
    }

    private static string ReadNullTerminatedAscii(byte[] buf)
    {
        int len = Array.IndexOf(buf, (byte)0);
        if (len < 0) len = buf.Length;
        return len == 0 ? "" : Encoding.ASCII.GetString(buf, 0, len);
    }

    private static void WriteFixedAscii(MemoryMappedViewAccessor acc, long offset, int capacity, string value)
    {
        byte[] dst = new byte[capacity];
        if (!string.IsNullOrEmpty(value))
        {
            byte[] src = Encoding.ASCII.GetBytes(value);
            int copy = Math.Min(src.Length, capacity - 1);
            Buffer.BlockCopy(src, 0, dst, 0, copy);
        }
        acc.WriteArray(offset, dst, 0, capacity);
    }
}
