using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

public class SpeedtestProgress
{
    public string Phase { get; set; } = "Pronto"; // Ping, Download, Upload, Concluído
    public double LiveMbps { get; set; }
    public double ProgressPercent { get; set; } // 0..100
    public double PingMs { get; set; } = double.NaN;
    public double JitterMs { get; set; } = double.NaN;
    public double PacketLossPercent { get; set; } = double.NaN;
    public double DownloadMbps { get; set; } = double.NaN;
    public double UploadMbps { get; set; } = double.NaN;
    public double LoadedDownloadPingMs { get; set; } = double.NaN;
    public double LoadedUploadPingMs { get; set; } = double.NaN;
    public string EdgeServer { get; set; } = "";
    public string StatusNote { get; set; } = "";
}

public class SpeedtestResult
{
    public bool Success { get; set; }
    public bool Cancelled { get; set; }
    public string ErrorMessage { get; set; } = "";
    public double IdlePingMs { get; set; }
    public double MinPingMs { get; set; }
    public double JitterMs { get; set; }
    public double PacketLossPercent { get; set; }
    public double DownloadMbps { get; set; }
    public double UploadMbps { get; set; }
    public double LoadedDownloadPingMs { get; set; }
    public double LoadedUploadPingMs { get; set; }
    public string BufferbloatGrade { get; set; } = "A";
    public string GamingVerdict { get; set; } = "";
    public string EdgeServer { get; set; } = "Cloudflare Edge";
    public DateTime CompletedAt { get; set; } = DateTime.Now;
    public List<double> DownloadCurve { get; set; } = new List<double>();
    public List<double> UploadCurve { get; set; } = new List<double>();
}

/// <summary>
/// Real multi-stream Internet Speedtest Engine (Speedtest-style) powered by Cloudflare Edge
/// (https://speed.cloudflare.com/__down & /__up).
/// - 100% on-demand (zero background traffic, LGPD compliant, zero API keys).
/// - Measures Idle Ping, Jitter (RFC 3550), Packet Loss, Multi-Stream Download, Multi-Stream Upload,
///   and Loaded Ping (Bufferbloat grade A+..F) for competitive FPS (Valorant / CS2).
/// </summary>
public static class SpeedtestEngine
{
    private const string PingUrl = "https://speed.cloudflare.com/__down?bytes=0";
    private const string DownChunkUrl = "https://speed.cloudflare.com/__down?bytes=15000000";
    private const string UpUrl = "https://speed.cloudflare.com/__up";

