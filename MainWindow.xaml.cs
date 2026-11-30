using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace BawahSaja;

public partial class MainWindow : Window
{
    private const double BaseSize = 44;
    private const double MaxScale = 1.65;
    private const double InfluenceRadius = 115;
    private const double Smoothing = 0.28;
    private const double AutoHideSmoothing = 0.22;
    private const double BottomRevealDistance = 24;
    private const double HiddenDockVisibleHeight = 42;

    private readonly List<DockSlot> _slots = new();
    private readonly Dictionary<string, ImageSource?> _iconCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _refreshTimer;
    private readonly DispatcherTimer _configReloadTimer;
    private FileSystemWatcher? _configWatcher;
    private List<PinnedAppItem> _pinnedApps;
    private bool _autoHideEnabled;
    private bool _mouseInputTransparent;
    private int? _lastWidthSlotCount;
    private double? _pointerXInDock;

    private sealed class DockSlot
    {
        public required string KeyPath { get; init; }
        public required Border IconBox { get; init; }
        public required Ellipse ActiveDot { get; init; }
        public required StackPanel SlotStack { get; init; }
        public string Name { get; set; } = string.Empty;
        public string ExePath { get; set; } = string.Empty;
        public string LaunchTarget { get; set; } = string.Empty;
        public IntPtr? WindowHandle { get; set; }
        public bool IsRunning { get; set; }
        public double CurrentScale { get; set; } = 1.0;
        public double TargetScale { get; set; } = 1.0;
    }

    private sealed record SlotInfo(
        string KeyPath,
        string Name,
        string ExePath,
        string LaunchTarget,
        IntPtr? Handle,
        bool IsRunning);

