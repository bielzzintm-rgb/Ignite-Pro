using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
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
/// Streaming HttpContent that writes 64 KB chunks continuously and reports real bytes sent
/// in real time — eliminating the sawtooth 0 -> spike -> 0 oscillation during Upload tests.
/// </summary>
internal sealed class ContinuousUploadContent : HttpContent
{
    private readonly byte[] _block;
    private readonly int _totalBytes;
    private readonly Action<int> _onBytesSent;
    private readonly CancellationToken _ct;

    public ContinuousUploadContent(byte[] sharedBlock, int totalBytes, Action<int> onBytesSent, CancellationToken ct)
    {
        _block = sharedBlock;
        _totalBytes = totalBytes;
        _onBytesSent = onBytesSent;
        _ct = ct;
        Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
    }

    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext context)
    {
        int remaining = _totalBytes;
        while (remaining > 0 && !_ct.IsCancellationRequested)
        {
            int n = Math.Min(_block.Length, remaining);
            await stream.WriteAsync(_block, 0, n, _ct).ConfigureAwait(false);
            remaining -= n;
            _onBytesSent?.Invoke(n);
        }
    }

    protected override bool TryComputeLength(out long length)
    {
        length = _totalBytes;
        return true;
    }
}

/// <summary>
/// Real multi-stream Internet Speedtest Engine (v9.1 Smooth Edition) powered by Cloudflare Edge
/// (https://speed.cloudflare.com/__down & /__up).
/// - Uses clean ?bytes= URLs + Cache-Control: no-cache (fixes HTTP 403 Forbidden from extra query params!).
/// - Uses continuous 64 KB streaming upload + 1.4s sliding-window EMA smoothing for rock-steady readings.
/// - 100% on-demand (zero background traffic, LGPD compliant, zero API keys).
/// </summary>
public static class SpeedtestEngine
{
    private const string PingUrl = "https://speed.cloudflare.com/__down?bytes=0";
    private const string DownChunkUrl = "https://speed.cloudflare.com/__down?bytes=10000000";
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

