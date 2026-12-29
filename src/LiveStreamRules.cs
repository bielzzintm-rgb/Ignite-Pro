using System;
using System.Collections.Generic;

public class StreamCoreSplit
{
    public int TotalLogicalCores { get; set; }
    public int GameCoreCount { get; set; }
    public int StreamCoreCount { get; set; }
    public long StreamAffinityMask { get; set; }
}

public class LiveStreamRecommendations
{
    public string GpuVendor { get; set; } = "";
    public string EncoderText { get; set; } = "";
    public string QualityText { get; set; } = "";
    public string GameTipText { get; set; } = "";
}

/// <summary>
/// Pure, dependency-free core rules for Modo Live / Stream (CPU affinity split, anti-cheat shield,
/// hardware encoder recommendations) shared by IgnitePro.exe and the automated test suite.
/// </summary>
public static class LiveStreamRules
{
    public static readonly HashSet<string> HeavyAuxiliaryStreamProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "AISDK_server",
        "TikTok LIVE Studio",
        "tiktok_live_studio",
        "LiveStudioHelper",
        "obs-browser-page",
        "Streamlabs Desktop",
        "Streamlabs OBS",
        "TwitchStudio",
        "TwitchStudioAgent",
        "CEFSharp.BrowserSubprocess"
    };

    public static readonly HashSet<string> KnownStreamingApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "TikTok LIVE Studio",
        "tiktok_live_studio",
        "AISDK_server",
        "obs64",
        "obs32",
        "obs-browser-page",
        "Streamlabs Desktop",
        "Streamlabs OBS",
        "TwitchStudio",
        "XSplit.Core"
    };

    public static readonly HashSet<string> NeverTouchGamesAndAntiCheat = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "vgc", "vgtray", "VALORANT", "VALORANT-Win64-Shipping", "RiotClientServices", "RiotClientUx",
        "EasyAntiCheat", "EasyAntiCheat_EOS", "BEService", "FACEITService", "faceitclient",
        "cs2", "FortniteClient-Win64-Shipping", "r5apex", "cod", "Overwatch", "League of Legends",
        "IgnitePro", "audiodg", "dwm", "explorer", "System", "csrss"
    };

    public static bool IsProcessProtectedFromLiveTweaks(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return true;
        return Rules.IsProtectedProcess(processName) || NeverTouchGamesAndAntiCheat.Contains(processName);
    }

    public static StreamCoreSplit ComputeCoreSplit(int totalLogicalCores)
    {
        int total = Math.Max(2, Math.Min(64, totalLogicalCores));
        int streamCores;
        if (total <= 4) streamCores = 1;
        else if (total <= 8) streamCores = 2;
        else if (total <= 12) streamCores = 4;
        else if (total <= 16) streamCores = 4;
        else streamCores = Math.Max(4, total / 4);

        int gameCores = Math.Max(1, total - streamCores);
        long mask = 0;
        for (int i = gameCores; i < total; i++)
            mask |= (1L << i);

        return new StreamCoreSplit
        {
            TotalLogicalCores = total,
            GameCoreCount = gameCores,
            StreamCoreCount = streamCores,
            StreamAffinityMask = mask
        };
    }

    public static LiveStreamRecommendations BuildRecommendations(string gpuName, int logicalCores, double ramGb)
    {
        string vendor = SoftwareCatalogEngine.DetectGpuVendor(gpuName);
        string encoder;
        if (vendor == "NVIDIA")
            encoder = "Encoder: NVIDIA NVENC (H.264)";
        else if (vendor == "AMD")
            encoder = "Encoder: AMD AMF / HW (H.264)";
        else if (vendor == "Intel")
            encoder = "Encoder: Intel QuickSync (QSV)";
        else
            encoder = "Encoder: Hardware (NVENC / AMF / QSV)";

        string quality = (logicalCores >= 12 && ramGb >= 16)
            ? "Qualidade: 936p60 ou 720p60 (4500–6000k)"
            : "Qualidade: 720p60 (4000–5000k)";

        return new LiveStreamRecommendations
        {
            GpuVendor = vendor,
            EncoderText = encoder,
            QualityText = quality,
            GameTipText = "Valorant: Janela Sem Bordas / OBS Cam"
        };
    }
}
