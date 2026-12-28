using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;

public class HardwarePartDetail
{
    public string IconKey { get; set; }
    public string Category { get; set; }
    public string ModelName { get; set; }
    public string TechnicalSpecs { get; set; }
    public string PlainExplanation { get; set; }
    public string HowIgniteHelps { get; set; }
}

public static class HardwareInventory
{
    private static List<HardwarePartDetail> _cached;

    public static List<HardwarePartDetail> CollectDetailedParts(TelemetrySnapshot snap)
    {
        if (_cached != null) return _cached;
        var list = new List<HardwarePartDetail>();

        // 1. CPU
        string cpuCache = "";
        try
        {
            using (var s = new ManagementObjectSearcher("SELECT L2CacheSize, L3CacheSize, SocketDesignation FROM Win32_Processor"))
            foreach (ManagementObject o in s.Get())
            {
                string l2 = o["L2CacheSize"] != null ? $"{Convert.ToDouble(o["L2CacheSize"]) / 1024.0:F0} MB L2" : "";
                string l3 = o["L3CacheSize"] != null ? $"{Convert.ToDouble(o["L3CacheSize"]) / 1024.0:F0} MB L3" : "";
                string sock = o["SocketDesignation"]?.ToString()?.Trim() ?? "";
                cpuCache = string.Join(" • ", new[] { sock, l2, l3 }.Where(x => !string.IsNullOrEmpty(x)));
                break;
            }
        }
        catch { }

        list.Add(new HardwarePartDetail
        {
            IconKey = "cpu",
            Category = "Processador (CPU)",
            ModelName = snap.CpuName,
            TechnicalSpecs = $"{snap.PhysicalCores} núcleos físicos • {snap.LogicalProcessors} threads • Base {Rules.FormatGhz(snap.CpuBaseClockMhz)}" + (string.IsNullOrEmpty(cpuCache) ? "" : " • " + cpuCache),
            PlainExplanation = "É o cérebro do computador: executa a lógica dos jogos, programas e do próprio Windows. Quanto mais livre de tarefas inúteis e estacionamento de núcleos, mais estável fica o tempo de quadro (1% low).",
            HowIgniteHelps = "No Ignite Pro, você desestaciona 100% dos núcleos (CPMINCORES), libera Turbo Boost Agressivo (PERFBOOSTMODE=2) e remove tetos artificiais de clock (PROCFREQMAX=0) sem overclock inseguro."
        });

        // 2. GPU
        list.Add(new HardwarePartDetail
        {
            IconKey = "gpu",
            Category = "Placa de Vídeo (GPU)",
            ModelName = snap.GpuName,
            TechnicalSpecs = $"VRAM Dedicada: {(double.IsNaN(snap.GpuVramTotalGb) ? "N/D" : snap.GpuVramTotalGb.ToString("F0") + " GB")} • Driver {snap.GpuDriverVersion}" + (double.IsNaN(snap.GpuTempCelsius) ? "" : $" • Temp atual: {snap.GpuTempCelsius:0}°C"),
            PlainExplanation = "Responsável por renderizar gráficos 3D, texturas, shaders e taxas de quadros (FPS). A VRAM armazena texturas em alta velocidade diretamente na placa.",
            HowIgniteHelps = "Lê uso do motor gráfico, VRAM global (PDH/DXGI) e temperatura nativa WDDM sem driver invasivo e sem injeção em jogos (100% seguro com anti-cheat), além de desativar economia PCIe ASPM na tomada."
        });

        // 3. RAM Modules
        var ramSticks = new List<string>();
        try
        {
            using (var s = new ManagementObjectSearcher("SELECT Capacity, Speed, Manufacturer FROM Win32_PhysicalMemory"))
            foreach (ManagementObject o in s.Get())
            {
                double gb = Convert.ToDouble(o["Capacity"]) / 1073741824.0;
                string spd = o["Speed"] != null ? $"{o["Speed"]} MHz" : "";
                string mfg = o["Manufacturer"]?.ToString()?.Trim() ?? "";
                ramSticks.Add($"{gb:F0} GB {(string.IsNullOrEmpty(mfg) ? "" : mfg + " ")}{spd}".Trim());
            }
        }
        catch { }

        list.Add(new HardwarePartDetail
        {
            IconKey = "ram",
            Category = "Memória RAM",
            ModelName = $"{snap.RamTotalGb:F0} GB Instalados" + (ramSticks.Count > 0 ? $" ({ramSticks.Count} módulos)" : ""),
            TechnicalSpecs = ramSticks.Count > 0 ? string.Join(" + ", ramSticks) : $"Total: {snap.RamTotalGb:F1} GB • Disponível: {snap.RamAvailableGb:F1} GB",
            PlainExplanation = "Memória ultra-rápida onde ficam os programas e jogos abertos agora. Quando enche, o Windows precisa usar o disco (paginação), causando travamentos (stuttering).",
            HowIgniteHelps = "Identifica os maiores consumidores, diferencia uso ativo de Standby Cache (que ajuda o Windows a ser rápido) e oferece redução segura de Working Set de apps ociosos."
        });

        // 4. Motherboard & BIOS
        string mbName = "Placa-Mãe", biosInfo = "";
        try
        {
            using (var s = new ManagementObjectSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard"))
            foreach (ManagementObject o in s.Get())
            {
                mbName = $"{o["Manufacturer"]} {o["Product"]}".Trim();
                break;
            }
            using (var s = new ManagementObjectSearcher("SELECT Manufacturer, SMBIOSBIOSVersion FROM Win32_BIOS"))
            foreach (ManagementObject o in s.Get())
            {
                biosInfo = $"BIOS: {o["Manufacturer"]} • Versão {o["SMBIOSBIOSVersion"]}";
                break;
            }
        }
        catch { }

        list.Add(new HardwarePartDetail
        {
            IconKey = "settings",
            Category = "Placa-Mãe & BIOS/UEFI",
            ModelName = mbName,
            TechnicalSpecs = string.IsNullOrEmpty(biosInfo) ? "Firmware UEFI/BIOS do sistema" : biosInfo,
            PlainExplanation = "Conecta CPU, RAM, GPU, SSDs e USBs. A BIOS/UEFI controla limites elétricos, XMP/DOCP da memória e o Precision Boost / Turbo Boost no nível de hardware.",
            HowIgniteHelps = "O Ignite Pro respeita integralmente as proteções térmicas e elétricas da sua placa-mãe/BIOS, nunca alterando MSRs ou voltagens arriscadas."
        });

        // 5. Physical Storage Drives
        var physDisks = new List<string>();
        try
        {
            using (var s = new ManagementObjectSearcher("SELECT Model, InterfaceType, Size FROM Win32_DiskDrive"))
            foreach (ManagementObject o in s.Get())
            {
                string model = o["Model"]?.ToString()?.Trim() ?? "Disco";
                double gb = o["Size"] != null ? Convert.ToDouble(o["Size"]) / 1000000000.0 : 0;
                string iface = o["InterfaceType"]?.ToString()?.Trim() ?? "";
                physDisks.Add($"{model} ({gb:F0} GB • {iface})");
            }
        }
        catch { }

        list.Add(new HardwarePartDetail
        {
            IconKey = "disk",
            Category = "Armazenamento (SSDs & HDDs)",
            ModelName = $"{Math.Max(1, physDisks.Count)} unidade(s) física(s) detectada(s)",
            TechnicalSpecs = physDisks.Count > 0 ? string.Join(" | ", physDisks) : snap.SystemDriveSummary,
            PlainExplanation = "SSDs usam memória flash (carregamentos muito mais rápidos e usam TRIM); HDDs usam discos magnéticos (ótimos para guardar arquivos grandes e jogos menos pesados).",
            HowIgniteHelps = "Mostra espaço livre de todas as unidades, limpa arquivos temporários ignorando links simbólicos/pastas pessoais e delega o TRIM de SSDs ao otimizador nativo do Windows."
        });

        // 6. OS & Network
        list.Add(new HardwarePartDetail
        {
            IconKey = "network",
            Category = "Sistema Operacional & Rede",
            ModelName = snap.WindowsVersion,
            TechnicalSpecs = $"Adaptador: {(string.IsNullOrEmpty(snap.ActiveAdapterName) ? "N/D" : snap.ActiveAdapterName)} • DNS: {(string.IsNullOrEmpty(snap.ActiveDnsServers) ? "DHCP" : snap.ActiveDnsServers)}",
            PlainExplanation = "O Windows gerencia o escalonamento de tarefas, drivers e rede. O servidor DNS traduz nomes de sites e servidores de jogos em endereços IP.",
            HowIgniteHelps = "Mede ping ICMP e jitter reais, permite alternar DNS (Cloudflare/DHCP) com reversão garantida e mantém Windows Update e Microsoft Defender 100% protegidos."
        });

        _cached = list;
        return list;
    }
}