    public static HttpRequestMessage CreateNoCacheGet(string url)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
        return req;
    }

    public static async Task<SpeedtestResult> RunAsync(IProgress<SpeedtestProgress> progress, CancellationToken ct)
    {
        var result = new SpeedtestResult();
#if NETFRAMEWORK
        try { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288; }
        catch { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; }
        try { ServicePointManager.DefaultConnectionLimit = Math.Max(24, ServicePointManager.DefaultConnectionLimit); } catch { }
#endif

        var state = new SpeedtestProgress { Phase = "Ping", ProgressPercent = 2, StatusNote = "Conectando ao servidor mais próximo…" };
        progress?.Report(Clone(state));

        try
        {
            using (var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.None })
            using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) })
            {
                client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "IgnitePro-Speedtest/9.1");
                client.DefaultRequestHeaders.ConnectionClose = false;

                // ==================== PHASE 1: IDLE PING, JITTER & LOSS ====================
                var pingSamples = new List<double>();
                int attempts = 10;
                int failed = 0;

                // Warm-up TLS handshake (clean URL, not counted in ping average)
                try
                {
                    using (var req = CreateNoCacheGet(PingUrl))
                    using (var warm = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct))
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
                        using (var req = CreateNoCacheGet(PingUrl))
                        using (var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct))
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
                    state.ProgressPercent = 5 + (15.0 * (i + 1) / attempts);
                    state.StatusNote = $"Medindo Ping & Jitter ({i + 1}/{attempts}) • {state.EdgeServer}";
                    progress?.Report(Clone(state));
                    await Task.Delay(50, ct);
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
                state.LiveMbps = 0;
                state.StatusNote = $"Testando Download multi-conexão em {result.EdgeServer}…";
                progress?.Report(Clone(state));

                var dlResult = await MeasureDownloadAsync(client, state, progress, ct);
                result.DownloadMbps = dlResult.mbps;
                result.LoadedDownloadPingMs = dlResult.loadedPingMs;
                result.DownloadCurve = dlResult.curve;
                state.DownloadMbps = dlResult.mbps;
                state.LoadedDownloadPingMs = dlResult.loadedPingMs;

                // ==================== PHASE 3: CONTINUOUS STREAMING UPLOAD + LOADED PING ====================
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
        const int durationMs = 7000;
        const int warmupMs = 800;
        const long windowMs = 1400; // 1.4s sliding window -> ultra-smooth, zero jitter!
        long totalBytes = 0;
        long measuredBytes = 0;
        var curve = new List<double>();
        var loadedPings = new List<double>();
        var history = new Queue<(long ms, long bytes)>();

        using (var phaseCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            phaseCts.CancelAfter(durationMs);
            var sw = Stopwatch.StartNew();

            var workers = Enumerable.Range(0, 6).Select(idx => Task.Run(async () =>
            {
                var buf = new byte[65536];
                while (!phaseCts.IsCancellationRequested)
                {
                    try
                    {
                        using (var req = CreateNoCacheGet(DownChunkUrl))
                        using (var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, phaseCts.Token))
                        {
                            if (!resp.IsSuccessStatusCode)
                            {
                                await Task.Delay(150, phaseCts.Token);
                                continue;
                            }
                            using (var stream = await resp.Content.ReadAsStreamAsync())
                            using (phaseCts.Token.Register(() => { try { resp.Dispose(); } catch { } }))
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
                        await Task.Delay(950, phaseCts.Token);
                        var psw = Stopwatch.StartNew();
                        using (var req = CreateNoCacheGet(PingUrl))
                        using (var r = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, phaseCts.Token))
                        {
                            psw.Stop();
                            if (r.IsSuccessStatusCode) lock (loadedPings) loadedPings.Add(psw.Elapsed.TotalMilliseconds);
                        }
                    }
                    catch { break; }
                }
            }, phaseCts.Token);

            double smoothMbps = 0;
            history.Enqueue((0, 0));

            while (!phaseCts.IsCancellationRequested)
            {
                try { await Task.Delay(120, phaseCts.Token); } catch { break; }
                long nowMs = sw.ElapsedMilliseconds;
                long nowBytes = Interlocked.Read(ref totalBytes);
                history.Enqueue((nowMs, nowBytes));
                while (history.Count > 2 && nowMs - history.Peek().ms > windowMs)
                    history.Dequeue();

                var oldest = history.Peek();
                double dtSec = Math.Max(0.15, (nowMs - oldest.ms) / 1000.0);
                double winMbps = ((nowBytes - oldest.bytes) * 8.0 / 1_000_000.0) / dtSec;

                smoothMbps = smoothMbps <= 0.01 ? winMbps : (smoothMbps * 0.78 + winMbps * 0.22);

                double avgMbps = nowMs > warmupMs && Interlocked.Read(ref measuredBytes) > 0
                    ? (Interlocked.Read(ref measuredBytes) * 8.0 / 1_000_000.0) / Math.Max(0.25, (nowMs - warmupMs) / 1000.0)
                    : smoothMbps;

                if (nowMs >= warmupMs && smoothMbps > 0) curve.Add(smoothMbps);
                state.LiveMbps = smoothMbps;
                state.DownloadMbps = avgMbps;
                state.ProgressPercent = 20 + 40.0 * Math.Min(1.0, (double)nowMs / durationMs);
                lock (loadedPings)
                    if (loadedPings.Count > 0) state.LoadedDownloadPingMs = loadedPings.Average();
                progress?.Report(Clone(state));
            }

            long endElapsedMs = sw.ElapsedMilliseconds;
            try { await Task.WhenAll(workers.Concat(new[] { pingTask })); } catch { }
            double finalSec = Math.Max(0.3, (endElapsedMs - warmupMs) / 1000.0);
            double finalMbps = Interlocked.Read(ref measuredBytes) > 0
                ? (Interlocked.Read(ref measuredBytes) * 8.0 / 1_000_000.0) / finalSec
                : (Interlocked.Read(ref totalBytes) * 8.0 / 1_000_000.0) / Math.Max(0.3, endElapsedMs / 1000.0);
            double lp = loadedPings.Count > 0 ? loadedPings.Average() : double.NaN;
            return (finalMbps, lp, curve);
        }
    }

    private static async Task<(double mbps, double loadedPingMs, List<double> curve)> MeasureUploadAsync(
        HttpClient client, SpeedtestProgress state, IProgress<SpeedtestProgress> progress, CancellationToken ct)
    {
        const int durationMs = 6500;
        const int warmupMs = 700;
        const long windowMs = 1400;
        const int postSize = 4 * 1024 * 1024; // 4 MB continuous streamed payload per request
        long totalBytes = 0;
        long measuredBytes = 0;
        var curve = new List<double>();
        var loadedPings = new List<double>();
        var history = new Queue<(long ms, long bytes)>();

        var block = new byte[65536];
        new Random(42).NextBytes(block);

        using (var phaseCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            phaseCts.CancelAfter(durationMs);
            var sw = Stopwatch.StartNew();

            var workers = Enumerable.Range(0, 4).Select(idx => Task.Run(async () =>
            {
                while (!phaseCts.IsCancellationRequested)
                {
                    try
                    {
                        using (var content = new ContinuousUploadContent(block, postSize, sent =>
                        {
                            Interlocked.Add(ref totalBytes, sent);
                            if (sw.ElapsedMilliseconds >= warmupMs)
                                Interlocked.Add(ref measuredBytes, sent);
                        }, phaseCts.Token))
                        using (var resp = await client.PostAsync(UpUrl, content, phaseCts.Token))
                        {
                            if (!resp.IsSuccessStatusCode)
                                await Task.Delay(150, phaseCts.Token);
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
                        await Task.Delay(950, phaseCts.Token);
                        var psw = Stopwatch.StartNew();
                        using (var req = CreateNoCacheGet(PingUrl))
                        using (var r = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, phaseCts.Token))
                        {
                            psw.Stop();
                            if (r.IsSuccessStatusCode) lock (loadedPings) loadedPings.Add(psw.Elapsed.TotalMilliseconds);
                        }
                    }
                    catch { break; }
                }
            }, phaseCts.Token);

            double smoothMbps = 0;
            history.Enqueue((0, 0));

            while (!phaseCts.IsCancellationRequested)
            {
                try { await Task.Delay(120, phaseCts.Token); } catch { break; }
                long nowMs = sw.ElapsedMilliseconds;
                long nowBytes = Interlocked.Read(ref totalBytes);
                history.Enqueue((nowMs, nowBytes));
                while (history.Count > 2 && nowMs - history.Peek().ms > windowMs)
                    history.Dequeue();

                var oldest = history.Peek();
                double dtSec = Math.Max(0.15, (nowMs - oldest.ms) / 1000.0);
                double winMbps = ((nowBytes - oldest.bytes) * 8.0 / 1_000_000.0) / dtSec;

                smoothMbps = smoothMbps <= 0.01 ? winMbps : (smoothMbps * 0.78 + winMbps * 0.22);

                double avgMbps = nowMs > warmupMs && Interlocked.Read(ref measuredBytes) > 0
                    ? (Interlocked.Read(ref measuredBytes) * 8.0 / 1_000_000.0) / Math.Max(0.25, (nowMs - warmupMs) / 1000.0)
                    : smoothMbps;

                if (nowMs >= warmupMs && smoothMbps > 0) curve.Add(smoothMbps);
                state.LiveMbps = smoothMbps;
                state.UploadMbps = avgMbps;
                state.ProgressPercent = 60 + 38.0 * Math.Min(1.0, (double)nowMs / durationMs);
                lock (loadedPings)
                    if (loadedPings.Count > 0) state.LoadedUploadPingMs = loadedPings.Average();
                progress?.Report(Clone(state));
            }

            long endElapsedMs = sw.ElapsedMilliseconds;
            try { await Task.WhenAll(workers.Concat(new[] { pingTask })); } catch { }
            double finalSec = Math.Max(0.3, (endElapsedMs - warmupMs) / 1000.0);
            double finalMbps = Interlocked.Read(ref measuredBytes) > 0
                ? (Interlocked.Read(ref measuredBytes) * 8.0 / 1_000_000.0) / finalSec
                : (Interlocked.Read(ref totalBytes) * 8.0 / 1_000_000.0) / Math.Max(0.3, endElapsedMs / 1000.0);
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
