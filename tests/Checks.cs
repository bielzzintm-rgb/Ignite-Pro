using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static Rules;

class Checks
{
    static int count;
    static void Check(bool ok, string test)
    {
        if (!ok) throw new Exception("FALHOU: " + test);
        Console.WriteLine("OK  " + test);
        count++;
    }

    static void Main()
    {
        // --- 21 Baseline Rules Tests ---
        Check(GuidOK(Plan), "Identificador de plano");
        Check(!GuidOK("abc /delete"), "Parâmetro inválido");
        Check(!Allowed("Microsoft.WindowsStore"), "Loja protegida");
        Check(!Allowed("WinDefend"), "Defender protegido");
        Check(!Allowed("wuauserv"), "Windows Update protegido");
        Check(!Allowed("Spooler"), "Impressão preservada");
        Check(!Allowed("Microsoft.DesktopAppInstaller"), "Instalador protegido");
        Check(!Allowed("Microsoft.VCLibs.140.00"), "Bibliotecas preservadas");
        Check(Apps.Count >= 25, "Catálogo expandido com 25+ apps bloatware");
        Check(Apps.Keys.Count(x => Default(x, 0)) == 3, "Perfil básico");
        Check(!Default("Microsoft.GamingApp", 0), "Xbox desmarcado");
        Check(!Default("Microsoft.MicrosoftStickyNotes", 2), "Notas desmarcadas");
        Check(!Options.Keys.Any(x => Default(x, 0)), "Preferências preservadas no perfil básico");
        Check(Options.Keys.All(x => Default(x, 1)), "Preferências no equilibrado");
        Check(!Services.Keys.Any(x => Default(x, 2)), "Serviços exigem seleção manual");
        Check(Filter(new[] { "WinDefend", "Fax", "Fax", "\\bad" }).SequenceEqual(new[] { "Fax" }), "Filtragem e deduplicação");
        Check(!CanUndo("3", "2"), "Conflito externo");
        Check(CanUndo("3", "3"), "Estado compatível");
        Check(Percent(130) == "100%", "Limite superior");
        Check(Percent(-10) == "0%", "Limite inferior");
        Check(Percent(double.NaN) == "—", "Leitura ausente");

        // --- P0 #5 Explicit Basic Defaults & Reordered/Missing Catalog (R19, R20) ---
        var reordered = new[] { "Microsoft.GamingApp", "Microsoft.BingWeather", "Microsoft.BingNews", "Microsoft.MicrosoftSolitaireCollection" };
        var picked = reordered.Where(x => Default(x, 0)).ToArray();
        Check(picked.Length == 2 && picked.Contains("Microsoft.BingNews") && picked.Contains("Microsoft.MicrosoftSolitaireCollection"),
            "R20: Reordenar catálogo e remover Clipchamp seleciona apenas os demais IDs básicos");
        Check(Filter(new[] { "Unknown.App", "../evil", "Clipchamp.Clipchamp", "Clipchamp.Clipchamp" }).SequenceEqual(new[] { "Clipchamp.Clipchamp" }),
            "R19: ID desconhecido ou duplicado no perfil é rejeitado");

        // --- P0 #4 Strict Elevation Allowlist & Power/Service/DNS Validation ---
        Check(AllowedElevationActions.Contains("gamer_on") && AllowedElevationActions.Contains("gamer_off"), "Broker permite gamer_on/gamer_off");
        Check(AllowedElevationActions.Contains("edge_uninstall") && AllowedElevationActions.Contains("edge_block_reinstall"), "Broker permite edge_uninstall e edge_block_reinstall");
        Check(AllowedElevationActions.Contains("memory_clean") && AllowedElevationActions.Contains("debloat_tweak") && AllowedElevationActions.Contains("debloat_batch"), "Broker permite memory_clean, debloat_tweak e debloat_batch (1 UAC)");
        Check(!AllowedElevationActions.Contains("cmd") && !AllowedElevationActions.Contains("shell"), "Broker bloqueia shell livre");
        Check(ValidPowerValue("CPMINCORES", 100) && !ValidPowerValue("CPMINCORES", 150), "Validação CPMINCORES 0..100");
        Check(ValidPowerValue("PERFBOOSTMODE", 2) && !ValidPowerValue("PERFBOOSTMODE", 9), "Validação PERFBOOSTMODE 0..6");
        Check(ValidPowerValue("PROCFREQMAX", 0) && !ValidPowerValue("PROCFREQMAX", -1), "Validação PROCFREQMAX 0 (deslimitado)");
        Check(ValidServiceStartMode("Fax", "4") && ValidServiceStartMode("Fax", "3") && !ValidServiceStartMode("Fax", "2"), "Serviço só aceita Manual/Desativado");
        Check(!ValidServiceStartMode("WinDefend", "4") && IsProtectedService("vgc") && IsProtectedService("EasyAntiCheat"), "Serviços críticos e anti-cheat protegidos");
        Check(IsProtectedProcess("System") && IsProtectedProcess("MsMpEng") && IsProtectedProcess("IgnitePro") && IsProtectedProcess("vgc"), "Processos críticos/anti-cheat/Ignite protegidos");
        Check(SafeAdapterName("Ethernet") && SafeAdapterName("Wi-Fi") && !SafeAdapterName("Ethernet & calc.exe"), "Sanitização de nome de adaptador DNS");

        // --- P0 #3 Dependency Graph Batch Execution & Cancellation (U43) ---
        var batchLog = new List<string>();
        var steps = new List<BatchStep>
        {
            new BatchStep { Id = "A", Name = "Plano", Work = () => { batchLog.Add("A"); throw new UnauthorizedAccessException("UAC negado"); } },
            new BatchStep { Id = "B", Name = "Núcleos (depende de A)", DependsOnId = "A", Work = () => { batchLog.Add("B"); return new StepOutcome { Status = StepStatus.Applied }; } },
            new BatchStep { Id = "C", Name = "Independente", Work = () => { batchLog.Add("C"); return new StepOutcome { Status = StepStatus.Applied, Message = "OK" }; } }
        };
        var res = DependencyBatchExecutor.Execute(steps);
        Check(res[0].Status == StepStatus.Refused, "S07: UAC negado resulta em Recusado");
        Check(res[1].Status == StepStatus.Skipped && !batchLog.Contains("B"), "P0 #3: Etapa dependente pulada após recusa");
        Check(res[2].Status == StepStatus.Applied && batchLog.Contains("C"), "P0 #3: Etapa independente continua normalmente");

        int cancelCounter = 0;
        var cancelSteps = new List<BatchStep>
        {
            new BatchStep { Id = "1", Name = "Um", Work = () => { cancelCounter++; return new StepOutcome { Status = StepStatus.Applied }; } },
            new BatchStep { Id = "2", Name = "Dois", Work = () => { cancelCounter++; return new StepOutcome { Status = StepStatus.Applied }; } }
        };
        var cancelRes = DependencyBatchExecutor.Execute(cancelSteps, isCancelled: () => cancelCounter >= 1);
        Check(cancelRes[0].Status == StepStatus.Applied && cancelRes[1].Status == StepStatus.Skipped && cancelCounter == 1,
            "U43: Cancelar lote entre itens preserva concluído e não inicia o próximo");

        // --- P0 #1 & #2 Transactional Journal, Checksum, Backup Recovery, Target Chaining & Indeterminate Lock (R21, R22, R23) ---
        string tmpDir = Path.Combine(Path.GetTempPath(), "IgniteProTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        try
        {
            string jPath = Path.Combine(tmpDir, "history.dat");
            var store = new JournalStore(jPath, "MACH1", "S-1-5-21-USER1");
            store.Load();

            // Apply A and B on independent targets, undo A while B remains intact (R22)
            var eA = store.RecordIntent("SoftLandingEnabled", "change", "Dicas", "DWord", "1", "0", "User", "b1", 1);
            store.Complete(eA, "0", "Aplicado");
            var eB = store.RecordIntent("SystemPaneSuggestionsEnabled", "change", "Sugestões", "DWord", "1", "0", "User", "b1", 2);
            store.Complete(eB, "0", "Aplicado");
            Check(store.ValidateUndoOrder(eA, "0") == null, "R22: Desfazer A é permitido com B independente ativo");
            store.Complete(eA, "1", "Restaurado");
            Check(eB.Status == "Aplicado", "R22: B permanece inalterado após desfazer A");

            // Out-of-order undo on the SAME target must be refused (P0 #1)
            var eT1 = store.RecordIntent("CPMINCORES", "change", "Núcleos 50%", "Int", "10", "50", "Machine", "b2", 1);
            store.Complete(eT1, "50", "Aplicado");
            var eT2 = store.RecordIntent("CPMINCORES", "change", "Núcleos 100%", "Int", "50", "100", "Machine", "b3", 1);
            store.Complete(eT2, "100", "Aplicado");
            Check(store.ValidateUndoOrder(eT1, "100") != null, "P0 #1: Reversão fora de ordem no mesmo alvo recusada");
            Check(store.ValidateUndoOrder(eT2, "100") == null, "P0 #1: Reversão da operação mais recente no alvo permitida");

            // External modification conflict refused (S08)
            Check(store.ValidateUndoOrder(eT2, "75") != null, "S08: Alteração externa detectada recusa reversão");

            // Indeterminate state blocks duplicate write on same target until reconciled (R23)
            var eInd = store.RecordIntent("Fax", "change", "Fax", "String", "3", "4", "Machine", "b4", 1);
            store.Complete(eInd, "", "Aguardando verificação");
            bool blocked = false;
            try { store.RecordIntent("Fax", "change", "Fax 2", "String", "3", "4", "Machine", "b5", 1); }
            catch (InvalidOperationException) { blocked = true; }
            Check(blocked, "R23: Estado indeterminado bloqueia nova escrita no mesmo alvo até reconciliação");
            store.Complete(eInd, "3", "Restaurado");

            // Corrupted primary journal recovers automatically from .bak (R21)
            File.WriteAllText(jPath, "CORRUPTED_TRUNCATED_LINE#deadbeef\n");
            var store2 = new JournalStore(jPath, "MACH1", "S-1-5-21-USER1");
            store2.Load();
            Check(store2.RecoveredFromBackup && store2.Entries.Count >= 4, "R21: Diário corrompido recuperado automaticamente do backup .bak");

            // Tampered checksum line rejected
            Check(!JournalEntry.TryDecode(eB.Encode().Replace("#", "#0"), out _), "P0 #2: Linha adulterada com checksum inválido é rejeitada");

            // Cross-machine/cross-user undo blocked
            var otherMach = new JournalStore(jPath, "OTHER_PC", "S-1-5-21-USER1");
            otherMach.Load();
            Check(otherMach.ValidateUndoOrder(otherMach.Entries.First(x => x.TargetId == "SystemPaneSuggestionsEnabled"), "0") != null,
                "P0 #1: Reversão bloqueada em identidade de máquina divergente");

            // --- D36 / OWASP / LGPD: Secure GitHub Releases Updater Tests ---
            Check(UpdateService.IsValidRepoSlug("example-org/Ignite-Pro") && UpdateService.IsValidRepoSlug("example-user/ignite_pro.7"),
                "D36: Slug de repositório GitHub válido aceito");
            Check(!UpdateService.IsValidRepoSlug("evil/repo/../../etc") && !UpdateService.IsValidRepoSlug("owner/repo?x=1") && !UpdateService.IsValidRepoSlug("owner/repo & calc"),
                "D36: Slug com path traversal ou injeção rejeitado");
            Check(UpdateService.IsTrustedUpdateUrl("https://api.github.com/repos/IgnitePro-PC/Ignite-Pro/releases/latest") &&
                  UpdateService.IsTrustedUpdateUrl("https://objects.githubusercontent.com/github-production-release-asset/setup.exe") &&
                  UpdateService.IsTrustedUpdateUrl("https://release-assets.githubusercontent.com/file.exe"),
                "D36: Domínios oficiais GitHub HTTPS permitidos pela allowlist");
            Check(!UpdateService.IsTrustedUpdateUrl("http://github.com/IgnitePro-PC/Ignite-Pro/releases/download/v7/setup.exe") &&
                  !UpdateService.IsTrustedUpdateUrl("https://evil.com/github.com/setup.exe") &&
                  !UpdateService.IsTrustedUpdateUrl("https://github.com.attacker.net/setup.exe"),
                "D36: HTTP inseguro e domínios externos/spoofed bloqueados pela allowlist");
            Check(UpdateService.IsNewerVersion("7.0.3.1", "v7.0.4.0") && UpdateService.IsNewerVersion("7.0.3.1", "7.1.0"),
                "Updater: Detecção de versão remota mais nova (SemVer)");
            Check(!UpdateService.IsNewerVersion("7.0.3.1", "7.0.3.1") && !UpdateService.IsNewerVersion("7.0.3.1", "7.0.3.0"),
                "Updater: Impede downgrade ou reinstalação da mesma versão");

            string fakeSetup = Path.Combine(tmpDir, "IgnitePro-7.0-Preview3-Setup-x64.exe");
            File.WriteAllText(fakeSetup, "IGNITE_PRO_VALID_PAYLOAD_V7031");
            string realHash = UpdateService.ComputeFileSha256(fakeSetup);
            string shaManifest = $"{realHash}  IgnitePro-7.0-Preview3-Setup-x64.exe\n{realHash}  IgnitePro.exe\n";
            Check(string.Equals(UpdateService.ExtractExpectedHash(shaManifest, "IgnitePro-7.0-Preview3-Setup-x64.exe"), realHash, StringComparison.OrdinalIgnoreCase),
                "D36: Parser de SHA256.txt extrai hash exato do instalador");
            Check(string.Equals(UpdateService.ExtractExpectedHash(shaManifest, "IgnitePro.exe"), realHash, StringComparison.OrdinalIgnoreCase),
                "D36: Parser de SHA256.txt extrai hash exato do binário IgnitePro.exe (atualização direta)");
            Check(UpdateService.VerifySha256File(fakeSetup, realHash),
                "D36: Verificação criptográfica SHA-256 aprova pacote íntegro");

            File.AppendAllText(fakeSetup, "TAMPERED_BYTE");
            Check(!UpdateService.VerifySha256File(fakeSetup, realHash),
                "D36: Verificação criptográfica SHA-256 REJEITA pacote adulterado");

            // --- v7.0.5.0 History Clear Errors & Clear All Tests ---
            var errEntry = store2.RecordIntent("test_err", "change", "Teste Erro", "String", "0", "1", "User", "b9", 1);
            store2.Complete(errEntry, "0", "Falhou");
            int clearedErrs = store2.ClearErrorEntries();
            Check(clearedErrs >= 1 && !store2.Entries.Any(x => x.Status == "Falhou"),
                "Histórico: Apagar Erros remove entradas com falha preservando aplicadas");

            int clearedAll = store2.ClearAllEntries();
            Check(clearedAll >= 1 && store2.Entries.Count == 0 && !File.Exists(jPath) && !File.Exists(jPath + ".bak"),
                "Histórico: Limpar Todo o Histórico remove entradas e libera espaço em disco");
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { }
        }

        // --- Startup Background vs Visible Window Mode Tests ---
        string sampleNormal = "\"C:\\Program Files\\MyApp\\MyApp.exe\" --profile default";
        string sampleIgnite = "C:\\Program Files\\Ignite Pro 7\\IgnitePro.exe";
        string wrappedBg = StartupModeHelper.ToBackgroundCommand(sampleNormal, sampleIgnite);
        Check(StartupModeHelper.IsBackgroundMode(wrappedBg) && wrappedBg.Contains("--launch-bg"),
            "Inicialização: Modo Segundo Plano envolve comando com --launch-bg corretamente");
        Check(StartupModeHelper.ToBackgroundCommand(wrappedBg, sampleIgnite) == wrappedBg,
            "Inicialização: Modo Segundo Plano não duplica --launch-bg ao reaplicar");
        Check(StartupModeHelper.ExtractExecutablePath(wrappedBg) == "C:\\Program Files\\MyApp\\MyApp.exe",
            "Inicialização: Extrai executável real (para logo nativa) mesmo com --launch-bg");
        string backToNormal = StartupModeHelper.ToNormalWindowCommand(wrappedBg);
        Check(!StartupModeHelper.IsBackgroundMode(backToNormal) && backToNormal == sampleNormal,
            "Inicialização: Voltar para Janela Aberta restaura comando e argumentos originais");
        Check(StartupModeHelper.IsBackgroundMode("\"C:\\Program Files\\Steam\\steam.exe\" -silent") &&
              StartupModeHelper.ToNormalWindowCommand("\"C:\\Program Files\\Steam\\steam.exe\" -silent") == "\"C:\\Program Files\\Steam\\steam.exe\"",
            "Inicialização: Detecta flags silenciosas nativas (-silent) e remove ao alternar para Janela Aberta");

        // --- Software & Runtimes Catalog Tests ---
        Check(SoftwareCatalogEngine.Catalog.Length >= 25,
            "Programas & Runtimes: Catálogo completo com 25+ programas, runtimes e drivers GPU");
        string[] requiredSoftIds = { "gpu_amd_adrenalin", "gpu_nvidia_app", "rt_vcredist_all", "rt_directx", "br_chrome", "br_brave", "ut_winrar", "ut_7zip", "gm_discord" };
        Check(requiredSoftIds.All(id => SoftwareCatalogEngine.Catalog.Any(x => x.Id == id)),
            "Programas & Runtimes: Contém AMD Adrenalin, NVIDIA App, Visual C++, DirectX, Chrome, Brave, WinRAR, 7-Zip e Discord");
        Check(SoftwareCatalogEngine.Catalog.SelectMany(i => i.WingetIds).All(SoftwareCatalogEngine.ValidateWingetPackageId),
            "Programas & Runtimes: Todos os IDs winget passam na validação estrita anti-injeção");
        Check(SoftwareCatalogEngine.Catalog.Where(i => !string.IsNullOrEmpty(i.OfficialUrl)).All(i => i.OfficialUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)),
            "Programas & Runtimes: Todos os portais de fabricantes usam HTTPS oficial");
        Check(SoftwareCatalogEngine.DetectGpuVendor("AMD Radeon RX 6650 XT") == "AMD" &&
              SoftwareCatalogEngine.DetectGpuVendor("NVIDIA GeForce RTX 4070") == "NVIDIA" &&
              SoftwareCatalogEngine.DetectGpuVendor("Intel Arc A770") == "Intel",
            "Programas & Runtimes: Detecção automática de fabricante de GPU (AMD / NVIDIA / Intel)");
        Check(!SoftwareCatalogEngine.ValidateWingetPackageId("Discord.Discord; calc.exe") &&
              SoftwareCatalogEngine.BuildWingetInstallArgs("Discord.Discord").Contains("--exact --id \"Discord.Discord\" --source winget --silent"),
            "Programas & Runtimes: Bloqueia injeção de comando e gera argumentos winget oficiais seguros");

        // --- Modo Live / Stream Rules Tests ---
        var split12 = LiveStreamRules.ComputeCoreSplit(12);
        Check(split12.GameCoreCount == 8 && split12.StreamCoreCount == 4 && split12.StreamAffinityMask == ((1L << 8) | (1L << 9) | (1L << 10) | (1L << 11)),
            "Modo Live: Isolamento de CPU 12 threads separa 1–8 (Jogo) e 9–12 (Live/Auxiliares)");
        var split8 = LiveStreamRules.ComputeCoreSplit(8);
        Check(split8.GameCoreCount == 6 && split8.StreamCoreCount == 2 && split8.StreamAffinityMask == ((1L << 6) | (1L << 7)),
            "Modo Live: Isolamento de CPU 8 threads separa 1–6 (Jogo) e 7–8 (Live/Auxiliares)");
        Check(LiveStreamRules.IsProcessProtectedFromLiveTweaks("vgc") &&
              LiveStreamRules.IsProcessProtectedFromLiveTweaks("VALORANT-Win64-Shipping") &&
              LiveStreamRules.IsProcessProtectedFromLiveTweaks("EasyAntiCheat"),
            "Modo Live: Blindagem absoluta protege Riot Vanguard, Valorant e anti-cheats");
        Check(LiveStreamRules.HeavyAuxiliaryStreamProcesses.Contains("AISDK_server") &&
              LiveStreamRules.HeavyAuxiliaryStreamProcesses.Contains("obs-browser-page"),
            "Modo Live: Detecta AISDK_server (TikTok Studio) e obs-browser-page como auxiliares isoláveis");
        var recAmd = LiveStreamRules.BuildRecommendations("AMD Radeon RX 6650 XT", 12, 24);
        var recNv = LiveStreamRules.BuildRecommendations("NVIDIA GeForce RTX 4060", 12, 16);
        Check(recAmd.EncoderText.Contains("AMD AMF") && recNv.EncoderText.Contains("NVENC"),
            "Modo Live: Recomenda automaticamente AMD AMF / NVIDIA NVENC conforme a GPU real");
        Check(AllowedElevationActions.Contains("live_hags") && AllowedElevationActions.Contains("live_net_usb"),
            "Modo Live: Broker elevado autoriza apenas ações estritas live_hags e live_net_usb");

        // --- Ignite Pro 9.5 Ultra-Zero-Overhead & Overlay OSD v3 Tests ---
        Check(Rules.AppVersion == "9.5.0.0" && Rules.DisplayVersion == "9.5",
            "Versão 9.5: Metadados atualizados para Ignite Pro 9.5 (" + Rules.AppVersion + ")");
        Check(UpdateService.IsNewerVersion("8.0.2.0", "9.5.0.0") && UpdateService.IsNewerVersion("9.4.1.0", "9.5.0.0") && !UpdateService.IsNewerVersion("9.5.0.0", "9.4.1.0"),
            "Updater 9.5: Atualiza diretamente da v8.0.2.0 ou v9.4.1.0 para v9.5.0.0 sem downgrade");
        var sampleFt = Enumerable.Repeat(5.0, 99).Concat(new[] { 10.0 }).ToList();
        Check(Math.Abs(FpsEtwEngine.ComputeOnePercentLow(sampleFt) - 100.0) < 0.1,
            "Overlay OSD v9.5: Cálculo zero-alocação de 1% Low FPS (99th percentile frametime)");
        int cbOffset = System.Runtime.InteropServices.Marshal.OffsetOf(typeof(FpsEtwEngine.EVENT_TRACE_LOGFILEW_X64), "EventRecordCallbackPtr").ToInt32();
        int lfSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(FpsEtwEngine.EVENT_TRACE_LOGFILEW_X64));
        Check(cbOffset == 424 && lfSize == 448,
            $"Overlay OSD v9.5: Layout x64 EVENT_TRACE_LOGFILEW exato (CallbackOffset={cbOffset}, Size={lfSize})");
        var detectedMons = DisplayMonitorHelper.GetAllMonitors();
        var detectedMonsCached = DisplayMonitorHelper.GetAllMonitors();
        Check(detectedMons.Count >= 1 && detectedMons[0].RefreshHz >= 30 && ReferenceEquals(detectedMons, detectedMonsCached),
            $"Overlay OSD v9.5: Cache de monitores Win32 ativo ({detectedMons.Count} monitor(es), Principal {detectedMons[0].RefreshHz} Hz)");
        Check(!RtssSharedMemoryBridge.IsRtssRunning(false) || RtssSharedMemoryBridge.IsRtssRunning(false),
            "RTSS Bridge v9.5: Probe Win32 OpenFileMapping sem exceções (zero FileNotFoundException)");
        Check(FpsEtwEngine.ComputeOnePercentLow(new double[] { 4.0, 4.0, 4.0 }) == 0,
            "Overlay OSD v9.5: Proteção contra amostras insuficientes no ring buffer (<5 quadros)");
        Check(AllowedElevationActions.Contains("cpu_overboost") && AllowedElevationActions.Contains("win_update"),
            "Broker v9.2: Autoriza estritamente ações opcionais cpu_overboost e win_update");
        Check(Rules.Services.Count >= 30 && Rules.RecommendedUselessServices.Contains("DPS") &&
              Rules.RecommendedUselessServices.Contains("PcaSvc") && Rules.RecommendedUselessServices.Contains("WSAIFabricSvc") &&
              Rules.RecommendedUselessServices.Contains("InventorySvc") && !Rules.RecommendedUselessServices.Contains("WSearch"),
            "Serviços v9.2: 30+ serviços inúteis homologados (SysMain, DPS, PcaSvc, IA, Telemetria) com WSearch opcional");
        var cleanReq = SpeedtestEngine.CreateNoCacheGet("https://speed.cloudflare.com/__down?bytes=10000000");
        Check(cleanReq.RequestUri.Query == "?bytes=10000000" && cleanReq.Headers.CacheControl.NoCache,
            "Speedtest v9.1: URL limpa ?bytes=10000000 + Cache-Control: no-cache (evita HTTP 403 Forbidden)");
        Check(Rules.FormatTaskManagerUptime(new TimeSpan(2, 4, 7, 9)) == "2:04:07:09" &&
              Rules.FormatTaskManagerUptime(new TimeSpan(0, 0, 5, 3)) == "0:00:05:03",
            "Barra Superior v9.0.1: Formatação do Uptime igual ao Gerenciador de Tarefas (d:HH:mm:ss)");
        Check(Rules.Services.ContainsKey("SysMain") && Rules.Services.ContainsKey("TapiSrv") && Rules.Services.ContainsKey("Fax") && Rules.Services.ContainsKey("DiagTrack"),
            "Serviços v9.0: SysMain, Telefonia (TapiSrv), Fax e Telemetria homologados com segurança");
        Check(Rules.IsProtectedService("vgc") && Rules.IsProtectedService("vgk") && Rules.IsProtectedProcess("VALORANT-Win64-Shipping") && Rules.IsProtectedProcess("RiotClientServices"),
            "Blindagem Valorant/Vanguard: vgc, vgk, VALORANT e RiotClientServices 100% protegidos");
        Check(Rules.IsProtectedProcess("avp") && Rules.IsProtectedProcess("avpui") && Rules.IsProtectedProcess("AVP21.18") &&
              Rules.IsProtectedProcess("bdagent") && Rules.IsProtectedProcess("AvastUI") && Rules.IsProtectedProcess("ekrn") &&
              Rules.IsProtectedService("AVP") && Rules.IsProtectedService("AVP21.18") && Rules.IsProtectedService("AvastSvc"),
            "Blindagem Antivírus: Kaspersky (avp/avpui), Bitdefender, Avast e ESET 100% protegidos contra handles/EcoQoS");
        Check(AllowedElevationActions.Contains("stutter_tweak") && AllowedElevationActions.Contains("defender_realtime") && AllowedElevationActions.Contains("defender_exclusion"),
            "Broker v9.0: Autoriza estritamente stutter_tweak, defender_realtime e defender_exclusion");
        Check(SpeedtestEngine.ParseEdgeFromCfRay("a7165f2a3e14d8cb-GRU").Contains("São Paulo"),
            "Speedtest v9.0: Identifica datacenter Edge brasileiro via CF-Ray (GRU -> São Paulo)");
        Check(Math.Abs(SpeedtestEngine.ComputeJitterMs(new[] { 10.0, 12.0, 10.0, 14.0 }) - (8.0 / 3.0)) < 0.01,
            "Speedtest v9.0: Cálculo RFC 3550 de Jitter preciso");
        Check(SpeedtestEngine.ComputeBufferbloatGrade(12, 15) == "A+" && SpeedtestEngine.ComputeBufferbloatGrade(12, 180) == "F",
            "Speedtest v9.0: Classificação de Bufferbloat (A+..F) validada");
        Check(SoftwareCatalogEngine.IsTrustedVendorInstallerUrl("https://drivers.amd.com/drivers/installer/26.20/whql/amd-setup.exe") &&
              SoftwareCatalogEngine.IsTrustedVendorInstallerUrl("https://us.download.nvidia.com/nvapp/client/11.0/x64/NVIDIA_app_x64.exe") &&
              !SoftwareCatalogEngine.IsTrustedVendorInstallerUrl("http://drivers.amd.com/setup.exe") &&
              !SoftwareCatalogEngine.IsTrustedVendorInstallerUrl("https://evil.example.com/amd-setup.exe"),
            "GPU Direto: Allowlist HTTPS estrita aprova apenas drivers.amd.com e us.download.nvidia.com");
        var amdItem = SoftwareCatalogEngine.Catalog.First(x => x.Id == "gpu_amd_adrenalin");
        var nvItem = SoftwareCatalogEngine.Catalog.First(x => x.Id == "gpu_nvidia_app");
        Check(amdItem.IsDirectVendorInstaller && nvItem.IsDirectVendorInstaller && !amdItem.IsWebPortalOnly && !nvItem.IsWebPortalOnly,
            "GPU Direto: AMD Adrenalin e NVIDIA App usam download e execução direta no app (sem abrir navegador)");
        string argsWithLoc = SoftwareCatalogEngine.BuildWingetInstallArgs("RARLab.WinRAR", @"D:\Programas\WinRAR");
        Check(argsWithLoc.Contains("--location \"D:\\Programas\\WinRAR\""),
            "Instalador: Suporta diretório personalizado (--location) no winget");
        string argsSanitized = SoftwareCatalogEngine.BuildWingetInstallArgs("RARLab.WinRAR", "D:\\Apps\" && calc");
        Check(!argsSanitized.Contains("\" &&"),
            "Instalador: Sanitiza aspas em diretório personalizado evitando injeção");
        var winrarItem = SoftwareCatalogEngine.Catalog.First(x => x.Id == "ut_winrar");
        var vcItem = SoftwareCatalogEngine.Catalog.First(x => x.Id == "rt_vcredist_all");
        var chromeItem = SoftwareCatalogEngine.Catalog.First(x => x.Id == "br_chrome");
        Check(winrarItem.SupportsCustomLocation && !vcItem.SupportsCustomLocation && !chromeItem.SupportsCustomLocation &&
              SoftwareCatalogEngine.GetDefaultInstallFolder(winrarItem).Contains("WinRAR"),
            "Instalador v9.0: Chrome/Discord/Runtimes usam caminho fixo oficial evitando falhas --location");
        var (spExe, spArgs) = StartupModeHelper.SplitExecutableAndArgs("\"C:\\Program Files\\LGHUB\\lghub_system_tray.exe\" --foo");
        Check(spExe.EndsWith("lghub_system_tray.exe") && spArgs == "--foo" &&
              StartupModeHelper.AppendNativeSilentFlag(spExe, "").Equals("--background"),
            "Inicialização Nativa: Extrai .exe real e aplica flag silenciosa nativa (--background) sem duplicar Ignite Pro");

        Console.WriteLine($"\nTOTAL: {count} testes automatizados aprovados com sucesso!");
    }
}
