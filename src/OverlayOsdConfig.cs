using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public class OverlayMetricSpec
{
    public string Id { get; set; }
    public string Category { get; set; }
    public string Label { get; set; }
    public string Description { get; set; }
    public bool DefaultEnabled { get; set; }
}

public class OverlayOsdConfig
{
    public bool Enabled { get; set; }
    public bool StartWithApp { get; set; }
    public string LayoutMode { get; set; } = "Vertical";       // Vertical | Horizontal
    public string ColorPreset { get; set; } = "Afterburner";   // Afterburner | Ignite | NeonGreen | CleanWhite
    public string PositionPreset { get; set; } = "TopLeft";    // TopLeft | TopRight | BottomLeft | BottomRight | Custom
    public string TargetMonitor { get; set; } = "Auto";        // Auto (follow game monitor) | \\.\DISPLAY1 | \\.\DISPLAY2 ...
    public bool RtssMirrorEnabled { get; set; } = true;        // Mirror to RTSSSharedMemoryV2 automatically if RTSS is running
    public double CustomLeft { get; set; } = 16;
    public double CustomTop { get; set; } = 16;
    public int FontSize { get; set; } = 13;                    // 11..20
    public int BgOpacityPercent { get; set; } = 65;            // 0..90
    public bool ClickThrough { get; set; } = true;
    public bool HotkeyAltF10 { get; set; } = true;
    public HashSet<string> VisibleMetrics { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public static readonly OverlayMetricSpec[] Catalog =
    {
        new OverlayMetricSpec { Id = "fps",             Category = "Desempenho / FPS", Label = "FPS (Quadros/s)",            Description = "Taxa de quadros ao vivo via ETW DXGI (PresentMon, sem injeção de DLL).", DefaultEnabled = true },
        new OverlayMetricSpec { Id = "fps_1low",        Category = "Desempenho / FPS", Label = "1% Low FPS",                 Description = "Média dos 1% piores quadros para detectar microtravamentos (stuttering).", DefaultEnabled = true },
        new OverlayMetricSpec { Id = "frametime",       Category = "Desempenho / FPS", Label = "Frame Time (ms)",            Description = "Tempo médio em milissegundos de cada quadro renderizado.", DefaultEnabled = true },
        new OverlayMetricSpec { Id = "frametime_graph", Category = "Desempenho / FPS", Label = "Gráfico de Frame Time",      Description = "Mini linha de estabilidade de quadro ao vivo (igual RTSS/Afterburner).", DefaultEnabled = true },

        new OverlayMetricSpec { Id = "gpu_usage",       Category = "GPU (Vídeo)",      Label = "GPU — Uso (%)",              Description = "Percentual de utilização atual da placa de vídeo.", DefaultEnabled = true },
        new OverlayMetricSpec { Id = "gpu_temp",        Category = "GPU (Vídeo)",      Label = "GPU — Temperatura (°C)",     Description = "Temperatura térmica nativa WDDM sem driver de kernel.", DefaultEnabled = true },
        new OverlayMetricSpec { Id = "gpu_vram",        Category = "GPU (Vídeo)",      Label = "GPU — VRAM (Usada / Total)", Description = "Memória de vídeo consumida em relação ao total da GPU (ex.: 2,4 / 8,0 GB).", DefaultEnabled = true },
        new OverlayMetricSpec { Id = "gpu_power",       Category = "GPU (Vídeo)",      Label = "GPU — Consumo (W) & Modelo", Description = "Potência em Watts reportada pelo WDDM e nome da GPU.", DefaultEnabled = false },

        new OverlayMetricSpec { Id = "cpu_usage",       Category = "CPU (Processador)",Label = "CPU — Uso Total (%)",        Description = "Carga geral do processador em tempo real.", DefaultEnabled = true },
        new OverlayMetricSpec { Id = "cpu_clock",       Category = "CPU (Processador)",Label = "CPU — Clock Real (GHz)",     Description = "Frequência boost efetiva do processador (% Processor Performance).", DefaultEnabled = true },
        new OverlayMetricSpec { Id = "cpu_cores",       Category = "CPU (Processador)",Label = "CPU — Núcleos & Threads",    Description = "Quantidade de núcleos físicos e threads lógicas do seu processador (ex.: 6C / 12T).", DefaultEnabled = true },
        new OverlayMetricSpec { Id = "cpu_model",       Category = "CPU (Processador)",Label = "CPU — Modelo",               Description = "Nome completo da CPU detectada (ex.: AMD Ryzen 5 2600).", DefaultEnabled = false },

        new OverlayMetricSpec { Id = "ram_usage",       Category = "Memória RAM",      Label = "RAM — Uso (GB e %)",         Description = "Memória RAM em uso ativo, total instalado e percentual (ex.: 8,4 / 24,0 GB • 35%).", DefaultEnabled = true },
        new OverlayMetricSpec { Id = "ram_detail",      Category = "Memória RAM",      Label = "RAM — Total, Livre & Standby",Description = "Detalhamento de quanto de RAM total o PC tem, memória livre imediata e Standby Cache.", DefaultEnabled = true },

        new OverlayMetricSpec { Id = "net_ping",        Category = "Rede & Sistema",   Label = "Rede — Ping & Jitter (ms)",  Description = "Latência ICMP em tempo real para 1.1.1.1 e variação (Jitter).", DefaultEnabled = true },
        new OverlayMetricSpec { Id = "net_speed",       Category = "Rede & Sistema",   Label = "Rede — Download / Upload",   Description = "Tráfego instantâneo da placa de rede em Mbps.", DefaultEnabled = false },
        new OverlayMetricSpec { Id = "disk_free",       Category = "Rede & Sistema",   Label = "Disco — Espaço Livre (C:)",  Description = "Armazenamento livre e total na unidade do sistema.", DefaultEnabled = false },
        new OverlayMetricSpec { Id = "clock_uptime",    Category = "Rede & Sistema",   Label = "Hora Atual & Uptime",        Description = "Relógio com segundos (HH:mm:ss) e tempo ligado do computador.", DefaultEnabled = false },
        new OverlayMetricSpec { Id = "timer_islc",      Category = "Rede & Sistema",   Label = "Timer Resolution (ISLC)",    Description = "Resolução atual do timer do Windows (ex.: 0,50 ms).", DefaultEnabled = false }
    };

    public static OverlayOsdConfig CreateDefault()
    {
        var cfg = new OverlayOsdConfig();
        foreach (var m in Catalog)
            if (m.DefaultEnabled) cfg.VisibleMetrics.Add(m.Id);
        return cfg;
    }

    public static void ApplyPreset(OverlayOsdConfig cfg, string preset)
    {
        if (cfg == null) return;
        cfg.VisibleMetrics.Clear();
        switch ((preset ?? "").ToLowerInvariant())
        {
            case "compact":
                foreach (var id in new[] { "fps", "frametime", "gpu_usage", "gpu_temp", "cpu_usage", "ram_usage" })
                    cfg.VisibleMetrics.Add(id);
                break;
            case "all":
                foreach (var m in Catalog) cfg.VisibleMetrics.Add(m.Id);
                break;
            case "none":
                break;
            default: // afterburner gamer
                foreach (var m in Catalog)
                    if (m.DefaultEnabled) cfg.VisibleMetrics.Add(m.Id);
                break;
        }
    }

    private static string ConfigPath => Path.Combine(Engine.Root, "overlay_osd.cfg");

    public static OverlayOsdConfig Load()
    {
        var cfg = CreateDefault();
        try
        {
            if (!File.Exists(ConfigPath)) return cfg;
            foreach (var raw in File.ReadAllLines(ConfigPath))
            {
                int eq = raw.IndexOf('=');
                if (eq <= 0) continue;
                string k = raw.Substring(0, eq).Trim();
                string v = raw.Substring(eq + 1).Trim();
                if (k == "StartWithApp" && bool.TryParse(v, out bool b1)) cfg.StartWithApp = b1;
                else if (k == "LayoutMode" && (v == "Vertical" || v == "Horizontal")) cfg.LayoutMode = v;
                else if (k == "ColorPreset") cfg.ColorPreset = v;
                else if (k == "PositionPreset") cfg.PositionPreset = v;
                else if (k == "TargetMonitor" && !string.IsNullOrWhiteSpace(v)) cfg.TargetMonitor = v;
                else if (k == "RtssMirrorEnabled" && bool.TryParse(v, out bool bRtss)) cfg.RtssMirrorEnabled = bRtss;
                else if (k == "CustomLeft" && double.TryParse(v, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double cl)) cfg.CustomLeft = cl;
                else if (k == "CustomTop" && double.TryParse(v, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double ct)) cfg.CustomTop = ct;
                else if (k == "FontSize" && int.TryParse(v, out int fs)) cfg.FontSize = Math.Max(11, Math.Min(20, fs));
                else if (k == "BgOpacityPercent" && int.TryParse(v, out int op)) cfg.BgOpacityPercent = Math.Max(0, Math.Min(90, op));
                else if (k == "ClickThrough" && bool.TryParse(v, out bool b2)) cfg.ClickThrough = b2;
                else if (k == "HotkeyAltF10" && bool.TryParse(v, out bool b3)) cfg.HotkeyAltF10 = b3;
                else if (k == "VisibleMetrics")
                {
                    cfg.VisibleMetrics.Clear();
                    foreach (var part in v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string id = part.Trim();
                        if (Catalog.Any(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase)))
                            cfg.VisibleMetrics.Add(id);
                    }
                }
            }
        }
        catch { }
        return cfg;
    }

    public static void Save(OverlayOsdConfig cfg)
    {
        if (cfg == null) return;
        try
        {
            Directory.CreateDirectory(Engine.Root);
            File.WriteAllLines(ConfigPath, new[]
            {
                $"StartWithApp={cfg.StartWithApp}",
                $"LayoutMode={cfg.LayoutMode}",
                $"ColorPreset={cfg.ColorPreset}",
                $"PositionPreset={cfg.PositionPreset}",
                $"TargetMonitor={cfg.TargetMonitor}",
                $"RtssMirrorEnabled={cfg.RtssMirrorEnabled}",
                $"CustomLeft={cfg.CustomLeft.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
                $"CustomTop={cfg.CustomTop.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
                $"FontSize={cfg.FontSize}",
                $"BgOpacityPercent={cfg.BgOpacityPercent}",
                $"ClickThrough={cfg.ClickThrough}",
                $"HotkeyAltF10={cfg.HotkeyAltF10}",
                $"VisibleMetrics={string.Join(",", cfg.VisibleMetrics)}"
            });
        }
        catch { }
    }
}