    private static readonly Dictionary<string, string> EdgeLocations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "GRU", "São Paulo, BR (GRU)" },
        { "GIG", "Rio de Janeiro, BR (GIG)" },
        { "FOR", "Fortaleza, BR (FOR)" },
        { "CWB", "Curitiba, BR (CWB)" },
        { "POA", "Porto Alegre, BR (POA)" },
        { "CNF", "Belo Horizonte, BR (CNF)" },
        { "BSB", "Brasília, BR (BSB)" },
        { "SSA", "Salvador, BR (SSA)" },
        { "REC", "Recife, BR (REC)" },
        { "VCP", "Campinas, BR (VCP)" },
        { "FLN", "Florianópolis, BR (FLN)" },
        { "MIA", "Miami, US (MIA)" },
        { "EZE", "Buenos Aires, AR (EZE)" },
        { "SCL", "Santiago, CL (SCL)" }
    };

    public static string ParseEdgeFromCfRay(string cfRayHeader)
    {
        if (string.IsNullOrWhiteSpace(cfRayHeader)) return "Cloudflare Edge";
        int dash = cfRayHeader.LastIndexOf('-');
        if (dash >= 0 && dash + 1 < cfRayHeader.Length)
        {
            string iata = cfRayHeader.Substring(dash + 1).Trim().ToUpperInvariant();
            if (EdgeLocations.TryGetValue(iata, out var city)) return city;
            return $"Cloudflare Edge ({iata})";
        }
        return "Cloudflare Edge";
    }

    public static double ComputeJitterMs(IList<double> samples)
    {
        if (samples == null || samples.Count < 2) return 0;
        double sum = 0;
        for (int i = 1; i < samples.Count; i++)
            sum += Math.Abs(samples[i] - samples[i - 1]);
        return sum / (samples.Count - 1);
    }

    public static string ComputeBufferbloatGrade(double idlePingMs, double loadedPingMs)
    {
        if (double.IsNaN(idlePingMs) || double.IsNaN(loadedPingMs) || loadedPingMs <= 0) return "A";
        double delta = Math.Max(0, loadedPingMs - idlePingMs);
        if (delta < 5) return "A+";
        if (delta < 15) return "A";
        if (delta < 35) return "B";
        if (delta < 70) return "C";
        if (delta < 140) return "D";
        return "F";
    }

    public static string BuildGamingVerdict(double idlePing, double jitter, double lossPct, string bloatGrade)
    {
        if (lossPct > 2.0)
            return "Perda de pacotes detectada — verifique cabo Ethernet, roteador ou provedor (causa teleporte/stutter no Valorant).";
        if (idlePing <= 25 && jitter <= 5 && (bloatGrade == "A+" || bloatGrade == "A"))
            return "Excelente para Valorant/FPS competitivo! Latência baixa, jitter estável e sem bufferbloat.";
        if (idlePing <= 50 && jitter <= 12 && bloatGrade != "D" && bloatGrade != "F")
            return "Boa conexão para jogos competitivos. Evite downloads pesados na rede durante partidas.";
        if (bloatGrade == "D" || bloatGrade == "F")
            return "Bufferbloat alto detectado sob carga — o ping dispara quando alguém baixa/envia arquivos na rede (considere QoS/SQM no roteador).";
        return "Latência ou jitter elevados — prefira cabo de rede (Ethernet) e teste o DNS Cloudflare (1.1.1.1).";
    }

    public static async Task<SpeedtestResult> RunAsync(IProgress<SpeedtestProgress> progress, CancellationToken ct)
    {
        var result = new SpeedtestResult();
#if NETFRAMEWORK
        try { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288; }
        catch { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; }
        try { ServicePointManager.DefaultConnectionLimit = Math.Max(16, ServicePointManager.DefaultConnectionLimit); } catch { }
#endif

        var state = new SpeedtestProgress { Phase = "Ping", ProgressPercent = 2, StatusNote = "Conectando ao servidor mais próximo…" };
        progress?.Report(Clone(state));

        try
        {
            using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) })
            {
                client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "IgnitePro-Speedtest/9.0");
                client.DefaultRequestHeaders.ConnectionClose = false;

                // ==================== PHASE 1: IDLE PING, JITTER & LOSS ====================
                var pingSamples = new List<double>();
                int attempts = 12;
                int failed = 0;

                // Warm-up TLS connection (not counted in ping average)
                try
                {
                    using (var warm = await client.GetAsync(PingUrl + "&w=0", ct))
                    {
                        if (warm.Headers.TryGetValues("CF-Ray", out var rayVals))
                            state.EdgeServer = ParseEdgeFromCfRay(rayVals.FirstOrDefault());
                    }
                }
                catch { }

                for (int i = 0; i < attempts; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    var sw = Stopwatch.StartNew();
                    try
                    {
                        using (var resp = await client.GetAsync($"{PingUrl}&p={i}&t={Stopwatch.GetTimestamp()}", ct))
                        {
                            sw.Stop();
                            if (resp.IsSuccessStatusCode)
                            {
                                double ms = sw.Elapsed.TotalMilliseconds;
                                pingSamples.Add(ms);
                                if (string.IsNullOrEmpty(state.EdgeServer) && resp.Headers.TryGetValues("CF-Ray", out var rayVals))
                                    state.EdgeServer = ParseEdgeFromCfRay(rayVals.FirstOrDefault());
                            }
                            else failed++;
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { failed++; }

                    state.PingMs = pingSamples.Count > 0 ? pingSamples.Average() : double.NaN;
                    state.JitterMs = ComputeJitterMs(pingSamples);
                    state.PacketLossPercent = 100.0 * failed / (i + 1);
                    state.ProgressPercent = 5 + (20.0 * (i + 1) / attempts);
                    state.StatusNote = $"Medindo Ping & Jitter ({i + 1}/{attempts}) • {state.EdgeServer}";
                    progress?.Report(Clone(state));
                    await Task.Delay(55, ct);
                }

                if (pingSamples.Count == 0)
                {
                    result.ErrorMessage = "Não foi possível alcançar o servidor de teste. Verifique sua conexão com a internet.";
                    return result;
                }

                result.IdlePingMs = pingSamples.Average();
                result.MinPingMs = pingSamples.Min();
                result.JitterMs = ComputeJitterMs(pingSamples);
                result.PacketLossPercent = 100.0 * failed / attempts;
                result.EdgeServer = string.IsNullOrEmpty(state.EdgeServer) ? "Cloudflare Edge" : state.EdgeServer;

                // ==================== PHASE 2: MULTI-STREAM DOWNLOAD + LOADED PING ====================
                state.Phase = "Download";
                state.StatusNote = $"Testando Download multi-conexão em {result.EdgeServer}…";
                progress?.Report(Clone(state));

                var dlResult = await MeasureDownloadAsync(client, state, progress, ct);
                result.DownloadMbps = dlResult.mbps;
                result.LoadedDownloadPingMs = dlResult.loadedPingMs;
                result.DownloadCurve = dlResult.curve;
                state.DownloadMbps = dlResult.mbps;
                state.LoadedDownloadPingMs = dlResult.loadedPingMs;

                // ==================== PHASE 3: MULTI-STREAM UPLOAD + LOADED PING ====================
                state.Phase = "Upload";
                state.LiveMbps = 0;
                state.StatusNote = $"Testando Upload multi-conexão em {result.EdgeServer}…";
                progress?.Report(Clone(state));

                var ulResult = await MeasureUploadAsync(client, state, progress, ct);
                result.UploadMbps = ulResult.mbps;
                result.LoadedUploadPingMs = ulResult.loadedPingMs;
                result.UploadCurve = ulResult.curve;
                state.UploadMbps = ulResult.mbps;
                state.LoadedUploadPingMs = ulResult.loadedPingMs;

                double worstLoaded = Math.Max(
                    double.IsNaN(result.LoadedDownloadPingMs) ? 0 : result.LoadedDownloadPingMs,
                    double.IsNaN(result.LoadedUploadPingMs) ? 0 : result.LoadedUploadPingMs);
                result.BufferbloatGrade = ComputeBufferbloatGrade(result.IdlePingMs, worstLoaded > 0 ? worstLoaded : result.IdlePingMs);
                result.GamingVerdict = BuildGamingVerdict(result.IdlePingMs, result.JitterMs, result.PacketLossPercent, result.BufferbloatGrade);
                result.Success = true;
                result.CompletedAt = DateTime.Now;

                state.Phase = "Concluído";
                state.ProgressPercent = 100;
                state.LiveMbps = result.DownloadMbps;
                state.StatusNote = $"Teste concluído • {result.EdgeServer} • Bufferbloat: {result.BufferbloatGrade}";
                progress?.Report(Clone(state));
                return result;
            }
        }
        catch (OperationCanceledException)
        {
            result.Cancelled = true;
            result.ErrorMessage = "Teste cancelado pelo usuário.";
            return result;
        }
        catch (Exception ex)
        {
            result.ErrorMessage = "Erro durante o teste de velocidade: " + ex.Message;
            return result;
        }
    }

    private static async Task<(double mbps, double loadedPingMs, List<double> curve)> MeasureDownloadAsync(
        HttpClient client, SpeedtestProgress state, IProgress<SpeedtestProgress> progress, CancellationToken ct)
    {
        const int durationMs = 6000;
        const int warmupMs = 650;
        long totalBytes = 0;
        long measuredBytes = 0;
        var curve = new List<double>();
        var loadedPings = new List<double>();

        using (var phaseCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            phaseCts.CancelAfter(durationMs);
            var sw = Stopwatch.StartNew();

            var workers = Enumerable.Range(0, 4).Select(idx => Task.Run(async () =>
            {
                var buf = new byte[65536];
                while (!phaseCts.IsCancellationRequested)
                {
                    try
                    {
                        using (var resp = await client.GetAsync($"{DownChunkUrl}&s={idx}&t={Stopwatch.GetTimestamp()}", HttpCompletionOption.ResponseHeadersRead, phaseCts.Token))
                        using (var stream = await resp.Content.ReadAsStreamAsync())
                        {
                            int r;
                            while (!phaseCts.IsCancellationRequested && (r = await stream.ReadAsync(buf, 0, buf.Length, phaseCts.Token)) > 0)
                            {
                                Interlocked.Add(ref totalBytes, r);
                                if (sw.ElapsedMilliseconds >= warmupMs)
                                    Interlocked.Add(ref measuredBytes, r);
                            }
                        }
                    }
                    catch { break; }
                }
            }, phaseCts.Token)).ToArray();

            var pingTask = Task.Run(async () =>
            {
                for (int i = 0; i < 6 && !phaseCts.IsCancellationRequested; i++)
                {
                    try
                    {
                        await Task.Delay(800, phaseCts.Token);
                        var psw = Stopwatch.StartNew();
                        using (var r = await client.GetAsync($"{PingUrl}&lp=d{i}&t={Stopwatch.GetTimestamp()}", phaseCts.Token))
                        {
                            psw.Stop();
                            if (r.IsSuccessStatusCode) lock (loadedPings) loadedPings.Add(psw.Elapsed.TotalMilliseconds);
                        }
                    }
                    catch { break; }
                }
            }, phaseCts.Token);

            long prevBytes = 0;
            long prevMs = 0;
            while (!phaseCts.IsCancellationRequested)
            {
                try { await Task.Delay(200, phaseCts.Token); } catch { break; }
                long nowMs = sw.ElapsedMilliseconds;
                long nowBytes = Interlocked.Read(ref totalBytes);
                double dtSec = Math.Max(0.05, (nowMs - prevMs) / 1000.0);
                double instMbps = ((nowBytes - prevBytes) * 8.0 / 1_000_000.0) / dtSec;
                prevBytes = nowBytes;
                prevMs = nowMs;

                if (nowMs >= warmupMs && instMbps > 0) curve.Add(instMbps);
                double avgMbps = nowMs > warmupMs
                    ? (Interlocked.Read(ref measuredBytes) * 8.0 / 1_000_000.0) / Math.Max(0.1, (nowMs - warmupMs) / 1000.0)
                    : instMbps;

                state.LiveMbps = instMbps;
                state.DownloadMbps = avgMbps;
                state.ProgressPercent = 25 + 37.5 * Math.Min(1.0, (double)nowMs / durationMs);
                lock (loadedPings)
                    if (loadedPings.Count > 0) state.LoadedDownloadPingMs = loadedPings.Average();
                progress?.Report(Clone(state));
            }

            try { await Task.WhenAll(workers.Concat(new[] { pingTask })); } catch { }
            double finalSec = Math.Max(0.25, (sw.ElapsedMilliseconds - warmupMs) / 1000.0);
            double finalMbps = Interlocked.Read(ref measuredBytes) > 0
                ? (Interlocked.Read(ref measuredBytes) * 8.0 / 1_000_000.0) / finalSec
                : (Interlocked.Read(ref totalBytes) * 8.0 / 1_000_000.0) / Math.Max(0.25, sw.Elapsed.TotalSeconds);
            double lp = loadedPings.Count > 0 ? loadedPings.Average() : double.NaN;
            return (finalMbps, lp, curve);
        }
    }

    private static async Task<(double mbps, double loadedPingMs, List<double> curve)> MeasureUploadAsync(
        HttpClient client, SpeedtestProgress state, IProgress<SpeedtestProgress> progress, CancellationToken ct)
    {
        const int durationMs = 5500;
        const int warmupMs = 500;
        long totalBytes = 0;
        long measuredBytes = 0;
        var curve = new List<double>();
        var loadedPings = new List<double>();
        var chunk = new byte[1024 * 1024]; // 1 MB deterministic payload
        new Random(42).NextBytes(chunk);

        using (var phaseCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            phaseCts.CancelAfter(durationMs);
            var sw = Stopwatch.StartNew();

            var workers = Enumerable.Range(0, 3).Select(idx => Task.Run(async () =>
            {
                while (!phaseCts.IsCancellationRequested)
                {
                    try
                    {
                        using (var content = new ByteArrayContent(chunk))
                        {
                            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
                            using (var resp = await client.PostAsync(UpUrl, content, phaseCts.Token))
                            {
                                if (resp.IsSuccessStatusCode)
                                {
                                    Interlocked.Add(ref totalBytes, chunk.Length);
                                    if (sw.ElapsedMilliseconds >= warmupMs)
                                        Interlocked.Add(ref measuredBytes, chunk.Length);
                                }
                            }
                        }
                    }
                    catch { break; }
                }
            }, phaseCts.Token)).ToArray();

            var pingTask = Task.Run(async () =>
            {
                for (int i = 0; i < 5 && !phaseCts.IsCancellationRequested; i++)
                {
                    try
                    {
                        await Task.Delay(850, phaseCts.Token);
                        var psw = Stopwatch.StartNew();
                        using (var r = await client.GetAsync($"{PingUrl}&lp=u{i}&t={Stopwatch.GetTimestamp()}", phaseCts.Token))
                        {
                            psw.Stop();
                            if (r.IsSuccessStatusCode) lock (loadedPings) loadedPings.Add(psw.Elapsed.TotalMilliseconds);
                        }
                    }
                    catch { break; }
                }
            }, phaseCts.Token);

            long prevBytes = 0;
            long prevMs = 0;
            while (!phaseCts.IsCancellationRequested)
            {
                try { await Task.Delay(250, phaseCts.Token); } catch { break; }
                long nowMs = sw.ElapsedMilliseconds;
                long nowBytes = Interlocked.Read(ref totalBytes);
                double dtSec = Math.Max(0.1, (nowMs - prevMs) / 1000.0);
                double instMbps = ((nowBytes - prevBytes) * 8.0 / 1_000_000.0) / dtSec;
                prevBytes = nowBytes;
                prevMs = nowMs;

                double avgMbps = nowMs > warmupMs && Interlocked.Read(ref measuredBytes) > 0
                    ? (Interlocked.Read(ref measuredBytes) * 8.0 / 1_000_000.0) / Math.Max(0.2, (nowMs - warmupMs) / 1000.0)
                    : (nowBytes * 8.0 / 1_000_000.0) / Math.Max(0.2, nowMs / 1000.0);

                if (nowMs >= warmupMs && avgMbps > 0) curve.Add(instMbps > 0 ? instMbps : avgMbps);
                state.LiveMbps = instMbps > 0 ? instMbps : avgMbps;
                state.UploadMbps = avgMbps;
                state.ProgressPercent = 62.5 + 35.5 * Math.Min(1.0, (double)nowMs / durationMs);
                lock (loadedPings)
                    if (loadedPings.Count > 0) state.LoadedUploadPingMs = loadedPings.Average();
                progress?.Report(Clone(state));
            }

            try { await Task.WhenAll(workers.Concat(new[] { pingTask })); } catch { }
            double finalSec = Math.Max(0.25, (sw.ElapsedMilliseconds - warmupMs) / 1000.0);
            double finalMbps = Interlocked.Read(ref measuredBytes) > 0
                ? (Interlocked.Read(ref measuredBytes) * 8.0 / 1_000_000.0) / finalSec
                : (Interlocked.Read(ref totalBytes) * 8.0 / 1_000_000.0) / Math.Max(0.25, sw.Elapsed.TotalSeconds);
            double lp = loadedPings.Count > 0 ? loadedPings.Average() : double.NaN;
            return (finalMbps, lp, curve);
        }
    }

    private static SpeedtestProgress Clone(SpeedtestProgress s) => new SpeedtestProgress
    {
        Phase = s.Phase,
        LiveMbps = s.LiveMbps,
        ProgressPercent = s.ProgressPercent,
        PingMs = s.PingMs,
        JitterMs = s.JitterMs,
        PacketLossPercent = s.PacketLossPercent,
        DownloadMbps = s.DownloadMbps,
        UploadMbps = s.UploadMbps,
        LoadedDownloadPingMs = s.LoadedDownloadPingMs,
        LoadedUploadPingMs = s.LoadedUploadPingMs,
        EdgeServer = s.EdgeServer,
        StatusNote = s.StatusNote
    };
}