    public MainWindow()
    {
        InitializeComponent();

        PinnedAppsSettings settings = PinnedAppsConfig.LoadOrCreateDefault();
        _pinnedApps = settings.Apps;
        _autoHideEnabled = settings.AutoHide;
        AutoHideMenuItem.IsChecked = _autoHideEnabled;

        _refreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1.5)
        };
        _refreshTimer.Tick += (_, _) => RebuildDockSlots();

        _configReloadTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(350)
        };
        _configReloadTimer.Tick += OnConfigReloadTimerTick;

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closed += OnClosed;
        MouseMove += OnDockMouseMove;
        MouseLeave += OnDockMouseLeave;

        StartConfigWatcher();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        WindowInteropHelperEx.HideFromAltTab(this);
        PositionAtBottomCenter();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        RebuildDockSlots();
        CompositionTarget.Rendering += OnRendering;
        _refreshTimer.Start();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _refreshTimer.Stop();
        _configReloadTimer.Stop();
        _configWatcher?.Dispose();
        _configWatcher = null;
        CompositionTarget.Rendering -= OnRendering;
    }

    private void StartConfigWatcher()
    {
        try
        {
            string configPath = PinnedAppsConfig.GetConfigFilePath();
            string? directory = Path.GetDirectoryName(configPath);
            string fileName = Path.GetFileName(configPath);
            if (string.IsNullOrEmpty(directory))
                return;

            _configWatcher = new FileSystemWatcher(directory, fileName)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
            };
            _configWatcher.Changed += OnConfigFileChanged;
            _configWatcher.Created += OnConfigFileChanged;
            _configWatcher.Deleted += OnConfigFileChanged;
            _configWatcher.Renamed += OnConfigFileRenamed;
            _configWatcher.Error += OnConfigWatcherError;
            _configWatcher.EnableRaisingEvents = true;
        }
        catch (IOException ex)
        {
            Trace.TraceWarning("Could not watch the pinned apps configuration: {0}", ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            Trace.TraceWarning("Could not watch the pinned apps configuration: {0}", ex.Message);
        }
        catch (ArgumentException ex)
        {
            Trace.TraceWarning("Could not watch the pinned apps configuration: {0}", ex.Message);
        }
    }

    private void OnConfigFileChanged(object sender, FileSystemEventArgs e)
    {
        QueueConfigReload();
    }

    private void OnConfigFileRenamed(object sender, RenamedEventArgs e)
    {
        QueueConfigReload();
    }

    private void OnConfigWatcherError(object sender, ErrorEventArgs e)
    {
        Trace.TraceWarning("Pinned apps file watcher error: {0}", e.GetException().Message);
        QueueConfigReload();
    }

    private void QueueConfigReload()
    {
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            return;

        try
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                _configReloadTimer.Stop();
                _configReloadTimer.Start();
            }));
        }
        catch (InvalidOperationException ex)
        {
            Trace.TraceWarning("Could not queue a pinned apps reload: {0}", ex.Message);
        }
    }

    private void OnConfigReloadTimerTick(object? sender, EventArgs e)
    {
        _configReloadTimer.Stop();
        ReloadConfiguration(showErrors: false);
    }

    private bool ReloadConfiguration(bool showErrors)
    {
        string configPath = PinnedAppsConfig.GetConfigFilePath();
        if (!PinnedAppsConfig.TryLoad(configPath, out PinnedAppsSettings? settings, out string? error))
        {
            Trace.TraceWarning("Pinned apps configuration was not reloaded: {0}", error);
            if (showErrors)
            {
                MessageBox.Show(
                    $"Tidak dapat memuat konfigurasi aplikasi:\n{error}",
                    "BawahSaja",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            return false;
        }

        ApplySettings(settings!);
        return true;
    }

    private void ApplySettings(PinnedAppsSettings settings)
    {
        _pinnedApps = settings.Apps;
        _autoHideEnabled = settings.AutoHide;
        AutoHideMenuItem.IsChecked = _autoHideEnabled;
        RebuildDockSlots();
    }

    private void PositionAtBottomCenter()
    {
        Rect workArea = SystemParameters.WorkArea;
        Left = workArea.Left + (workArea.Width - Width) / 2;
        Top = workArea.Bottom - Height - 8;
    }

    private void UpdateWindowWidthAndCenter(int slotCount)
    {
        const double slotHorizontalMargin = 12;
        double baseSlotWidth = BaseSize + slotHorizontalMargin;
        double expansionAllowance = BaseSize * (MaxScale - 1.0) * 2.5;
        const double containerAndSafetyBuffer = 110;

        double rawWidth = (slotCount * baseSlotWidth) + expansionAllowance + containerAndSafetyBuffer;
        Rect workArea = SystemParameters.WorkArea;
        double maxScreenWidth = Math.Max(300, workArea.Width - 32);

        Width = Math.Clamp(rawWidth, 260, maxScreenWidth);
        PositionAtBottomCenter();
    }

    private ImageSource? GetCachedIcon(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            return null;

        if (_iconCache.TryGetValue(exePath, out ImageSource? cached))
            return cached;

        try
        {
            ImageSource? extracted = JumboIconExtractor.FromExecutable(exePath);
            _iconCache[exePath] = extracted;
            return extracted;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                   ArgumentException or ExternalException)
        {
            Trace.TraceWarning("Could not extract an icon from '{0}': {1}", exePath, ex.Message);
            _iconCache[exePath] = null;
            return null;
        }
    }

    private UIElement BuildIconContent(string name, string exePath)
    {
        ImageSource? iconSource = GetCachedIcon(exePath);
        if (iconSource is not null)
        {
            return new Image
            {
                Source = iconSource,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        return new Border
        {
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromRgb(59, 130, 246)),
            Child = new TextBlock
            {
                Text = name.Length > 0 ? name[0].ToString().ToUpperInvariant() : "?",
                Foreground = Brushes.White,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
    }

    private void RebuildDockSlots()
    {
        List<RunningAppInfo> runningApps = WindowTracker.GetRunningApps();
        var runningByExe = new Dictionary<string, RunningAppInfo>(StringComparer.OrdinalIgnoreCase);

        foreach (RunningAppInfo app in runningApps)
        {
            string key = NormalizePath(app.ExePath);
            if (!runningByExe.ContainsKey(key))
                runningByExe[key] = app;
        }

        var orderedSlots = new List<SlotInfo>();
        var usedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (PinnedAppItem pinned in _pinnedApps)
        {
            string executablePath = FirstNonEmpty(pinned.ExePath, GetPathLaunchTarget(pinned.LaunchTarget));
            string pathKey = string.IsNullOrWhiteSpace(executablePath)
                ? pinned.Name.Trim()
                : NormalizePath(executablePath);
            RunningAppInfo? matchedRun = null;
            if (!string.IsNullOrWhiteSpace(executablePath))
                runningByExe.TryGetValue(NormalizePath(executablePath), out matchedRun);

            if (usedPaths.Add(pathKey))
            {
                orderedSlots.Add(new SlotInfo(
                    pathKey,
                    pinned.Name,
                    pinned.ExePath,
                    pinned.LaunchTarget,
                    matchedRun?.Handle,
                    matchedRun is not null));
            }
        }

        foreach (RunningAppInfo app in runningApps)
        {
            string key = NormalizePath(app.ExePath);
            if (usedPaths.Add(key))
            {
                orderedSlots.Add(new SlotInfo(
                    key,
                    GetRunningDisplayName(app),
                    app.ExePath,
                    app.ExePath,
                    app.Handle,
                    true));
            }
        }

        bool sameSlots = _slots.Count == orderedSlots.Count &&
                         _slots.Select(slot => slot.KeyPath)
                             .SequenceEqual(orderedSlots.Select(item => item.KeyPath), StringComparer.OrdinalIgnoreCase);

        if (sameSlots)
        {
            for (int i = 0; i < _slots.Count; i++)
                UpdateSlot(_slots[i], orderedSlots[i]);
        }
        else
        {
            RecreateSlots(orderedSlots);
        }

        if (_lastWidthSlotCount != orderedSlots.Count)
        {
            _lastWidthSlotCount = orderedSlots.Count;
            UpdateWindowWidthAndCenter(orderedSlots.Count);
        }
    }

    private void RecreateSlots(IReadOnlyList<SlotInfo> orderedSlots)
    {
        var previousScales = _slots.ToDictionary(
            slot => slot.KeyPath,
            slot => (slot.CurrentScale, slot.TargetScale),
            StringComparer.OrdinalIgnoreCase);

        DockPanel.Children.Clear();
        _slots.Clear();

        foreach (SlotInfo item in orderedSlots)
        {
            var iconBox = new Border
            {
                Width = BaseSize,
                Height = BaseSize,
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Child = BuildIconContent(item.Name, item.ExePath)
            };

            var activeDot = new Ellipse
            {
                Width = 5,
                Height = 5,
                Margin = new Thickness(0, 4, 0, 0),
                Fill = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                Opacity = item.IsRunning ? 0.95 : 0.0,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            var slotStack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(6, 0, 6, 0),
                ToolTip = item.Name,
                Children = { iconBox, activeDot }
            };

            var slot = new DockSlot
            {
                KeyPath = item.KeyPath,
                Name = item.Name,
                ExePath = item.ExePath,
                LaunchTarget = item.LaunchTarget,
                IconBox = iconBox,
                ActiveDot = activeDot,
                SlotStack = slotStack,
                WindowHandle = item.Handle,
                IsRunning = item.IsRunning
            };

            if (previousScales.TryGetValue(item.KeyPath, out var previous))
            {
                slot.CurrentScale = previous.CurrentScale;
                slot.TargetScale = previous.TargetScale;
                double initialSize = BaseSize * slot.CurrentScale;
                iconBox.Width = initialSize;
                iconBox.Height = initialSize;
            }

            slotStack.MouseLeftButtonUp += (_, _) => OnSlotClicked(slot);
            _slots.Add(slot);
            DockPanel.Children.Add(slotStack);
        }
    }

    private void UpdateSlot(DockSlot slot, SlotInfo item)
    {
        if (!string.Equals(slot.ExePath, item.ExePath, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(slot.Name, item.Name, StringComparison.Ordinal))
        {
            slot.IconBox.Child = BuildIconContent(item.Name, item.ExePath);
        }

        slot.Name = item.Name;
        slot.ExePath = item.ExePath;
        slot.LaunchTarget = item.LaunchTarget;
        slot.WindowHandle = item.Handle;
        slot.IsRunning = item.IsRunning;
        slot.SlotStack.ToolTip = item.Name;
        slot.ActiveDot.Opacity = item.IsRunning ? 0.95 : 0.0;
    }

    private static string GetRunningDisplayName(RunningAppInfo app)
    {
        string processName = Path.GetFileNameWithoutExtension(app.ExePath);
        string? browserName = processName.ToLowerInvariant() switch
        {
            "msedge" => "Microsoft Edge",
            "chrome" => "Google Chrome",
            "firefox" => "Mozilla Firefox",
            "brave" => "Brave",
            "opera" => "Opera",
            "vivaldi" => "Vivaldi",
            _ => null
        };

        if (browserName is not null)
            return browserName;

        return string.IsNullOrWhiteSpace(app.Title)
            ? processName
            : app.Title;
    }

    private static string FirstNonEmpty(string first, string fallback)
    {
        return string.IsNullOrWhiteSpace(first) ? fallback : first;
    }

    private static string GetPathLaunchTarget(string launchTarget)
    {
        if (string.IsNullOrWhiteSpace(launchTarget))
            return string.Empty;

        return Path.IsPathRooted(launchTarget) ? launchTarget : string.Empty;
    }

    private static string NormalizePath(string path)
    {
        try
        {
            return Path.IsPathRooted(path) ? Path.GetFullPath(path) : path.Trim();
        }
        catch (ArgumentException)
        {
            return path.Trim();
        }
        catch (NotSupportedException)
        {
            return path.Trim();
        }
        catch (PathTooLongException)
        {
            return path.Trim();
        }
    }

    private void OnSlotClicked(DockSlot slot)
    {
        if (slot.WindowHandle is IntPtr handle && handle != IntPtr.Zero)
        {
            WindowController.ToggleWindow(handle);
            return;
        }

        LaunchTarget(slot);
    }

    private static bool IsAppUserModelId(string target)
    {
        return target.Contains('!') &&
               !target.Contains(Path.DirectorySeparatorChar) &&
               !target.Contains(Path.AltDirectorySeparatorChar);
    }

    private void LaunchTarget(DockSlot slot)
    {
        string target = Environment.ExpandEnvironmentVariables(slot.LaunchTarget.Trim());
        if (target.Length == 0)
        {
            ShowLaunchError(slot.Name, "Target aplikasi tidak ditentukan.");
            return;
        }

        try
        {
            string explicitAumidPrefix = "aumid:";
            if (target.StartsWith(explicitAumidPrefix, StringComparison.OrdinalIgnoreCase))
            {
                LaunchAppUserModelId(target[explicitAumidPrefix.Length..].Trim());
                return;
            }

            if (target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                StartExplorerShellTarget(target);
                return;
            }

            if (IsAppUserModelId(target))
            {
                LaunchAppUserModelId(target);
                return;
            }

            bool isPath = Path.IsPathRooted(target);
            if (isPath && !File.Exists(target) && !Directory.Exists(target))
            {
                ShowLaunchError(slot.Name, $"Jalur tidak ditemukan:\n{target}");
                return;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = target,
                UseShellExecute = true
            });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or
                                   ArgumentException or NotSupportedException or IOException)
        {
            ShowLaunchError(slot.Name, ex.Message);
        }
    }

    private void LaunchAppUserModelId(string appUserModelId)
    {
        if (string.IsNullOrWhiteSpace(appUserModelId))
            throw new ArgumentException("AppUserModelId tidak boleh kosong.", nameof(appUserModelId));

        StartExplorerShellTarget($@"shell:AppsFolder\{appUserModelId}");
    }

    private static void StartExplorerShellTarget(string shellTarget)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "explorer.exe",
            UseShellExecute = true
        };
        startInfo.ArgumentList.Add(shellTarget);
        Process.Start(startInfo);
    }

    private static void ShowLaunchError(string appName, string message)
    {
        MessageBox.Show(
            $"Gagal membuka {appName}:\n{message}",
            "BawahSaja",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    private void OnEditPinnedJsonClick(object sender, RoutedEventArgs e)
    {
        string configPath = PinnedAppsConfig.GetConfigFilePath();
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "notepad.exe",
                UseShellExecute = true
            };
            startInfo.ArgumentList.Add(configPath);
            Process.Start(startInfo);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or
                                   ArgumentException or NotSupportedException)
        {
            ShowLaunchError("editor konfigurasi", ex.Message);
        }
    }

    private void OnRefreshMenuClick(object sender, RoutedEventArgs e)
    {
        if (!ReloadConfiguration(showErrors: true))
            RebuildDockSlots();
    }

    private void OnAutoHideMenuClick(object sender, RoutedEventArgs e)
    {
        bool previousValue = _autoHideEnabled;
        _autoHideEnabled = AutoHideMenuItem.IsChecked;

        try
        {
            PinnedAppsConfig.Save(new PinnedAppsSettings
            {
                Apps = _pinnedApps,
                AutoHide = _autoHideEnabled
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                   JsonException or ArgumentException)
        {
            _autoHideEnabled = previousValue;
            AutoHideMenuItem.IsChecked = previousValue;
            MessageBox.Show(
                $"Tidak dapat menyimpan pengaturan:\n{ex.Message}",
                "BawahSaja",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void OnExitMenuClick(object sender, RoutedEventArgs e)
    {
        Application.Current.Shutdown();
    }

    private void OnDockMouseMove(object sender, MouseEventArgs e)
    {
        _pointerXInDock = e.GetPosition(DockPanel).X;
    }

    private void OnDockMouseLeave(object sender, MouseEventArgs e)
    {
        _pointerXInDock = null;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        UpdateAutoHidePosition();

        _pointerXInDock = DockSurface.IsMouseOver
            ? Mouse.GetPosition(DockPanel).X
            : null;

        foreach (DockSlot slot in _slots)
        {
            double targetScale = 1.0;

            if (_pointerXInDock.HasValue)
            {
                Point iconPos = slot.IconBox.TransformToAncestor(DockPanel).Transform(new Point(0, 0));
                double centerX = iconPos.X + (slot.IconBox.ActualWidth / 2);
                double distance = Math.Abs(_pointerXInDock.Value - centerX);

                if (distance < InfluenceRadius)
                {
                    double factor = Math.Cos((distance / InfluenceRadius) * (Math.PI / 2));
                    targetScale = 1.0 + (MaxScale - 1.0) * factor;
                }
            }

            slot.TargetScale = targetScale;
            double diff = slot.TargetScale - slot.CurrentScale;
            if (Math.Abs(diff) > 0.001)
            {
                slot.CurrentScale += diff * Smoothing;
                double newSize = BaseSize * slot.CurrentScale;
                slot.IconBox.Width = newSize;
                slot.IconBox.Height = newSize;
            }
            else if (slot.CurrentScale != slot.TargetScale)
            {
                slot.CurrentScale = slot.TargetScale;
                double newSize = BaseSize * slot.CurrentScale;
                slot.IconBox.Width = newSize;
                slot.IconBox.Height = newSize;
            }
        }
    }

    private void UpdateAutoHidePosition()
    {
        Rect workArea = SystemParameters.WorkArea;
        double visibleTop = workArea.Bottom - Height - 8;
        if (!_autoHideEnabled)
        {
            SetDockMouseInputTransparent(false);
            MoveTopTowards(visibleTop);
            return;
        }

        bool contextMenuOpen = DockSurface.ContextMenu?.IsOpen == true;
        bool pointerOverDock = DockSurface.IsMouseOver;
        bool pointerNearBottom = false;
        if (WindowInteropHelperEx.TryGetCursorPositionInScreenDips(this, out Point cursor))
        {
            pointerNearBottom =
                cursor.X >= workArea.Left &&
                cursor.X <= workArea.Right &&
                cursor.Y >= workArea.Bottom - BottomRevealDistance &&
                cursor.Y <= workArea.Bottom + 8;
        }

        bool shouldShow = contextMenuOpen || pointerOverDock || pointerNearBottom;
        double hiddenTop = visibleTop + Math.Max(0, Height - HiddenDockVisibleHeight);
        double targetTop = shouldShow ? visibleTop : hiddenTop;

        if (shouldShow)
            SetDockMouseInputTransparent(false);

        MoveTopTowards(targetTop);
        if (!shouldShow && Math.Abs(Top - hiddenTop) < 1)
            SetDockMouseInputTransparent(true);
    }

    private void SetDockMouseInputTransparent(bool transparent)
    {
        if (_mouseInputTransparent == transparent)
            return;

        WindowInteropHelperEx.SetMouseInputTransparent(this, transparent);
        _mouseInputTransparent = transparent;
    }

    private void MoveTopTowards(double targetTop)
    {
        double difference = targetTop - Top;
        if (Math.Abs(difference) < 0.75)
            Top = targetTop;
        else
            Top += difference * AutoHideSmoothing;
    }
}
