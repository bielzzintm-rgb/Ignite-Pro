using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using static Engine;
using static Rules;

[assembly: System.Reflection.AssemblyVersion("9.5.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("9.5.0.0")]
[assembly: System.Reflection.AssemblyProduct("Ignite Pro")]
[assembly: System.Reflection.AssemblyTitle("Ignite Pro 9.5 (v9.5.0.0)")]
[assembly: System.Reflection.AssemblyCompany("Ignite Pro Open Source Project")]
[assembly: System.Reflection.AssemblyDescription("Otimizador de desempenho, telemetria e central gamer open-source para Windows 10/11 (x64)")]
[assembly: System.Reflection.AssemblyCopyright("Copyright (c) Ignite Pro Contributors (MIT License)")]
[assembly: System.Reflection.AssemblyConfiguration("Release")]

public enum AppPage
{
    Dashboard = 0,
    GamingMode = 1,
    LiveStream = 2,
    Speedtest = 3,
    OverlayOsd = 4,
    EnergyCpu = 5,
    MemoryCleaner = 6,
    DiskOptimizer = 7,
    Drivers = 8,
    Debloat = 9,
    UninstallApps = 10,
    Processes = 11,
    Services = 12,
    Startup = 13,
    WindowsRepair = 14,
    ScriptRunner = 15,
    Defender = 16,
    CpuOverboost = 17,
    History = 18,
    Settings = 19
}

public partial class MainWindow : Window
{
    private static readonly (string section, (AppPage page, string icon, string label)[] items)[] NavGroups =
    {
        ("MONITORAMENTO", new[]
        {
            (AppPage.Dashboard, "dashboard", "Dashboard"),
            (AppPage.GamingMode, "gamepad", "Gaming Mode"),
            (AppPage.LiveStream, "broadcast", "Modo Live / Stream"),
            (AppPage.Speedtest, "network", "Speedtest (Rede)"),
            (AppPage.OverlayOsd, "gpu", "Overlay (OSD)")
        }),
        ("OTIMIZAÇÃO", new[]
        {
            (AppPage.EnergyCpu, "startup", "Energia & CPU"),
            (AppPage.MemoryCleaner, "ram", "Memory & ISLC"),
            (AppPage.DiskOptimizer, "disk", "Disk Optimizer")
        }),
        ("SISTEMA & APPS", new[]
        {
            (AppPage.Drivers, "driver", "Drivers e App"),
            (AppPage.Debloat, "debloat", "Debloat"),
            (AppPage.UninstallApps, "apps", "Desinstalar Apps"),
            (AppPage.Processes, "processes", "Processos"),
            (AppPage.Services, "services", "Serviços"),
            (AppPage.Startup, "rocket", "Inicialização")
        }),
        ("CONTROLE", new[]
        {
            (AppPage.WindowsRepair, "wrench", "Reparo do Windows"),
            (AppPage.ScriptRunner, "terminal", "Scripts (.ps1/.bat)"),
            (AppPage.Defender, "shield", "Windows Assignments"),
            (AppPage.CpuOverboost, "zap", "CPU Overboost"),
            (AppPage.History, "history", "Histórico"),
            (AppPage.Settings, "settings", "Configurações")
        })
    };

    private AppPage _page = AppPage.Dashboard;
    private AppTheme _theme = AppTheme.Dark;
    private AppTheme _themeBeforeGamer = AppTheme.Dark;
    private ThemePalette _pal;
    private int _generation;
    private bool _busy;
    private bool _reading;
    private bool _guides = true;
    private bool _notifications = true;
    private bool _gamerAutoRedTheme = true;
    private bool _autoCheckUpdatesOnStart = true;
    private bool _checkingUpdates;
    private bool _updateBannerDismissed;
    private bool _lightModeSampling;
    private CancellationTokenSource _batchCts;

    private TelemetrySnapshot _snap = new TelemetrySnapshot();
    private readonly Dictionary<string, List<double>> _history = new Dictionary<string, List<double>>();
    private readonly List<Action> _refreshCallbacks = new List<Action>();

    private Border _windowFrame;
    private Grid _rootGrid;
    private ScrollViewer _contentScroll;
    private StackPanel _body;
    private TextBlock _titleBarText;
    private TextBlock _uptimeTitleText;
    private TextBlock _clockTitleText;
    private Border _clockPillBorder;
    private TextBlock _footerStatus;
    private ProgressBar _footerProgress;
    private Button _cancelBatchBtn;
    private Border _footerBar;
    private Forms.NotifyIcon _tray;
    private readonly DispatcherTimer _timer = new DispatcherTimer();
    private readonly DispatcherTimer _clockTimer = new DispatcherTimer();
    private readonly DispatcherTimer _overlayTimer = new DispatcherTimer();
    private readonly DispatcherTimer _resizeDebounce = new DispatcherTimer();
    private readonly string _captureDir;
    private int _lastResponsiveBucket = -1;
    private bool _sidebarManualToggle;
    private bool _sidebarCollapsed;
    private bool _gameAutoPauseActive;
    private string _activeGameDetected = "";
    private bool _autoGameBoostEnabled;
    private bool _autoGameBoostActive;
    private bool _autoGameBoostStartedIslc;
    private string _autoBoostedGameName = "";

    private double EffectiveWidth => ActualWidth > 100 ? ActualWidth : Width;
    private int GetResponsiveBucket(double w) => w < 740 ? 0 : (w < 920 ? 1 : (w < 1160 ? 2 : 3));
    private bool IsUltraCompactViewport => GetResponsiveBucket(EffectiveWidth) == 0;
    private bool IsCompactViewport => GetResponsiveBucket(EffectiveWidth) <= 1;
    private bool IsMediumViewport => GetResponsiveBucket(EffectiveWidth) <= 2;

    private System.Windows.Controls.Primitives.UniformGrid MakeResponsiveUniformGrid(int wideCols, int medCols, int compactCols)
    {
        int b = GetResponsiveBucket(EffectiveWidth);
        int cols = b == 3 ? wideCols : (b == 2 ? medCols : compactCols);
        return new System.Windows.Controls.Primitives.UniformGrid { Columns = Math.Max(1, cols) };
    }

    private Grid MakeResponsiveSplitGrid(double leftStar, double rightStar)
    {
        var g = new Grid();
        if (IsCompactViewport)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        else
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(leftStar, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(rightStar, GridUnitType.Star) });
        }
        return g;
    }

    private void PlaceInResponsiveSplit(Grid split, FrameworkElement child, int slot)
    {
        if (IsCompactViewport)
        {
            child.Margin = new Thickness(0, slot == 0 ? 0 : 10, 0, 0);
            Grid.SetRow(child, slot);
        }
        else
        {
            child.Margin = new Thickness(slot == 0 ? 0 : 6, 0, slot == 0 ? 6 : 0, 0);
            Grid.SetColumn(child, slot);
        }
        split.Children.Add(child);
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("kernel32.dll")]
    private static extern ulong GetTickCount64();

    [DllImport("psapi.dll")]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);

    private void TrimSelfMemoryForTray()
    {
        try
        {
            _cachedProcs = null;
            _cachedServices = null;
            _cachedDefender = null;
            _cleanupCats = null;
            GC.Collect(2, GCCollectionMode.Optimized, false);
            EmptyWorkingSet(Process.GetCurrentProcess().Handle);
        }
        catch { }
    }

    private DateTime _lastAutoBoostCheckUtc = DateTime.MinValue;
    private DateTime _lastLiveIsoCheckUtc = DateTime.MinValue;
    private int _bgHousekeepingInFlight;

    private void TickBackgroundAutomationIfDue()
    {
        bool needAutoBoost = _autoGameBoostEnabled && (DateTime.UtcNow - _lastAutoBoostCheckUtc).TotalSeconds >= 10;
        bool needLiveIso = LiveStreamEngine.LiveModeActive && _liveTameAuxiliaries && (DateTime.UtcNow - _lastLiveIsoCheckUtc).TotalSeconds >= 15;
        if (!needAutoBoost && !needLiveIso) return;
        if (System.Threading.Interlocked.CompareExchange(ref _bgHousekeepingInFlight, 1, 0) != 0) return;

        if (needAutoBoost) _lastAutoBoostCheckUtc = DateTime.UtcNow;
        if (needLiveIso) _lastLiveIsoCheckUtc = DateTime.UtcNow;

        Task.Run(() =>
        {
            try
            {
                if (needAutoBoost) TickAutoGameBoost();
                if (needLiveIso) LiveStreamEngine.ApplyLiveCoreIsolation(true);
            }
            catch { }
            finally { System.Threading.Interlocked.Exchange(ref _bgHousekeepingInFlight, 0); }
        });
    }

    private void TickAutoGameBoost()
    {
        if (!_autoGameBoostEnabled) return;
        try
        {
            // Fast O(1) foreground check (<0.05ms, zero Process.GetProcesses() snapshot!)
            bool gameActive = TelemetryEngine.IsActiveGameRunning(out string runningGame);
            if (gameActive && !_autoGameBoostActive)
            {
                _autoGameBoostActive = true;
                _autoBoostedGameName = runningGame;
                if (!IslcTimerEngine.GetStatus().MonitorRunning)
                {
                    IslcTimerEngine.StartMonitor(IslcTimerEngine.Config);
                    _autoGameBoostStartedIslc = true;
                }
                ProcessManager.SilenceBackgroundAppsForGaming(new HashSet<int> { Process.GetCurrentProcess().Id });
            }
            else if (!gameActive && _autoGameBoostActive)
            {
                _autoGameBoostActive = false;
                _autoBoostedGameName = "";
                ProcessManager.RestoreAllModifiedProcesses();
                if (_autoGameBoostStartedIslc)
                {
                    IslcTimerEngine.StopMonitor();
                    _autoGameBoostStartedIslc = false;
                }
            }
        }
        catch { }
    }

    private void RefreshTitleBarClocks()
    {
        try
        {
            var up = TimeSpan.FromMilliseconds(GetTickCount64());
            string upText = Rules.FormatTaskManagerUptime(up);
            if (_uptimeTitleText != null)
            {
                _uptimeTitleText.Text = upText;
            }
            if (_clockTitleText != null)
            {
                var now = DateTime.Now;
                _clockTitleText.Text = now.ToString("HH:mm:ss");
                if (_clockPillBorder != null)
                    _clockPillBorder.ToolTip = now.ToString("dddd, dd/MM/yyyy — HH:mm:ss") + $"\nComputador ligado há: {upText}";
            }
        }
        catch { }
    }

    // Fix WPF WindowStyle.None maximizing behind Windows Taskbar (WM_GETMINMAXINFO -> rcWork!)
    private const int WM_GETMINMAXINFO = 0x0024;
    private const int WM_HOTKEY = 0x0312;
    private const int HOTKEY_OVERLAY_ID = 9301;
    private const int HOTKEY_BORDERLESS_ID = 9302;
    private const uint MOD_ALT = 0x0001;
    private const uint VK_F10 = 0x79;
    private const uint VK_F11 = 0x7A;
    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int x; public int y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int left, top, right, bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr handle, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_OVERLAY_ID)
        {
            EnsureOverlayConfigLoaded();
            SetOverlayActive(!_overlayCfg.Enabled);
            handled = true;
            return IntPtr.Zero;
        }
        if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_BORDERLESS_ID)
        {
            OverlayOsdWindow.ForceForegroundGameBorderless();
            _overlayWin?.EnsureTopmostNow();
            handled = true;
            return IntPtr.Zero;
        }
        if (msg == WM_GETMINMAXINFO)
        {
            var mmi = (MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(MINMAXINFO));
            IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (monitor != IntPtr.Zero)
            {
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (GetMonitorInfo(monitor, ref mi))
                {
                    mmi.ptMaxPosition.x = Math.Abs(mi.rcWork.left - mi.rcMonitor.left);
                    mmi.ptMaxPosition.y = Math.Abs(mi.rcWork.top - mi.rcMonitor.top);
                    mmi.ptMaxSize.x = Math.Abs(mi.rcWork.right - mi.rcWork.left);
                    mmi.ptMaxSize.y = Math.Abs(mi.rcWork.bottom - mi.rcWork.top);
                }
            }
            // Enforce DPI-scaled MinWidth/MinHeight on the Win32 HWND so Windows NEVER shrinks
            // the window below WPF's layout width (which previously clipped the right-edge buttons!).
            double dpiX = 1.0, dpiY = 1.0;
            try
            {
                var src = PresentationSource.FromVisual(this);
                if (src?.CompositionTarget != null)
                {
                    dpiX = src.CompositionTarget.TransformToDevice.M11;
                    dpiY = src.CompositionTarget.TransformToDevice.M22;
                }
            }
            catch { }
            mmi.ptMinTrackSize.x = Math.Max(mmi.ptMinTrackSize.x, (int)Math.Ceiling(MinWidth * dpiX));
            mmi.ptMinTrackSize.y = Math.Max(mmi.ptMinTrackSize.y, (int)Math.Ceiling(MinHeight * dpiY));
            Marshal.StructureToPtr(mmi, lParam, true);
            handled = true;
        }
        return IntPtr.Zero;
    }

    [STAThread]
    public static int MainApp(string[] args)
    {
        if (args.Length > 0 && args[0] == "--apply")
            return Engine.Admin(args);

        if (args.Length >= 2 && args[0] == StartupModeHelper.BgLaunchArg)
            return StartupModeHelper.RunBackgroundLauncher(args);

        string captureDir = null;
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--capture-audit") captureDir = args[i + 1];
        }

        string mutexName = string.IsNullOrEmpty(captureDir) ? @"Local\IgnitePro7" : @"Local\IgnitePro7Audit_" + Guid.NewGuid().ToString("N");
        using (var guard = new Mutex(true, mutexName, out bool first))
        {
            if (!first)
            {
                MessageBox.Show("O Ignite Pro já está em execução. Verifique o ícone na bandeja do Windows.", "Ignite Pro");
                return 0;
            }
            try
            {
                Engine.Init();
                GameProfileManager.EnsureInitialized();
                var app = new Application();
                var win = new MainWindow(captureDir);
                app.DispatcherUnhandledException += (s, e) =>
                {
                    IgniteDialog.ShowWarning(win, win._pal, "Operação interrompida: " + e.Exception.Message, "Ignite Pro • Aviso");
                    e.Handled = true;
                };
                if (args.Contains("--tray") && string.IsNullOrEmpty(captureDir))
                    win.WindowState = WindowState.Minimized;
                app.Run(win);
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Erro ao iniciar o Ignite Pro: " + ex.Message, "Ignite Pro");
                return 1;
            }
        }
    }

    public MainWindow(string captureDir = null)
    {
        _captureDir = captureDir;
        Title = "Ignite Pro 9.5 — PC System Optimizer";
        var wa = SystemParameters.WorkArea;
        Width = string.IsNullOrEmpty(_captureDir) ? Math.Min(1260, Math.Max(780, Math.Floor(wa.Width * 0.92))) : 1260;
        Height = string.IsNullOrEmpty(_captureDir) ? Math.Min(736, Math.Max(560, Math.Floor(wa.Height * 0.92))) : 736;
        MinWidth = 600;
        MinHeight = 520;
        _lastResponsiveBucket = GetResponsiveBucket(Width);
        _sidebarCollapsed = _lastResponsiveBucket <= 1;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        FontFamily = new FontFamily("Segoe UI");
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 42,
            CornerRadius = new CornerRadius(10),
            GlassFrameThickness = new Thickness(0),
            ResizeBorderThickness = new Thickness(6),
            UseAeroCaptionButtons = false
        });

        LoadUserPrefs();
        if (string.IsNullOrEmpty(_captureDir)) SetupTrayIcon();

        StateChanged += (s, e) =>
        {
            if (WindowState == WindowState.Minimized && IsLoaded && string.IsNullOrEmpty(_captureDir))
            {
                Hide();
                _clockTimer.Stop();
                bool needBg = (_overlayCfg != null && _overlayCfg.Enabled) || _autoGameBoostEnabled || LiveStreamEngine.LiveModeActive;
                if (!needBg) _timer.Stop();
                TrimSelfMemoryForTray();
            }
            UpdateWindowFramePadding();
        };
        Closing += (s, e) =>
        {
            if (_busy)
            {
                e.Cancel = true;
                IgniteDialog.ShowWarning(this, _pal, "Aguarde a operação atual terminar ou clique em Cancelar antes de fechar.", "Ignite Pro • Operação em Andamento");
            }
        };
        Closed += (s, e) =>
        {
            _timer.Stop();
            _clockTimer.Stop();
            _overlayTimer.Stop();
            _resizeDebounce.Stop();
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    HwndSource.FromHwnd(hwnd)?.RemoveHook(WndProc);
                    UnregisterHotKey(hwnd, HOTKEY_OVERLAY_ID);
                    UnregisterHotKey(hwnd, HOTKEY_BORDERLESS_ID);
                }
            }
            catch { }
            try { _overlayWin?.StopHooks(); _overlayWin?.Close(); } catch { }
            try { RtssSharedMemoryBridge.ReleaseOsd(); } catch { }
            try { FpsEtwEngine.Stop(); } catch { }
            try { IslcTimerEngine.Shutdown(); } catch { }
            try { TelemetryEngine.Shutdown(); } catch { }
            try
            {
                if (_tray != null)
                {
                    _tray.Visible = false;
                    var ico = _tray.Icon;
                    _tray.Icon = null;
                    ico?.Dispose();
                    _tray.ContextMenuStrip?.Dispose();
                    _tray.Dispose();
                }
            }
            catch { }
        };

        _resizeDebounce.Interval = TimeSpan.FromMilliseconds(120);
        _resizeDebounce.Tick += (s, e) =>
        {
            _resizeDebounce.Stop();
            int b = GetResponsiveBucket(EffectiveWidth);
            if (b != _lastResponsiveBucket)
            {
                _lastResponsiveBucket = b;
                if (!_sidebarManualToggle) _sidebarCollapsed = (b <= 1);
                BuildShellAndDraw(preserveScroll: true);
            }
        };
        SizeChanged += (s, e) =>
        {
            if (IsLoaded && string.IsNullOrEmpty(_captureDir))
            {
                _resizeDebounce.Stop();
                _resizeDebounce.Start();
            }
        };

        SourceInitialized += (s, e) =>
        {
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
                int pref = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(hwnd, 33, ref pref, sizeof(int));
                if (string.IsNullOrEmpty(_captureDir))
                {
                    RegisterHotKey(hwnd, HOTKEY_OVERLAY_ID, MOD_ALT, VK_F10);
                    RegisterHotKey(hwnd, HOTKEY_BORDERLESS_ID, MOD_ALT, VK_F11);
                }
            }
            catch { }
        };

        BuildShellAndDraw();

        _timer.Interval = TimeSpan.FromSeconds(3);
        _timer.Tick += async (s, e) =>
        {
            await SampleTelemetryAsync();
            TickBackgroundAutomationIfDue();
        };
        _timer.Start();

        _clockTimer.Interval = TimeSpan.FromSeconds(1);
        _clockTimer.Tick += (s, e) =>
        {
            if (IsVisible && WindowState != WindowState.Minimized)
                RefreshTitleBarClocks();
        };
        _clockTimer.Start();

        _overlayTimer.Interval = TimeSpan.FromMilliseconds(500);
        _overlayTimer.Tick += (s, e) => TickOverlayOsd();

        EnsureOverlayConfigLoaded();
        if (_overlayCfg.StartWithApp && string.IsNullOrEmpty(_captureDir))
            SetOverlayActive(true);

        Loaded += async (s, e) =>
        {
            await SampleTelemetryAsync();
            await Task.Delay(350);
            await SampleTelemetryAsync();

            if (!string.IsNullOrEmpty(_captureDir))
            {
                await RunVisualAuditCaptureAsync(_captureDir);
                Close();
                return;
            }

            if (WindowState == WindowState.Minimized) Hide();
            else if (!File.Exists(PrefPath("welcome")))
            {
                File.WriteAllText(PrefPath("welcome"), "1");
                if (AskConfirm("Iniciar o Ignite Pro na bandeja ao entrar no Windows?\nVocê pode alterar essa opção em Inicialização."))
                {
                    RunSingleTask("Inicialização automática do Ignite Pro", () => Engine.Change("start", "1", "Inicialização automática do Ignite Pro"));
                }
            }

            // Silent in-app update check on startup (never sends Windows OS notifications; zero personal data!)
            if (_autoCheckUpdatesOnStart)
                _ = CheckForUpdatesSilentlyAsync(userInitiated: false);
        };
    }

    private void LoadUserPrefs()
    {
        try
        {
            if (File.Exists(PrefPath("theme")) && int.TryParse(File.ReadAllText(PrefPath("theme")).Trim(), out int t))
                _theme = (AppTheme)Math.Max(0, Math.Min(2, t));
            if (_theme != AppTheme.Gamer) _themeBeforeGamer = _theme;
            _guides = !File.Exists(PrefPath("noguides"));
            _notifications = !File.Exists(PrefPath("nonotify"));
            _gamerAutoRedTheme = !File.Exists(PrefPath("nogamerred"));
            _autoCheckUpdatesOnStart = !File.Exists(PrefPath("noautoupdate"));
            _autoGameBoostEnabled = File.Exists(PrefPath("autogameboost"));

            if (Engine.GamerModeActive)
            {
                if (_gamerAutoRedTheme) _theme = AppTheme.Gamer;
                else if (_theme == AppTheme.Gamer) _theme = _themeBeforeGamer == AppTheme.Gamer ? AppTheme.Dark : _themeBeforeGamer;
                _page = AppPage.GamingMode;
            }
            else if (_theme == AppTheme.Gamer)
            {
                _page = AppPage.GamingMode;
            }
        }
        catch { }
    }

    private static string PrefPath(string name) => Path.Combine(Engine.Root, name);

    private void SetupTrayIcon()
    {
        try
        {
            _tray = new Forms.NotifyIcon
            {
                Text = "Ignite Pro 9.0",
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Engine.Self),
                Visible = true
            };
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Abrir Ignite Pro", null, (s, e) => RestoreFromTray());
            menu.Items.Add("Modo Gamer", null, (s, e) => { RestoreFromTray(); Navigate(AppPage.GamingMode); });
            menu.Items.Add("Alternar Overlay OSD (Alt+F10)", null, (s, e) => { EnsureOverlayConfigLoaded(); SetOverlayActive(!_overlayCfg.Enabled); });
            menu.Items.Add("Debloat Completo", null, (s, e) => { RestoreFromTray(); Navigate(AppPage.Debloat); });
            menu.Items.Add("Desinstalar Apps", null, (s, e) => { RestoreFromTray(); Navigate(AppPage.UninstallApps); });
            menu.Items.Add("-");
            menu.Items.Add("Sair", null, (s, e) => Close());
            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += (s, e) => RestoreFromTray();
        }
        catch { }
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
        if (!_clockTimer.IsEnabled) _clockTimer.Start();
        if (!_timer.IsEnabled) _timer.Start();
        RefreshTitleBarClocks();
    }

    private void UpdateWindowFramePadding()
    {
        if (_windowFrame != null)
        {
            // WM_GETMINMAXINFO already constrains maximized bounds to rcWork (never clips behind Taskbar!)
            _windowFrame.Margin = new Thickness(0);
            _windowFrame.BorderThickness = WindowState == WindowState.Maximized ? new Thickness(0) : new Thickness(1);
        }
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int pref = WindowState == WindowState.Maximized ? 1 : 2; // 1=DONOTROUND, 2=ROUND
                DwmSetWindowAttribute(hwnd, 33, ref pref, sizeof(int));
            }
        }
        catch { }
    }

    private void SetGamerAutoRedTheme(bool enable)
    {
        _gamerAutoRedTheme = enable;
        try
        {
            if (enable) File.Delete(PrefPath("nogamerred"));
            else File.WriteAllText(PrefPath("nogamerred"), "1");
        }
        catch { }

        if (Engine.GamerModeActive)
        {
            if (enable) _theme = AppTheme.Gamer;
            else if (_theme == AppTheme.Gamer) _theme = _themeBeforeGamer == AppTheme.Gamer ? AppTheme.Dark : _themeBeforeGamer;
        }
        BuildShellAndDraw();
    }

    private void SetTheme(AppTheme newTheme, bool save = true)
    {
        // Users can freely switch to Escuro or Claro WITHOUT deactivating Modo Gamer performance!
        if (Engine.GamerModeActive)
        {
            if (newTheme != AppTheme.Gamer)
            {
                _themeBeforeGamer = newTheme;
                _gamerAutoRedTheme = false;
                try { File.WriteAllText(PrefPath("nogamerred"), "1"); } catch { }
            }
            else
            {
                _gamerAutoRedTheme = true;
                try { File.Delete(PrefPath("nogamerred")); } catch { }
            }
        }
        else if (newTheme != AppTheme.Gamer)
        {
            _themeBeforeGamer = newTheme;
        }

        _theme = newTheme;
        if (save)
        {
            try { File.WriteAllText(PrefPath("theme"), ((int)_theme).ToString()); } catch { }
        }
        if (_page == AppPage.Dashboard && _theme == AppTheme.Gamer && !Engine.GamerModeActive) _page = AppPage.GamingMode;
        else if (_page == AppPage.GamingMode && _theme != AppTheme.Gamer && !Engine.GamerModeActive) _page = AppPage.Dashboard;
        BuildShellAndDraw();
    }

    private void Navigate(AppPage page)
    {
        _page = page;
        if (Engine.GamerModeActive)
        {
            // Respect user preference: Crimson Global Theme if enabled, otherwise keep Dark/Light with Modo Gamer active!
            if (_gamerAutoRedTheme) _theme = AppTheme.Gamer;
        }
        else if (_page == AppPage.GamingMode)
        {
            if (_gamerAutoRedTheme)
            {
                if (_theme != AppTheme.Gamer) _themeBeforeGamer = _theme;
                _theme = AppTheme.Gamer;
            }
        }
        else if (_page == AppPage.Dashboard && _theme == AppTheme.Gamer)
        {
            _theme = _themeBeforeGamer == AppTheme.Gamer ? AppTheme.Dark : _themeBeforeGamer;
        }
        BuildShellAndDraw();
    }

    private void BuildShellAndDraw(bool preserveScroll = false)
    {
        double savedScrollOffset = (preserveScroll && _contentScroll != null) ? _contentScroll.VerticalOffset : 0;
        _generation++;
        _refreshCallbacks.Clear();
        // Release ALL page-scoped WPF element references so old detached visual trees are immediately GC-eligible!
        _overlayPreviewHost = null;
        _overlayPreviewRetained = null;
        _overlayTableCells.Clear();
        _speedtestLiveHandler = null;
        _softHeroTitle = null;
        _softHeroBtns = null;
        _headerSoftInstallBtn = null;
        _scriptEditorBox = null;
        _scriptConsoleBox = null;
        _scriptStatusPill = null;
        _scriptStatsText = null;
        _procInspectorHost = null;
        _svcInspectorHost = null;

        _pal = ThemePalette.Create(_theme);
        Background = _pal.WindowBg;
        Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = _pal.BuildScrollBarStyle();

        _windowFrame = new Border
        {
            Background = _pal.WindowBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1)
        };
        Content = _windowFrame;

        _rootGrid = new Grid();
        _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
        _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _windowFrame.Child = _rootGrid;

        // 1. Custom Top Titlebar (Fluent 2 Tall 42px Bar with Sidebar Toggle + Update Button)
        var titleBar = new Border
        {
            Background = _pal.TitleBarBg,
            BorderBrush = _pal.Divider,
            BorderThickness = new Thickness(0, 0, 0, 1)
        };
        var tbGrid = new Grid();
        tbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftTitle = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 6, 0) };
        leftTitle.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        leftTitle.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        leftTitle.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var toggleSideBtn = MakeCaptionBtn("☰", "Alternar barra lateral", () =>
        {
            _sidebarManualToggle = true;
            _sidebarCollapsed = !_sidebarCollapsed;
            BuildShellAndDraw(preserveScroll: true);
        }, false);
        toggleSideBtn.Width = 34;
        toggleSideBtn.Height = 32;
        Grid.SetColumn(toggleSideBtn, 0);
        leftTitle.Children.Add(toggleSideBtn);

        var tbLogo = VectorIcons.CreateLogo(18);
        if (tbLogo is FrameworkElement logoFe)
        {
            logoFe.VerticalAlignment = VerticalAlignment.Center;
            logoFe.Margin = new Thickness(2, 0, 0, 0);
        }
        Grid.SetColumn(tbLogo, 1);
        leftTitle.Children.Add(tbLogo);

        string titleSuffix = Engine.GamerModeActive
            ? (IsUltraCompactViewport ? "" : " (Modo Gamer)")
            : (_theme == AppTheme.Gamer && !IsUltraCompactViewport ? " (Gamer)" : "");
        string titleBase = IsCompactViewport ? "Ignite Pro 9.5" : "Ignite Pro 9.5 — PC System Optimizer";
        _titleBarText = new TextBlock
        {
            Text = titleBase + titleSuffix,
            Foreground = _pal.TextSecondary,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(7, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(_titleBarText, 2);
        leftTitle.Children.Add(_titleBarText);
        tbGrid.Children.Add(leftTitle);

        var winControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Stretch };

        // Uptime Pill (shown on >= 740px; on ultra-compact 600-739px it's shown inside the Clock tooltip so ─ □ ✕ never clip!)
        _uptimeTitleText = null;
        if (!IsUltraCompactViewport)
        {
            var uptimeRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            uptimeRow.Children.Add(VectorIcons.Create("timer", _pal.Accent, 13));
            if (!IsCompactViewport)
            {
                uptimeRow.Children.Add(new TextBlock
                {
                    Text = "Ligado",
                    Foreground = _pal.TextMuted,
                    FontSize = 10.5,
                    Margin = new Thickness(5, 0, 4, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            _uptimeTitleText = new TextBlock
            {
                Text = FormatTaskManagerUptime(TimeSpan.FromMilliseconds(GetTickCount64())),
                Foreground = _pal.TextPrimary,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(IsCompactViewport ? 4 : 0, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            uptimeRow.Children.Add(_uptimeTitleText);
            var uptimePill = new Border
            {
                Background = _pal.SubSurfaceBg,
                BorderBrush = _pal.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Height = 28,
                Padding = new Thickness(IsCompactViewport ? 6 : 8, 0, IsCompactViewport ? 6 : 8, 0),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Tempo do computador ligado (igual ao Gerenciador de Tarefas — dias:horas:min:seg)",
                Child = uptimeRow
            };
            WindowChrome.SetIsHitTestVisibleInChrome(uptimePill, true);
            winControls.Children.Add(uptimePill);
        }

        // Live Clock Pill (Relógio local em tempo real com segundos: HH:mm:ss)
        var clockRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        clockRow.Children.Add(VectorIcons.Create("clock", _pal.Accent, 13));
        _clockTitleText = new TextBlock
        {
            Text = DateTime.Now.ToString("HH:mm:ss"),
            Foreground = _pal.TextPrimary,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(5, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        clockRow.Children.Add(_clockTitleText);
        _clockPillBorder = new Border
        {
            Background = _pal.SubSurfaceBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Height = 28,
            Padding = new Thickness(IsCompactViewport ? 6 : 8, 0, IsCompactViewport ? 6 : 8, 0),
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = DateTime.Now.ToString("dddd, dd/MM/yyyy — HH:mm:ss") + "\nComputador ligado há: " + FormatTaskManagerUptime(TimeSpan.FromMilliseconds(GetTickCount64())),
            Child = clockRow
        };
        WindowChrome.SetIsHitTestVisibleInChrome(_clockPillBorder, true);
        winControls.Children.Add(_clockPillBorder);

        winControls.Children.Add(MakeTitleBarUpdateButton());
        winControls.Children.Add(new Border
        {
            Width = 1,
            Height = 20,
            Background = _pal.Divider,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 4, 0)
        });
        winControls.Children.Add(MakeCaptionBtn("─", "Minimizar", () => WindowState = WindowState.Minimized, false));
        winControls.Children.Add(MakeCaptionBtn("□", "Maximizar ou Restaurar", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized, false));
        winControls.Children.Add(MakeCaptionBtn("✕", "Fechar", () => Close(), true));
        Grid.SetColumn(winControls, 1);
        tbGrid.Children.Add(winControls);
        titleBar.Child = tbGrid;
        Grid.SetRow(titleBar, 0);
        _rootGrid.Children.Add(titleBar);

        // 2. Main Split Workspace (Responsive Sidebar: 218px Wide | 196px Medium | 58px Compact Icon Rail)
        double sideW = _sidebarCollapsed ? 58 : (IsMediumViewport ? 196 : 218);
        var mainSplit = new Grid();
        mainSplit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(sideW) });
        mainSplit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(mainSplit, 1);
        _rootGrid.Children.Add(mainSplit);

        var sideBorder = new Border
        {
            Background = _pal.SidebarBg,
            BorderBrush = _pal.Divider,
            BorderThickness = new Thickness(0, 0, 1, 0)
        };
        var sideDock = new DockPanel();
        sideBorder.Child = sideDock;

        // Bottom Theme Selector (Seletor de Temas — compact icon cycle when collapsed!)
        var themeArea = new StackPanel { Margin = _sidebarCollapsed ? new Thickness(6, 4, 6, 8) : new Thickness(10, 2, 10, 8) };
        DockPanel.SetDock(themeArea, Dock.Bottom);
        if (!_sidebarCollapsed)
        {
            themeArea.Children.Add(new TextBlock
            {
                Text = "Seletor de Temas",
                Foreground = _pal.TextMuted,
                FontSize = 10,
                Margin = new Thickness(2, 0, 0, 4)
            });
            var themePill = new Border
            {
                Background = _pal.SubSurfaceBg,
                BorderBrush = _pal.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(3)
            };
            var themeGrid = new Grid();
            for (int i = 0; i < 3; i++) themeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var themeSpecs = new[]
            {
                (AppTheme.Light, "sun", "Claro"),
                (AppTheme.Dark, "moon", "Escuro"),
                (AppTheme.Gamer, "gamepad", "Gamer")
            };
            for (int i = 0; i < 3; i++)
            {
                var spec = themeSpecs[i];
                var tb = MakeThemeSegmentButton(spec.Item2, spec.Item3, _theme == spec.Item1, () => SetTheme(spec.Item1));
                Grid.SetColumn(tb, i);
                themeGrid.Children.Add(tb);
            }
            themePill.Child = themeGrid;
            themeArea.Children.Add(themePill);
        }
        else
        {
            var nextTheme = (AppTheme)(((int)_theme + 1) % 3);
            string ic = _theme == AppTheme.Light ? "sun" : _theme == AppTheme.Dark ? "moon" : "gamepad";
            var cycBtn = MakeThemeSegmentButton(ic, "", true, () => SetTheme(nextTheme));
            cycBtn.ToolTip = "Alternar Tema (Claro / Escuro / Gamer)";
            themeArea.Children.Add(cycBtn);
        }
        sideDock.Children.Add(themeArea);

        // Top Brand Logo
        var brandWrap = new StackPanel();
        DockPanel.SetDock(brandWrap, Dock.Top);
        var brandRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = _sidebarCollapsed ? new Thickness(0, 6, 0, 5) : new Thickness(14, 6, 10, 5),
            HorizontalAlignment = _sidebarCollapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
        brandRow.Children.Add(VectorIcons.CreateLogo(24));
        if (!_sidebarCollapsed)
        {
            brandRow.Children.Add(new TextBlock
            {
                Text = "Ignite Pro",
                Foreground = _pal.TextPrimary,
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
        }
        brandWrap.Children.Add(brandRow);
        brandWrap.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 0, 0, 4) });
        sideDock.Children.Add(brandWrap);

        // Categorized Navigation Sections (fits cleanly with responsive collapse!)
        var navStack = new StackPanel { Margin = new Thickness(0, 2, 0, 4) };
        foreach (var group in NavGroups)
        {
            if (!_sidebarCollapsed)
            {
                navStack.Children.Add(new TextBlock
                {
                    Text = group.section,
                    Foreground = _pal.TextMuted,
                    FontSize = 8.5,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(16, 4, 8, 1),
                    Opacity = 0.78
                });
            }
            else
            {
                navStack.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(10, 4, 10, 4) });
            }
            foreach (var item in group.items)
            {
                var p = item.page;
                navStack.Children.Add(MakeNavItem(item.icon, item.label, _page == p, () => Navigate(p)));
            }
        }
        var navScroll = new ScrollViewer
        {
            Content = navStack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        sideDock.Children.Add(navScroll);
        Grid.SetColumn(sideBorder, 0);
        mainSplit.Children.Add(sideBorder);

        // Content Area (adaptive padding so narrow windows have maximum usable space!)
        var contentHost = new Border { Background = _pal.ContentBg };
        double padX = IsCompactViewport ? 14 : (IsMediumViewport ? 18 : 24);
        _body = new StackPanel { Margin = new Thickness(padX, 13, padX, 16) };
        _contentScroll = new ScrollViewer
        {
            Content = _body,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        contentHost.Child = _contentScroll;
        Grid.SetColumn(contentHost, 1);
        mainSplit.Children.Add(contentHost);

        // 3. Batch Progress Footer
        _footerBar = new Border
        {
            Background = _pal.TitleBarBg,
            BorderBrush = _pal.Divider,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(14, 5, 14, 5),
            Visibility = _busy ? Visibility.Visible : Visibility.Collapsed
        };
        var footGrid = new Grid();
        footGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
        footGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _footerStatus = new TextBlock { Text = "Pronto", Foreground = _pal.TextSecondary, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        _footerProgress = new ProgressBar { Height = 6, Foreground = _pal.PrimaryGrad, Background = _pal.TrackBg, BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
        Grid.SetColumn(_footerProgress, 1);
        _cancelBatchBtn = MakeSecondaryButton("Cancelar", () => _batchCts?.Cancel(), 24, 11);
        _cancelBatchBtn.Visibility = _busy ? Visibility.Visible : Visibility.Collapsed;
        Grid.SetColumn(_cancelBatchBtn, 2);

        footGrid.Children.Add(_footerStatus);
        footGrid.Children.Add(_footerProgress);
        footGrid.Children.Add(_cancelBatchBtn);
        _footerBar.Child = footGrid;
        Grid.SetRow(_footerBar, 2);
        _rootGrid.Children.Add(_footerBar);

        // In-App Update Notification Banner (ONLY inside the app, never Windows OS notifications!)
        if (_lastUpdateCheck != null && _lastUpdateCheck.UpdateAvailable && !_updateBannerDismissed)
            _body.Children.Add(MakeInAppUpdateBanner());

        // Dispatch to diversified dedicated view
        switch (_page)
        {
            case AppPage.Dashboard: BuildDashboardPage(); break;
            case AppPage.GamingMode: BuildGamingModePage(); break;
            case AppPage.LiveStream: BuildLiveStreamPage(); break;
            case AppPage.Speedtest: BuildSpeedtestPage(); break;
            case AppPage.OverlayOsd: BuildOverlayOsdPage(); break;
            case AppPage.EnergyCpu: BuildEnergyCpuPage(); break;
            case AppPage.MemoryCleaner: BuildMemoryCleanerPage(); break;
            case AppPage.DiskOptimizer: BuildDiskOptimizerPage(); break;
            case AppPage.Drivers: BuildDriversPage(); break;
            case AppPage.Debloat: BuildDebloatPage(); break;
            case AppPage.UninstallApps: BuildUninstallAppsPage(); break;
            case AppPage.Processes: BuildProcessesPage(); break;
            case AppPage.Services: BuildServicesPage(); break;
            case AppPage.Startup: BuildStartupManagerPage(); break;
            case AppPage.WindowsRepair: BuildWindowsRepairPage(); break;
            case AppPage.ScriptRunner: BuildScriptRunnerPage(); break;
            case AppPage.Defender: BuildDefenderPage(); break;
            case AppPage.CpuOverboost: BuildCpuOverboostPage(); break;
            case AppPage.History: BuildHistoryPage(); break;
            case AppPage.Settings: BuildSettingsPage(); break;
        }

        foreach (var cb in _refreshCallbacks.ToArray()) cb();
        UpdateWindowFramePadding();

        if (preserveScroll && savedScrollOffset > 0 && _contentScroll != null)
        {
            double targetY = savedScrollOffset;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try { _contentScroll?.ScrollToVerticalOffset(targetY); } catch { }
            }), DispatcherPriority.Loaded);
        }
    }

    private Button MakeCaptionBtn(string symbol, string name, Action click, bool isClose)
    {
        var btn = new Button
        {
            Content = symbol,
            Width = 46,
            Height = 42,
            Background = Brushes.Transparent,
            Foreground = _pal.TextMuted,
            BorderThickness = new Thickness(0),
            FontSize = 11.5,
            Cursor = Cursors.Hand
        };
        WindowChrome.SetIsHitTestVisibleInChrome(btn, true);
        AutomationProperties.SetName(btn, name);

        var bd = new FrameworkElementFactory(typeof(Border));
        bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = bd };

        btn.MouseEnter += (s, e) => { btn.Background = isClose ? ThemePalette.B("#E81123") : _pal.SubSurfaceBg; btn.Foreground = isClose ? Brushes.White : _pal.TextPrimary; };
        btn.MouseLeave += (s, e) => { btn.Background = Brushes.Transparent; btn.Foreground = _pal.TextMuted; };
        btn.Click += (s, e) => click();
        return btn;
    }

    private Button MakeNavItem(string iconKey, string label, bool active, Action onClick)
    {
        var host = new Grid { Height = 28 };
        if (active)
        {
            host.Children.Add(new Border
            {
                Width = 3.5,
                Height = 18,
                CornerRadius = new CornerRadius(0, 3, 3, 0),
                Background = _pal.Accent,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = _sidebarCollapsed ? new Thickness(0) : new Thickness(12, 0, 8, 0),
            HorizontalAlignment = _sidebarCollapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(VectorIcons.Create(iconKey, active ? _pal.NavActiveIcon : _pal.NavIdleIcon, 15.5));
        if (!_sidebarCollapsed)
        {
            row.Children.Add(new TextBlock
            {
                Text = label,
                Foreground = active ? _pal.NavActiveText : _pal.TextSecondary,
                FontSize = 12.5,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                Margin = new Thickness(10, 0, 0, 0.5),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }
        host.Children.Add(row);

        var pill = new Border
        {
            Background = active ? _pal.NavActiveBg : Brushes.Transparent,
            CornerRadius = new CornerRadius(7),
            Margin = _sidebarCollapsed ? new Thickness(6, 1, 6, 1) : new Thickness(8, 1, 8, 1),
            Child = host
        };

        var btn = new Button
        {
            Content = pill,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            Cursor = Cursors.Hand,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            ToolTip = _sidebarCollapsed ? label : null
        };
        AutomationProperties.SetName(btn, label);
        var tpl = new ControlTemplate(typeof(Button));
        tpl.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
        btn.Template = tpl;

        btn.MouseEnter += (s, e) => { if (!active) pill.Background = _pal.SubSurfaceBg; };
        btn.MouseLeave += (s, e) => { if (!active) pill.Background = Brushes.Transparent; };
        btn.Click += (s, e) => { if (!_busy) onClick(); };
        return btn;
    }

    private Button MakeThemeSegmentButton(string iconKey, string label, bool active, Action onClick)
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 5) };
        Brush iconBrush = active
            ? (_theme == AppTheme.Light ? ThemePalette.B("#EA580C") : _theme == AppTheme.Dark ? ThemePalette.B("#A78BFA") : ThemePalette.B("#FF3B5C"))
            : _pal.TextMuted;
        sp.Children.Add(VectorIcons.Create(iconKey, iconBrush, 14));
        sp.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = active ? _pal.TextPrimary : _pal.TextMuted,
            FontSize = 10,
            FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 3, 0, 0)
        });

        var bd = new Border
        {
            Background = active ? _pal.CardBg : Brushes.Transparent,
            BorderBrush = active ? (_theme == AppTheme.Light ? _pal.Border : _pal.Accent) : Brushes.Transparent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Child = sp
        };
        if (active && _theme != AppTheme.Light)
            bd.Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 0, Color = _pal.AccentColor, Opacity = 0.4 };

        var btn = new Button { Content = bd, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), Cursor = Cursors.Hand };
        AutomationProperties.SetName(btn, "Tema " + label);
        var tpl = new ControlTemplate(typeof(Button));
        tpl.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
        btn.Template = tpl;
        btn.Click += (s, e) => { if (!_busy) onClick(); };
        return btn;
    }

    // Shared Design System Controls
    private Button MakePrimaryButton(string iconKey, string text, Action onClick, bool capsule = false, double height = 38, double fontSize = 13)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (!string.IsNullOrEmpty(iconKey))
            sp.Children.Add(VectorIcons.Create(iconKey, Brushes.White, 14, filled: iconKey == "sparkle" || iconKey == "flame" || iconKey == "play" || iconKey == "stop"));
        sp.Children.Add(new TextBlock
        {
            Text = text,
            Foreground = Brushes.White,
            FontSize = fontSize,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(string.IsNullOrEmpty(iconKey) ? 0 : 6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        });

        var bd = new Border
        {
            Background = _pal.PrimaryGrad,
            CornerRadius = new CornerRadius(capsule ? height / 2.0 : 8),
            Padding = new Thickness(15, 0, 15, 0),
            Height = height,
            Child = sp,
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 0, Color = _pal.GlowColor, Opacity = 0.42 }
        };

        var btn = new Button { Content = bd, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), Cursor = Cursors.Hand };
        AutomationProperties.SetName(btn, text);
        var tpl = new ControlTemplate(typeof(Button));
        tpl.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
        btn.Template = tpl;
        btn.MouseEnter += (s, e) => bd.Opacity = 0.90;
        btn.MouseLeave += (s, e) => bd.Opacity = 1.0;
        btn.Click += (s, e) => { if (!_busy) onClick(); };
        return btn;
    }

    private Button MakeSecondaryButton(string text, Action onClick, double height = 31, double fontSize = 12, bool disabled = false, string iconKey = null, string variant = "default")
    {
        height = Math.Max(height, 29);
        fontSize = Math.Max(fontSize, 11.5);
        Brush bg = _pal.ButtonBg;
        Brush border = _pal.ButtonBorder;
        Brush fg = disabled ? _pal.TextMuted : _pal.TextPrimary;
        Brush iconFg = disabled ? _pal.TextMuted : _pal.TextSecondary;

        if (!disabled && variant == "danger")
        {
            bg = ThemePalette.B(_theme == AppTheme.Light ? "#FEF2F2" : "#22E11D48");
            border = ThemePalette.B(_theme == AppTheme.Light ? "#FECACA" : "#66F43F5E");
            fg = ThemePalette.B(_theme == AppTheme.Light ? "#B91C1C" : "#FDA4AF");
            iconFg = ThemePalette.B(_theme == AppTheme.Light ? "#DC2626" : "#FB7185");
        }
        else if (!disabled && variant == "accent")
        {
            bg = ThemePalette.B(_theme == AppTheme.Light ? "#F5F3FF" : "#1F8B5CF6");
            border = _pal.Accent;
            fg = _pal.TextPrimary;
            iconFg = _pal.Accent;
        }
        else if (!disabled && variant == "success")
        {
            bg = ThemePalette.B(_theme == AppTheme.Light ? "#F0FDF4" : "#1D22C55E");
            border = ThemePalette.B(_theme == AppTheme.Light ? "#BBF7D0" : "#5922C55E");
            fg = ThemePalette.B(_theme == AppTheme.Light ? "#15803D" : "#86EFAC");
            iconFg = ThemePalette.B(_theme == AppTheme.Light ? "#16A34A" : "#4ADE80");
        }

        UIElement inner;
        if (!string.IsNullOrEmpty(iconKey))
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(VectorIcons.Create(iconKey, iconFg, Math.Max(11.5, fontSize + 1.0), filled: iconKey == "play" || iconKey == "stop"));
            sp.Children.Add(new TextBlock
            {
                Text = text,
                Foreground = fg,
                FontSize = fontSize,
                FontWeight = FontWeights.Medium,
                Margin = new Thickness(5.5, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            inner = sp;
        }
        else
        {
            inner = new TextBlock
            {
                Text = text,
                Foreground = fg,
                FontSize = fontSize,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
        }

        var bd = new Border
        {
            Background = bg,
            BorderBrush = border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(string.IsNullOrEmpty(iconKey) ? 13 : 11, 0, string.IsNullOrEmpty(iconKey) ? 13 : 12, 0),
            Height = height,
            Child = inner
        };

        var btn = new Button
        {
            Content = bd,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            Cursor = disabled ? Cursors.Arrow : Cursors.Hand,
            IsEnabled = !disabled,
            Opacity = disabled ? 0.65 : 1.0
        };
        AutomationProperties.SetName(btn, text);
        var tpl = new ControlTemplate(typeof(Button));
        tpl.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
        btn.Template = tpl;
        if (!disabled)
        {
            btn.MouseEnter += (s, e) => bd.Background = _pal.CardHoverBg;
            btn.MouseLeave += (s, e) => bd.Background = bg;
            btn.Click += (s, e) => { if (!_busy) onClick(); };
        }
        return btn;
    }

    private Border MakeCard(UIElement child, Thickness? padding = null, double radius = 10)
    {
        var b = new Border
        {
            Background = _pal.CardBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(radius),
            Padding = padding ?? new Thickness(14, 12, 14, 12),
            Child = child
        };
        if (_theme == AppTheme.Light)
            b.Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Direction = 270, Color = Colors.Black, Opacity = 0.045 };
        return b;
    }

    private Border MakeBadge(string text, bool accentStyle = false)
    {
        return new Border
        {
            Background = accentStyle ? _pal.StatusPillBg : _pal.SubSurfaceBg,
            BorderBrush = accentStyle ? _pal.StatusPillBorder : _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 2.5, 8, 2.5),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = text,
                Foreground = accentStyle ? _pal.StatusPillFg : _pal.TextSecondary,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold
            }
        };
    }

    private UIElement MakeVisualGuideBox(string text, bool inlineSingleLine = false, bool forceMandatory = false)
    {
        if (!_guides && !forceMandatory) return new Border { Height = 0 };
        Brush iconBrush = _theme == AppTheme.Gamer ? _pal.Accent : _theme == AppTheme.Dark ? ThemePalette.B("#60A5FA") : _pal.TextSecondary;
        var box = new Border
        {
            Background = _pal.GuideBg,
            BorderBrush = _pal.GuideBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(9, 6, 9, 6),
            Margin = new Thickness(0, 8, 0, 0)
        };

        if (inlineSingleLine)
        {
            var dp = new DockPanel();
            var ic = VectorIcons.Create("info", iconBrush, 13);
            DockPanel.SetDock(ic, Dock.Left);
            dp.Children.Add(ic);
            var tb = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tb.Inlines.Add(new System.Windows.Documents.Run("GUIA VISUAL: ") { FontWeight = FontWeights.Bold, Foreground = _pal.TextPrimary });
            tb.Inlines.Add(new System.Windows.Documents.Run(text) { Foreground = _pal.TextSecondary });
            dp.Children.Add(tb);
            box.Child = dp;
        }
        else
        {
            var sp = new StackPanel();
            var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
            top.Children.Add(VectorIcons.Create("info", iconBrush, 12));
            top.Children.Add(new TextBlock { Text = "GUIA VISUAL", Foreground = _pal.TextPrimary, FontSize = 10, FontWeight = FontWeights.Bold, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(top);
            sp.Children.Add(new TextBlock { Text = text, Foreground = _pal.TextSecondary, FontSize = 11, TextWrapping = TextWrapping.Wrap, LineHeight = 14.5 });
            box.Child = sp;
        }
        return box;
    }

    private UIElement MakePageHeader(string breadcrumb, string title, string subtitle, UIElement rightAction)
    {
        var container = new StackPanel();
        var left = new StackPanel();
        left.Children.Add(new TextBlock { Text = breadcrumb, Foreground = _pal.TextMuted, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
        left.Children.Add(new TextBlock { Text = title, Foreground = _pal.TextPrimary, FontSize = IsCompactViewport ? 19 : 21.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 1, 0, 2), TextWrapping = TextWrapping.Wrap });
        left.Children.Add(new TextBlock { Text = subtitle, Foreground = _pal.TextMuted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap });

        if (IsCompactViewport || rightAction == null)
        {
            container.Children.Add(left);
            if (rightAction != null)
            {
                var actWrap = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 6) };
                actWrap.Children.Add(rightAction);
                container.Children.Add(actWrap);
            }
        }
        else
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(left);

            var rightHost = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12, 0, 0, 0) };
            rightHost.Children.Add(rightAction);
            Grid.SetColumn(rightHost, 1);
            grid.Children.Add(rightHost);
            container.Children.Add(grid);
        }

        container.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 2, 0, 12) });
        return container;
    }

    private Grid MakeSearchBoxWithPlaceholder(string initialText, string placeholder, out TextBox tb)
    {
        var g = new Grid();
        var box = new TextBox
        {
            Text = initialText ?? "",
            Background = _pal.CardBg,
            Foreground = _pal.TextPrimary,
            CaretBrush = _pal.TextPrimary,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 5, 8, 5),
            FontSize = 12
        };
        var ph = new TextBlock
        {
            Text = placeholder,
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Visibility = string.IsNullOrEmpty(initialText) ? Visibility.Visible : Visibility.Collapsed
        };
        box.TextChanged += (s, e) => ph.Visibility = string.IsNullOrEmpty(box.Text) ? Visibility.Visible : Visibility.Collapsed;
        g.Children.Add(box);
        g.Children.Add(ph);
        tb = box;
        return g;
    }

    private Grid MakeSettingRow(string iconKey, string title, string subtitle, UIElement rightControl, double titleWidth = 230)
    {
        var g = new Grid { MinHeight = 40, Margin = new Thickness(0, 3, 0, 3) };
        if (IsCompactViewport)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var ic = VectorIcons.Create(iconKey, _pal.Accent, 14.5);
            ic.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            g.Children.Add(ic);

            var txtStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 10, 0) };
            txtStack.Children.Add(new TextBlock { Text = title, Foreground = _pal.TextPrimary, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            txtStack.Children.Add(new TextBlock { Text = subtitle, Foreground = _pal.TextMuted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) });
            Grid.SetColumn(txtStack, 1);
            g.Children.Add(txtStack);

            if (rightControl != null)
            {
                if (rightControl is FrameworkElement fe) fe.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(rightControl, 2);
                g.Children.Add(rightControl);
            }
            return g;
        }

        double effTitleW = IsMediumViewport ? Math.Min(titleWidth, 195) : titleWidth;
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(effTitleW) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var ic2 = VectorIcons.Create(iconKey, _pal.Accent, 14.5);
        ic2.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        g.Children.Add(ic2);

        var t = new TextBlock
        {
            Text = title,
            Foreground = _pal.TextPrimary,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(9, 0, 8, 0),
            TextWrapping = TextWrapping.Wrap
        };
        Grid.SetColumn(t, 1);
        g.Children.Add(t);

        var sub = new TextBlock
        {
            Text = subtitle,
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 10, 0),
            TextWrapping = TextWrapping.Wrap
        };
        Grid.SetColumn(sub, 2);
        g.Children.Add(sub);

        if (rightControl != null)
        {
            if (rightControl is FrameworkElement fe) fe.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(rightControl, 3);
            g.Children.Add(rightControl);
        }
        return g;
    }

    private void RecordHistory(string key, double value)
    {
        if (!_history.TryGetValue(key, out var list)) { list = new List<double>(); _history[key] = list; }
        if (!double.IsNaN(value) && !double.IsInfinity(value)) list.Add(value);
        if (list.Count > 36) list.RemoveAt(0);
    }

    private TelemetryReadMask BuildOverlayOnlyReadMask()
    {
        var m = TelemetryReadMask.None;
        var vis = _overlayCfg?.VisibleMetrics;
        if (vis == null) return TelemetryReadMask.Cpu | TelemetryReadMask.Ram | TelemetryReadMask.Gpu;
        if (vis.Contains("cpu_usage") || vis.Contains("cpu_clock") || vis.Contains("cpu_cores") || vis.Contains("cpu_model")) m |= TelemetryReadMask.Cpu;
        if (vis.Contains("ram_usage") || vis.Contains("ram_detail")) m |= TelemetryReadMask.Ram;
        if (vis.Contains("gpu_usage") || vis.Contains("gpu_temp") || vis.Contains("gpu_vram") || vis.Contains("gpu_power")) m |= TelemetryReadMask.Gpu;
        if (vis.Contains("net_speed")) m |= TelemetryReadMask.Net;
        if (vis.Contains("net_ping")) m |= TelemetryReadMask.Ping;
        if (vis.Contains("disk_free")) m |= TelemetryReadMask.Drives;
        return m;
    }

    private async Task SampleTelemetryAsync()
    {
        bool overlayOn = _overlayCfg != null && _overlayCfg.Enabled;
        if (_reading || (!IsVisible && !overlayOn) || _busy) return;
        // v9.5 Zero-Overhead Game Protection: pause heavy telemetry when a game is running & Ignite Pro is unfocused
        if (!overlayOn && string.IsNullOrEmpty(_captureDir) && !IsActive)
        {
            bool gameRunning = await Task.Run(() => TelemetryEngine.IsActiveGameRunning(out _activeGameDetected));
            _gameAutoPauseActive = gameRunning;
            if (gameRunning) return;
        }
        else
        {
            _gameAutoPauseActive = false;
        }

        _reading = true;
        try
        {
            TelemetryReadMask mask;
            bool needPerCore = IsVisible && _page == AppPage.EnergyCpu;
            bool needPing;
            if (!IsVisible && overlayOn)
            {
                // Ultra-lean Overlay-only mode: read ONLY the sensors actively toggled ON in the Overlay table!
                mask = BuildOverlayOnlyReadMask();
                needPing = (mask & TelemetryReadMask.Ping) != 0;
            }
            else
            {
                needPing = _page == AppPage.Dashboard || _page == AppPage.GamingMode ||
                           (overlayOn && _overlayCfg.VisibleMetrics.Contains("net_ping"));
                mask = TelemetryReadMask.All;
                if (!needPing) mask &= ~TelemetryReadMask.Ping;
                if (needPerCore) mask |= TelemetryReadMask.PerCore;
            }

            _snap = await Task.Run(() => TelemetryEngine.Read(needPerCore, needPing, mask));

            if (IsVisible)
            {
                RecordHistory("CPU", _snap.CpuUsagePercent);
                RecordHistory("RAM", _snap.RamUsagePercent);
                RecordHistory("GPU", _snap.GpuUsagePercent);
                RecordHistory("NET_PING", double.IsNaN(_snap.PingMs) ? _snap.NetDownloadMbps : _snap.PingMs);
                RecordHistory("DISK", _snap.DiskActivityPercent);
                foreach (var cb in _refreshCallbacks.ToArray()) cb();
            }
        }
        catch { }
        finally { _reading = false; }
    }

    private bool AskConfirm(string msg, string title = "Ignite Pro • Confirmar", string confirmLabel = "Confirmar", bool danger = false) =>
        IgniteDialog.AskConfirm(this, _pal, msg, title, confirmLabel, "Cancelar", danger);

    private void Notify(string msg, string title = "Ignite Pro")
    {
        if (_notifications)
            IgniteDialog.ShowInfo(this, _pal, msg, title);
    }

    private void NotifySuccess(string msg, string title = "Ignite Pro • Concluído")
    {
        if (_notifications)
            IgniteDialog.ShowSuccess(this, _pal, msg, title);
    }

    private void NotifyWarning(string msg, string title = "Ignite Pro • Atenção")
    {
        IgniteDialog.ShowWarning(this, _pal, msg, title);
    }

    private void NotifyError(string msg, string title = "Ignite Pro • Erro")
    {
        IgniteDialog.ShowError(this, _pal, msg, title);
    }

    private void RunSingleTask(string name, Func<StepOutcome> work) =>
        RunBatchTasks(new List<BatchStep> { new BatchStep { Id = "single", Name = name, Work = work } });

    private async void RunBatchTasks(List<BatchStep> steps)
    {
        if (_busy || steps == null || steps.Count == 0) return;
        _busy = true;
        _batchCts = new CancellationTokenSource();
        _footerBar.Visibility = Visibility.Visible;
        _cancelBatchBtn.Visibility = Visibility.Visible;
        _contentScroll.IsEnabled = false;

        List<BatchResultItem> results = null;
        try
        {
            results = await Task.Run(() => DependencyBatchExecutor.Execute(
                steps,
                () => _batchCts.IsCancellationRequested,
                (idx, total, stepName) => Dispatcher.Invoke(() =>
                {
                    _footerStatus.Text = $"Etapa {idx} de {total} • {stepName}";
                    _footerProgress.IsIndeterminate = true;
                })));
        }
        finally
        {
            _busy = false;
            _contentScroll.IsEnabled = true;
            _footerProgress.IsIndeterminate = false;
            _cancelBatchBtn.Visibility = Visibility.Collapsed;
            _batchCts?.Dispose();
            _batchCts = null;
        }

        if (results != null)
        {
            int ok = results.Count(r => r.Status == StepStatus.Applied || r.Status == StepStatus.AlreadySet);
            int bad = results.Count - ok;
            _footerProgress.Value = results.Count > 0 ? (100.0 * ok / results.Count) : 0;
            _footerStatus.Text = $"Concluído: {ok} confirmado(s) • {bad} pendente(s)/recusado(s)";
            await SampleTelemetryAsync();
            BuildShellAndDraw();

            var summary = string.Join("\n", results.Select(r => $"• [{TranslateStepStatus(r.Status)}] {r.Name}: {r.Message}"));
            if (bad > 0)
                IgniteDialog.ShowWarning(this, _pal, summary, "Ignite Pro • Confira o resultado");
            else if (_notifications)
                IgniteDialog.ShowSuccess(this, _pal, summary, "Ignite Pro • Resultado");
        }
    }

    private static string TranslateStepStatus(StepStatus s)
    {
        switch (s)
        {
            case StepStatus.Applied: return "Aplicado";
            case StepStatus.AlreadySet: return "Já estava assim";
            case StepStatus.Skipped: return "Ignorado";
            case StepStatus.Refused: return "Recusado";
            case StepStatus.Indeterminate: return "Aguardando verificação";
            default: return "Falhou";
        }
    }

    private void LaunchExternal(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) { IgniteDialog.ShowError(this, _pal, "Não foi possível abrir o recurso:\n" + ex.Message, "Ignite Pro"); }
    }

    // Automated Visual Capture for All 11 Diversified Screens across Themes!
    private async Task RunVisualAuditCaptureAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        for (int s = 0; s < 5; s++)
        {
            await SampleTelemetryAsync();
            await Task.Delay(180);
        }

        var shots = new (string file, AppTheme theme, AppPage page)[]
        {
            ("01-Dashboard-Claro.png", AppTheme.Light, AppPage.Dashboard),
            ("02-Dashboard-Escuro.png", AppTheme.Dark, AppPage.Dashboard),
            ("03-GamingMode-Gamer.png", AppTheme.Gamer, AppPage.GamingMode),
            ("04-Dashboard-Gamer-Global.png", AppTheme.Gamer, AppPage.Dashboard),
            ("05-EnergiaCpu-Escuro.png", AppTheme.Dark, AppPage.EnergyCpu),
            ("06-MemoryCleaner-Escuro.png", AppTheme.Dark, AppPage.MemoryCleaner),
            ("07-DiskOptimizer-Escuro.png", AppTheme.Dark, AppPage.DiskOptimizer),
            ("08-DesinstalarApps-Escuro.png", AppTheme.Dark, AppPage.UninstallApps),
            ("09-DesinstalarApps-Gamer.png", AppTheme.Gamer, AppPage.UninstallApps),
            ("10-Processos-MasterDetail-Escuro.png", AppTheme.Dark, AppPage.Processes),
            ("11-Servicos-MasterDetail-Escuro.png", AppTheme.Dark, AppPage.Services),
            ("12-Inicializacao-DualScope-Escuro.png", AppTheme.Dark, AppPage.Startup),
            ("13-Historico-Timeline-Escuro.png", AppTheme.Dark, AppPage.History),
            ("14-Configuracoes-Escuro.png", AppTheme.Dark, AppPage.Settings),
            ("15-EnergiaCpu-Gamer.png", AppTheme.Gamer, AppPage.EnergyCpu),
            ("19-Scripts-Executor-Escuro.png", AppTheme.Dark, AppPage.ScriptRunner),
            ("20-Scripts-Executor-Gamer.png", AppTheme.Gamer, AppPage.ScriptRunner),
            ("21-ReparoWindows-Escuro.png", AppTheme.Dark, AppPage.WindowsRepair),
            ("22-ReparoWindows-Gamer.png", AppTheme.Gamer, AppPage.WindowsRepair),
            ("24-Drivers-Escuro.png", AppTheme.Dark, AppPage.Drivers),
            ("25-Drivers-Gamer.png", AppTheme.Gamer, AppPage.Drivers),
            ("29-Debloat-Aba-Escuro.png", AppTheme.Dark, AppPage.Debloat),
            ("30-Debloat-Aba-Gamer.png", AppTheme.Gamer, AppPage.Debloat),
            ("36-ModoLive-Stream-Escuro.png", AppTheme.Dark, AppPage.LiveStream),
            ("37-ModoLive-Stream-Gamer.png", AppTheme.Gamer, AppPage.LiveStream),
            ("38-Speedtest-Escuro.png", AppTheme.Dark, AppPage.Speedtest),
            ("40-Memory-ISLC-050ms-Escuro.png", AppTheme.Dark, AppPage.MemoryCleaner),
            ("41-Defender-Exclusoes-Escuro.png", AppTheme.Dark, AppPage.Defender),
            ("42-Servicos-Inuteis-Escuro.png", AppTheme.Dark, AppPage.Services)
        };

        foreach (var sh in shots)
        {
            _theme = sh.theme;
            _page = sh.page;
            if (sh.page == AppPage.Settings) _settingsTab = 0;
            if (sh.page == AppPage.Drivers) _driversSubTab = 0;
            if (sh.page == AppPage.GamingMode) _gamingSubTab = 0;
            if (sh.page == AppPage.EnergyCpu) await SampleTelemetryAsync();
            BuildShellAndDraw();
            UpdateLayout();
            int waitMs = sh.page == AppPage.UninstallApps ? 4800 : (sh.page == AppPage.Drivers || sh.page == AppPage.Services || sh.page == AppPage.Processes || sh.page == AppPage.Defender) ? 2400 : 450;
            await Task.Delay(waitMs);
            UpdateLayout();
            SaveVisualPng(Path.Combine(outDir, sh.file));
        }

        // Capture v9.4 Overlay OSD Pro v2 tab (real detected monitor Hz + WinEventHook Topmost v2 + RTSS Bridge!)
        _theme = AppTheme.Dark;
        _page = AppPage.OverlayOsd;
        var capMon = DisplayMonitorHelper.GetPrimaryMonitor();
        _lastFpsSnap = new FpsMetricsSnapshot
        {
            Fps = 284,
            FrameTimeMs = 3.5,
            OnePercentLowFps = 218,
            MonitorRefreshHz = capMon.RefreshHz,
            MonitorDeviceName = capMon.DeviceName,
            TrackedProcessName = "VALORANT-Win64-Shipping",
            IsForegroundGameActive = true,
            UsingEtw = true,
            SourceMode = "ETW DXGI/DxgKrnl (PresentMon)",
            RecentFrameTimesMs = new List<double> { 3.4, 3.5, 3.6, 3.5, 3.9, 3.5, 3.4, 3.6, 3.5, 3.7, 3.5, 3.4 }
        };
        BuildShellAndDraw();
        UpdateLayout();
        await Task.Delay(500);
        UpdateLayout();
        SaveVisualPng(Path.Combine(outDir, "46-Overlay-OSD-Tabela-Escuro.png"));

        // Capture v9.1 optional CPU Overboost Pro tab in Controle!
        _theme = AppTheme.Dark;
        _page = AppPage.CpuOverboost;
        BuildShellAndDraw();
        UpdateLayout();
        await Task.Delay(500);
        UpdateLayout();
        SaveVisualPng(Path.Combine(outDir, "45-CpuOverboost-Controle-Escuro.png"));

        // Capture v9.0 Gaming > Anti-Stutter & Registro Pro sub-tab!
        _theme = AppTheme.Gamer;
        _page = AppPage.GamingMode;
        _gamingSubTab = 1;
        BuildShellAndDraw();
        UpdateLayout();
        await Task.Delay(1800);
        UpdateLayout();
        SaveVisualPng(Path.Combine(outDir, "39-Gaming-AntiStutter-Registro-Gamer.png"));

        // Capture v9.0 Responsive Compact Window (860x620) on Gaming Mode + Ultra-Compact (620x640) on Dashboard!
        double origW = Width, origH = Height;
        Width = 860;
        Height = 620;
        _lastResponsiveBucket = GetResponsiveBucket(860);
        _sidebarCollapsed = true;
        _gamingSubTab = 0;
        BuildShellAndDraw();
        UpdateLayout();
        await Task.Delay(500);
        UpdateLayout();
        SaveVisualPng(Path.Combine(outDir, "43-JanelaPequena-860x620-Gaming-Responsivo.png"));

        _theme = AppTheme.Dark;
        _page = AppPage.Dashboard;
        Width = 620;
        Height = 640;
        _lastResponsiveBucket = GetResponsiveBucket(620);
        _sidebarCollapsed = true;
        BuildShellAndDraw();
        UpdateLayout();
        await Task.Delay(500);
        UpdateLayout();
        SaveVisualPng(Path.Combine(outDir, "44-JanelaUltraCompacta-620x640-Dashboard.png"));

        Width = origW;
        Height = origH;
        _lastResponsiveBucket = GetResponsiveBucket(origW);
        _sidebarCollapsed = false;

        // Capture new Preview 3.1 Settings subtabs (Atualizações & LGPD, Meu PC Peças, Sobre & Wiki)
        var settingsSubShots = new (string file, int tab, int waitMs)[]
        {
            ("16-Config-Atualizacoes-LGPD.png", 1, 500),
            ("17-Config-MeuPC-Pecas.png", 2, 1600),
            ("18-Config-Sobre-Wiki.png", 3, 500)
        };
        _theme = AppTheme.Dark;
        _page = AppPage.Settings;
        foreach (var ss in settingsSubShots)
        {
            _settingsTab = ss.tab;
            BuildShellAndDraw();
            UpdateLayout();
            await Task.Delay(ss.waitMs);
            UpdateLayout();
            SaveVisualPng(Path.Combine(outDir, ss.file));
        }
        // Capture real maximized window + Update button states (gray vs glowing + in-app banner!)
        WindowState = WindowState.Maximized;
        _theme = AppTheme.Dark;
        _page = AppPage.Settings;
        _settingsTab = 0;
        BuildShellAndDraw();
        UpdateLayout();
        await Task.Delay(500);
        UpdateLayout();
        SaveVisualPng(Path.Combine(outDir, "23-Maximizado-TemaEscuro-ModoGamer.png"));
        WindowState = WindowState.Normal;

        // State 1: Normal gray update button (up to date)
        _lastUpdateCheck = null;
        _updateBannerDismissed = false;
        _theme = AppTheme.Dark;
        _page = AppPage.Dashboard;
        BuildShellAndDraw();
        UpdateLayout();
        await Task.Delay(400);
        SaveVisualPng(Path.Combine(outDir, "26-Atualizacao-Normal-Cinza.png"));

        // State 2: Glowing update button + In-App notification banner (previewing update available)
        _lastUpdateCheck = new UpdateCheckResult
        {
            Success = true,
            UpdateAvailable = true,
            CurrentVersion = Rules.AppVersion,
            LatestVersion = "7.0.4.0",
            InstallerFileName = "IgnitePro-7.0-Preview3-Setup-x64.exe",
            StatusMessage = "Nova versão disponível: v7.0.4.0 (atual: v" + Rules.AppVersion + ")."
        };
        _updateBannerDismissed = false;
        BuildShellAndDraw();
        UpdateLayout();
        await Task.Delay(450);
        SaveVisualPng(Path.Combine(outDir, "27-Atualizacao-Disponivel-Brilhando.png"));
        _lastUpdateCheck = null;

        // Capture real interactive Debloat Pop-up Wizard (preview mode — modifies nothing!)
        var sampleWizardItems = new List<DebloatWizardItem>
        {
            new DebloatWizardItem
            {
                Key = "Clipchamp.Clipchamp",
                Name = "Clipchamp",
                KindLabel = "App UWP Opcional",
                IconKey = "broom",
                Description = "Editor de vídeo pré-instalado da Microsoft.",
                VisualGuideTip = "Remove apenas o aplicativo opcional 'Clipchamp' da sua conta. Você pode reinstalá-lo quando quiser na Microsoft Store. Nenhum componente essencial do sistema é afetado."
            },
            new DebloatWizardItem
            {
                Key = "Microsoft.BingNews",
                Name = "Notícias",
                KindLabel = "App UWP Opcional",
                IconKey = "broom",
                Description = "Aplicativo de notícias MSN.",
                VisualGuideTip = "Remove apenas o aplicativo de notícias. 100% seguro e reinstalável pela Loja."
            },
            new DebloatWizardItem
            {
                Key = "SoftLandingEnabled",
                Name = "Mostrar dicas do Windows",
                KindLabel = "Preferência HKCU",
                IconKey = "settings",
                Description = "Sugestões e notificações promocionais do Windows.",
                VisualGuideTip = "Desativa dicas promocionais apenas na sua conta de usuário (HKCU). 100% reversível em 1 clique no Histórico."
            }
        };
        var wiz = new DebloatWizardWindow(this, _pal, sampleWizardItems, previewOnly: true);
        wiz.Show();
        wiz.UpdateLayout();
        await Task.Delay(350);
        SaveVisualPngOf(wiz, Path.Combine(outDir, "28-Debloat-Assistente-Interativo.png"));
        wiz.Close();

        // Capture real themed IgniteDialog pop-up (replacing Windows gray MessageBox!)
        var demoDlg = new IgniteDialog(this, _pal, IgniteDialogKind.Success, "Ignite Pro • Atualizações",
            "Você já está na versão mais recente do Ignite Pro (v" + Rules.AppVersion + ").\n\nTodas as verificações de integridade SHA-256 e privacidade estão em dia.", "Perfeito");
        demoDlg.Show();
        demoDlg.UpdateLayout();
        await Task.Delay(250);
        SaveVisualPngOf(demoDlg, Path.Combine(outDir, "31-Popup-Nativo-Tematico.png"));
        demoDlg.Close();

        // Capture Add Startup App Modal
        var addStartDlg = new AddStartupAppDialog(this, _pal);
        addStartDlg.Show();
        addStartDlg.UpdateLayout();
        await Task.Delay(3200);
        addStartDlg.UpdateLayout();
        SaveVisualPngOf(addStartDlg, Path.Combine(outDir, "32-Adicionar-App-Inicializacao.png"));
        addStartDlg.Close();

        // Capture live Driver Install Progress modal preview (modifies nothing!)
        var demoDriverUpdates = new List<PendingWhqlDriverUpdate>
        {
            new PendingWhqlDriverUpdate { Title = "Realtek Semiconductor Corp. - Net - 10.80.407.2026", DriverManufacturer = "Realtek", DriverClass = "Rede", SizeMB = 4.2 },
            new PendingWhqlDriverUpdate { Title = "Advanced Micro Devices, Inc. - Display - 32.0.21030.2001", DriverManufacturer = "AMD", DriverClass = "Vídeo / GPU", SizeMB = 68.5 },
            new PendingWhqlDriverUpdate { Title = "Intel Corporation - Bluetooth - 23.40.1.1", DriverManufacturer = "Intel", DriverClass = "Bluetooth", SizeMB = 12.1 }
        };
        var drvProgDlg = new DriverInstallProgressWindow(this, _pal, demoDriverUpdates, previewOnly: true);
        drvProgDlg.Show();
        drvProgDlg.UpdateLayout();
        await Task.Delay(250);
        SaveVisualPngOf(drvProgDlg, Path.Combine(outDir, "33-Drivers-Instalando-AoVivo.png"));
        drvProgDlg.Close();

        // Capture new Programas & Runtimes sub-tab inside Drivers + Live Software Installer modal
        _theme = AppTheme.Dark;
        _page = AppPage.Drivers;
        _driversSubTab = 1;
        _softCategory = "Todos";
        BuildShellAndDraw();
        UpdateLayout();
        await Task.Delay(3200);
        UpdateLayout();
        SaveVisualPng(Path.Combine(outDir, "34-Drivers-Programas-Runtimes-Escuro.png"));

        var demoSoftList = SoftwareCatalogEngine.Catalog
            .Where(i => i.Id == "rt_vcredist_all" || i.Id == "rt_directx" || i.Id == "ut_winrar")
            .ToList();
        var softProgDlg = new SoftwareInstallProgressWindow(this, _pal, demoSoftList, previewOnly: true);
        softProgDlg.Show();
        softProgDlg.UpdateLayout();
        await Task.Delay(250);
        SaveVisualPngOf(softProgDlg, Path.Combine(outDir, "35-Drivers-Programas-Instalando-AoVivo.png"));
        softProgDlg.Close();

        _driversSubTab = 0;
        _settingsTab = 0;
    }

    private void SaveVisualPngOf(Window targetWin, string path)
    {
        var dpi = VisualTreeHelper.GetDpi(targetWin);
        int w = (int)Math.Round(targetWin.ActualWidth * dpi.DpiScaleX);
        int h = (int)Math.Round(targetWin.ActualHeight * dpi.DpiScaleY);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(_pal.WindowBg, null, new Rect(0, 0, targetWin.ActualWidth, targetWin.ActualHeight));
            dc.DrawRectangle(new VisualBrush(targetWin), null, new Rect(0, 0, targetWin.ActualWidth, targetWin.ActualHeight));
        }
        var rtb = new RenderTargetBitmap(w, h, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using (var fs = File.Create(path)) enc.Save(fs);
    }

    private void SaveVisualPng(string path)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        int w = (int)Math.Round(ActualWidth * dpi.DpiScaleX);
        int h = (int)Math.Round(ActualHeight * dpi.DpiScaleY);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(_pal.WindowBg, null, new Rect(0, 0, ActualWidth, ActualHeight));
            dc.DrawRectangle(new VisualBrush(this), null, new Rect(0, 0, ActualWidth, ActualHeight));
        }
        var rtb = new RenderTargetBitmap(w, h, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using (var fs = File.Create(path)) enc.Save(fs);
    }
}

public static class Start
{
    [STAThread]
    public static int Main(string[] args) => MainWindow.MainApp(args);
}
