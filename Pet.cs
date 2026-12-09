using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class Pet
{
    private static readonly string[] Labels = { "低", "中", "高", "极高", "Ultra" };
    private static readonly string[] Files = { "03-low.png", "02-medium.png", "01-high.png", "04-extra-high.png", "05-ultra.png" };
    private const string FastFile = "06-fast.png";
    private const string SiuPicture = "07-siu.png";
    private const string DragPicture = "08-drag.png";
    private const string DictationClip = "09-dictation.mp4";
    private const int WmMoving = 0x0216;
    private const string SiuSound = "siu.m4a";
    private static readonly TimeSpan FastDuration = TimeSpan.FromSeconds(2);
    private static readonly string Folder = AppDomain.CurrentDomain.BaseDirectory;
    private static readonly Regex Context = new Regex(
        @"reasoning|effort|thinking|power|思考|推理|强度", RegexOptions.IgnoreCase);
    private static readonly Regex Model = new Regex(@"^GPT[-‑– ]?\d", RegexOptions.IgnoreCase);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect bounds);
    [DllImport("user32.dll")] private static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [STAThread]
    public static void Main(string[] args)
    {
        if (Array.IndexOf(args, "--self-test") >= 0)
        {
            for (int i = 0; i < Files.Length; i++) {
                Load(Files[i]);
                if (ParseLevel(Labels[i]) != i || RangeLevel(i, 0, 4) != i)
                    throw new InvalidOperationException("Invalid level mapping");
            }
            if (ParseLevel("Extra High") != 3 || RangeLevel(5, 1, 5) != 4 ||
                RangeLevel(1, 0, 3) != -1 || ParseLevel("Ultra settings") != -1)
                throw new InvalidOperationException("Invalid detection rules");
            if (ParseDictationButton("听写") != false || ParseDictationButton("停止听写") != true ||
                ParseDictationButton("Stop dictation") != true || ParseDictationButton("停止") != null)
                throw new InvalidOperationException("Invalid dictation detection rules");
            Load(FastFile);
            Load(SiuPicture);
            Load(DragPicture);
            if (!File.Exists(Path.Combine(Folder, SiuSound)))
                throw new FileNotFoundException(SiuSound);
            if (!File.Exists(Path.Combine(Folder, DictationClip)))
                throw new FileNotFoundException(DictationClip);
            var fast = new FastTransition();
            if (fast.Observe(true) || fast.Observe(false) || fast.Observe(null) ||
                !fast.Observe(true) || fast.Observe(true) || fast.Observe(false) ||
                !fast.Observe(true))
                throw new InvalidOperationException("Invalid fast-mode transitions");
            if (args.Length > 1) File.WriteAllText(args[1], "PASS: eight PNGs, SIU audio, dictation clip, level mappings and fast-mode edges");
            return;
        }

        if (args.Length == 2 && args[0] == "--test-open") {
            File.WriteAllText(args[1], OpenCodex());
            return;
        }

        using (var singleton = new Mutex(false, @"Local\RonaldoCodexCompanion"))
        {
            if (!singleton.WaitOne(0)) return;
            bool testSiu = args.Length == 2 && args[0] == "--test-siu";
            bool testDictation = args.Length == 2 && args[0] == "--test-dictation";
            try { Run(args.Length == 2 && (args[0] == "--trace" || testSiu || testDictation) ? args[1] : null, testSiu, testDictation); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "C 罗桌宠"); }
            finally { singleton.ReleaseMutex(); }
        }
    }

    private static string OpenCodex()
    {
        int session;
        using (var current = Process.GetCurrentProcess()) session = current.SessionId;
        foreach (string name in new[] { "ChatGPT", "Codex" }) {
            IntPtr target = IntPtr.Zero;
            foreach (var process in Process.GetProcessesByName(name)) {
                using (process) {
                    try {
                        if (target == IntPtr.Zero && process.SessionId == session)
                            target = process.MainWindowHandle;
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
            if (target == IntPtr.Zero) continue;
            if (IsIconic(target)) ShowWindowAsync(target, 9); // SW_RESTORE
            if (SetForegroundWindow(target) || GetForegroundWindow() == target) return "focused";
        }

        // Windows app registration for the installed ChatGPT desktop app.
        const string app = @"shell:AppsFolder\OpenAI.Codex_2p2nqsd0c76g0!App";
        using (Process.Start(new ProcessStartInfo("explorer.exe", app) { UseShellExecute = true })) { }
        return "launch requested";
    }

    private static BitmapSource Load(string name)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri(Path.Combine(Folder, name));
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static void Run(string tracePath, bool testSiu, bool testDictation)
    {
        var pictures = Array.ConvertAll(Files, Load);
        var fastPicture = Load(FastFile);
        var siuPicture = Load(SiuPicture);
        var dragPicture = Load(DragPicture);
        var siuAudio = new Uri(Path.Combine(Folder, SiuSound));
        var app = new Application();
        var workArea = SystemParameters.WorkArea;
        var window = new Window {
            Title = "C 罗 · Codex 桌宠", Width = 178, Height = 220,
            Left = workArea.Right - 205, Top = workArea.Bottom - 244,
            ResizeMode = ResizeMode.NoResize, WindowStyle = WindowStyle.None,
            Background = Brushes.Transparent, AllowsTransparency = true,
            ShowInTaskbar = false, ShowActivated = false, Topmost = true,
        };
        var sprite = new Image {
            Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Bottom,
            RenderTransformOrigin = new Point(.5, .5)
        };
        RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.HighQuality);
        var outgoing = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false };
        var artwork = new Grid();
        artwork.Children.Add(sprite);
        artwork.Children.Add(outgoing);
        window.Content = artwork;

        int level = -1;
        bool automatic = true;
        bool connected = false;
        bool siuPlaying = false;
        bool siuLoading = false;
        bool dragging = false;
        bool facingLeft = false;
        int? dragLeft = null;
        var mirror = new ScaleTransform(-1, 1);
        mirror.Freeze();
        var player = new MediaPlayer();
        var siuClock = new Stopwatch();
        var dictationPlayer = new MediaPlayer { IsMuted = true, Volume = 0 };
        var dictationUri = new Uri(Path.Combine(Folder, DictationClip));
        bool dictating = false;
        bool dictationOpening = false;
        DrawingImage dictationImage = null;
        var fastTimer = new DispatcherTimer { Interval = FastDuration };
        var fastTransition = new FastTransition();
        Action<int> show = index => {
            level = index;
            // Before the first observation, show the low portrait as an idle placeholder.
            bool showDictation = dictating && dictationImage != null && !dragging;
            ImageSource portrait = showDictation ? (ImageSource)dictationImage :
                dragging ? dragPicture : siuPlaying ? siuPicture :
                fastTimer.IsEnabled ? fastPicture : pictures[index < 0 ? 0 : index];
            var orientation = dragging && facingLeft ? mirror : Transform.Identity;
            if (sprite.Source != portrait || sprite.RenderTransform != orientation) {
                if (!showDictation && sprite.Source != dictationImage && SystemParameters.ClientAreaAnimation)
                    Crossfade(artwork, sprite, outgoing, portrait, orientation);
                else {
                    ResetFade(sprite, outgoing);
                    sprite.Source = portrait;
                    sprite.RenderTransform = orientation;
                }
            }
            sprite.ToolTip = automatic
                ? (connected ? "Codex · " + Labels[index] : "等待检测 Codex 思考强度")
                : "手动预览 · " + Labels[index];
            if (fastTimer.IsEnabled) sprite.ToolTip = "Codex · 1.5 倍速";
            if (siuPlaying) sprite.ToolTip = "SIU!";
            if (showDictation) sprite.ToolTip = "Codex · 听写中";
            if (dragging) sprite.ToolTip = null;
            artwork.Opacity = automatic && !connected && !fastTimer.IsEnabled &&
                !siuPlaying && !dragging && !showDictation ? .72 : 1;
        };
        var windowHandle = new WindowInteropHelper(window);
        window.SourceInitialized += (s,e) => {
            var source = HwndSource.FromHwnd(windowHandle.Handle);
            source.AddHook(delegate(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled) {
                if (dragging && message == WmMoving && lParam != IntPtr.Zero) {
                    int left = Marshal.ReadInt32(lParam);
                    if (!dragLeft.HasValue || Math.Abs(left - dragLeft.Value) >= 2) {
                        bool turnLeft = dragLeft.HasValue ? left < dragLeft.Value : facingLeft;
                        dragLeft = left;
                        if (turnLeft != facingLeft) {
                            facingLeft = turnLeft;
                            show(level);
                            if (tracePath != null)
                                File.AppendAllText(tracePath, (facingLeft ? "drag:left" : "drag:right") + Environment.NewLine);
                        }
                    }
                }
                return IntPtr.Zero;
            });
        };

        Action<bool> setDictation = active => {
            if (dictating == active) return;
            dictating = active;
            if (active) {
                if (siuPlaying || siuLoading) {
                    siuClock.Stop();
                    siuPlaying = siuLoading = false;
                    player.Close();
                }
                if (dictationImage != null) {
                    dictationPlayer.Position = TimeSpan.Zero;
                    dictationPlayer.Play();
                }
                else if (!dictationOpening) {
                    dictationOpening = true;
                    dictationPlayer.Open(dictationUri);
                }
            }
            else if (dictationImage != null) {
                dictationPlayer.Pause();
                dictationPlayer.Position = TimeSpan.Zero;
            }
            show(level);
            if (tracePath != null)
                File.AppendAllText(tracePath, (active ? "dictation:on" :
                    "dictation:off restored=" + (sprite.Source != dictationImage)) + Environment.NewLine);
        };
        dictationPlayer.MediaOpened += (s,e) => {
            dictationOpening = false;
            if (dictationPlayer.NaturalVideoWidth <= 0 || dictationPlayer.NaturalVideoHeight <= 0) return;
            dictationImage = new DrawingImage(new VideoDrawing {
                Player = dictationPlayer,
                Rect = new Rect(0, 0, dictationPlayer.NaturalVideoWidth, dictationPlayer.NaturalVideoHeight)
            });
            if (!dictating) return;
            show(level);
            dictationPlayer.Play();
            if (tracePath != null)
                File.AppendAllText(tracePath, "dictation:video muted=" + dictationPlayer.IsMuted + Environment.NewLine);
        };
        dictationPlayer.MediaEnded += (s,e) => {
            if (!dictating) return;
            dictationPlayer.Position = TimeSpan.Zero;
            dictationPlayer.Play();
            if (tracePath != null)
                File.AppendAllText(tracePath, "dictation:loop" + Environment.NewLine);
        };
        dictationPlayer.MediaFailed += (s,e) => {
            dictationOpening = false;
            dictationImage = null;
            dictationPlayer.Close();
            show(level);
            if (tracePath != null)
                File.AppendAllText(tracePath, "dictation:error " + e.ErrorException.Message + Environment.NewLine);
        };
        if (testDictation) window.ContentRendered += (s,e) => {
            setDictation(true);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
            timer.Tick += (sender,args) => { timer.Stop(); setDictation(false); };
            timer.Start();
        };

        Action traceFastEnd = () => {
            if (tracePath != null)
                File.AppendAllText(tracePath, DateTime.UtcNow.ToString("O") + " fast:end " + level + Environment.NewLine);
        };
        fastTimer.Tick += (s,e) => {
            fastTimer.Stop();
            show(level);
            traceFastEnd();
        };
        Action startSiu = () => {
            if (dictating || siuPlaying || siuLoading) return;
            siuLoading = true;
            player.Open(siuAudio);
        };
        player.MediaOpened += (s,e) => {
            if (!siuLoading) return;
            siuLoading = false;
            siuPlaying = true;
            show(level);
            siuClock.Restart();
            player.Play();
            if (tracePath != null)
                File.AppendAllText(tracePath, "siu:start " +
                    (player.NaturalDuration.HasTimeSpan ? player.NaturalDuration.TimeSpan.TotalSeconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) : "unknown") +
                    Environment.NewLine);
        };
        player.MediaEnded += (s,e) => {
            siuClock.Stop();
            siuPlaying = false;
            player.Close();
            show(level);
            if (tracePath != null)
                File.AppendAllText(tracePath, "siu:end " +
                    siuClock.Elapsed.TotalSeconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) +
                    " restored=" + (sprite.Source != siuPicture) + Environment.NewLine);
        };
        player.MediaFailed += (s,e) => {
            siuLoading = siuPlaying = false;
            player.Close();
            show(level);
            if (tracePath != null)
                File.AppendAllText(tracePath, "siu:error " + e.ErrorException.Message + Environment.NewLine);
        };
        if (testSiu) window.ContentRendered += (s,e) => startSiu();
        var menu = new ContextMenu();
        var status = new MenuItem { IsEnabled = false };
        menu.Items.Add(status);
        var auto = new MenuItem { Header = "跟随 Codex", IsCheckable = true };
        auto.Click += (s,e) => {
            fastTimer.Stop();
            fastTransition.Reset();
            automatic = !automatic;
            if (!automatic) setDictation(false);
            connected = false;
            if (automatic) show(-1);
            else show(level < 0 ? 0 : level);
        };
        menu.Items.Add(auto);
        menu.Items.Add(new Separator());
        for (int i = 0; i < Labels.Length; i++) {
            int index = i;
            var item = new MenuItem { Header = "预览 " + Labels[i] };
            item.Click += (s,e) => {
                fastTimer.Stop();
                automatic = false;
                setDictation(false);
                show(index);
            };
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var quit = new MenuItem { Header = "退出桌宠" };
        quit.Click += (s,e) => window.Close();
        menu.Items.Add(quit);
        sprite.ContextMenu = menu;
        menu.Opened += (s,e) => {
            auto.IsChecked = automatic;
            status.Header = automatic
                ? (connected ? "最近检测到 · " + Labels[level] : "等待检测思考强度")
                : "手动预览 · " + Labels[level];
        };
        var singleClick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(GetDoubleClickTime()) };
        singleClick.Tick += (s,e) => {
            singleClick.Stop();
            startSiu();
        };
        Point? press = null;
        bool secondClick = false;
        sprite.MouseLeftButtonDown += (s,e) => {
            secondClick = e.ClickCount == 2 && singleClick.IsEnabled;
            if (secondClick) singleClick.Stop();
            press = e.GetPosition(window);
            if (!sprite.CaptureMouse()) {
                press = null;
                secondClick = false;
            }
            e.Handled = true;
        };
        sprite.MouseMove += (s,e) => {
            if (!press.HasValue || e.LeftButton != MouseButtonState.Pressed) return;
            Vector move = e.GetPosition(window) - press.Value;
            if (Math.Abs(move.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(move.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            press = null;
            secondClick = false;
            sprite.ReleaseMouseCapture();
            NativeRect bounds;
            dragLeft = GetWindowRect(windowHandle.Handle, out bounds) ? (int?)bounds.Left : null;
            if (Math.Abs(move.X) >= 2) facingLeft = move.X < 0;
            dragging = true;
            show(level);
            if (tracePath != null)
                File.AppendAllText(tracePath, (facingLeft ? "drag:start left" : "drag:start right") + Environment.NewLine);
            try { window.DragMove(); }
            finally {
                dragging = false;
                show(level);
                if (tracePath != null)
                    File.AppendAllText(tracePath, "drag:end " + (sprite.Source != dragPicture) + Environment.NewLine);
            }
        };
        sprite.LostMouseCapture += (s,e) => { press = null; secondClick = false; };
        sprite.MouseLeftButtonUp += (s,e) => {
            if (!press.HasValue) return;
            bool openCodex = secondClick;
            press = null;
            secondClick = false;
            sprite.ReleaseMouseCapture();
            if (openCodex) {
                try { OpenCodex(); }
                catch (System.ComponentModel.Win32Exception ex) { MessageBox.Show(ex.Message, "打开 Codex"); }
            }
            else if (!singleClick.IsEnabled) singleClick.Start();
            e.Handled = true;
        };

        var cancel = new CancellationTokenSource();
        window.Closed += (s,e) => {
            singleClick.Stop();
            fastTimer.Stop();
            player.Close();
            dictationPlayer.Close();
            cancel.Cancel();
        };
        var watcher = new Thread(() => {
            IntPtr listeningWindow = IntPtr.Zero;
            while (!cancel.IsCancellationRequested) {
                var observed = ReadCodex(ref listeningWindow);
                if ((observed.Level >= 0 || observed.Fast.HasValue || observed.Dictating.HasValue) &&
                    !cancel.IsCancellationRequested)
                    window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => {
                        if (!automatic) return;
                        if (!testDictation && observed.Dictating.HasValue)
                            setDictation(observed.Dictating.Value);
                        bool changed = observed.Level >= 0 && (!connected || observed.Level != level);
                        if (changed) connected = true;
                        bool celebrate = fastTransition.Observe(observed.Fast);
                        if (celebrate) {
                            fastTimer.Stop();
                            fastTimer.Start();
                        }
                        if (changed || celebrate)
                            show(changed ? observed.Level : level);
                        if (tracePath != null && celebrate)
                            File.AppendAllText(tracePath, DateTime.UtcNow.ToString("O") + " fast:start " + level + Environment.NewLine);
                        if (tracePath != null && changed)
                            File.AppendAllText(tracePath, Labels[level] + Environment.NewLine);
                    }));
                cancel.Token.WaitHandle.WaitOne(observed.SliderOpen ? 75 : 180);
            }
        }) { IsBackground = true, Name = "Codex accessibility reader" };
        show(-1);
        watcher.Start();
        app.Run(window);
    }

    private static void Crossfade(Grid artwork, Image sprite, Image outgoing, ImageSource portrait, Transform orientation)
    {
        if (sprite.Source == null || artwork.ActualWidth < 1 || artwork.ActualHeight < 1) {
            ResetFade(sprite, outgoing);
            sprite.Source = portrait;
            sprite.RenderTransform = orientation;
            return;
        }

        // Capture the composited frame so a fast second change continues the current fade.
        var dpi = VisualTreeHelper.GetDpi(artwork);
        double width = artwork.ActualWidth;
        double height = artwork.ActualHeight;
        var previous = new RenderTargetBitmap(
            (int)Math.Ceiling(width * dpi.DpiScaleX), (int)Math.Ceiling(height * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        previous.Render(artwork);
        previous.Freeze();

        ResetFade(sprite, outgoing);
        outgoing.Source = previous;
        sprite.Source = portrait;
        sprite.RenderTransform = orientation;
        var duration = new Duration(TimeSpan.FromMilliseconds(160));
        var easing = new SineEase { EasingMode = EasingMode.EaseInOut };
        var fadeOut = new DoubleAnimation(1, 0, duration) { EasingFunction = easing };
        var fadeIn = new DoubleAnimation(0, 1, duration) { EasingFunction = easing };
        fadeOut.Completed += (s,e) => {
            if (ReferenceEquals(outgoing.Source, previous)) ResetFade(sprite, outgoing);
        };
        outgoing.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        sprite.BeginAnimation(UIElement.OpacityProperty, fadeIn);
    }

    private static void ResetFade(Image sprite, Image outgoing)
    {
        outgoing.Source = null;
        outgoing.BeginAnimation(UIElement.OpacityProperty, null);
        sprite.BeginAnimation(UIElement.OpacityProperty, null);
    }

    private struct Observation
    {
        public int Level;
        public bool? Fast;
        public bool? Dictating;
        public bool SliderOpen;
        public Observation(int level, bool? fast, bool sliderOpen = false, bool? dictating = null)
        {
            Level = level;
            Fast = fast;
            SliderOpen = sliderOpen;
            Dictating = dictating;
        }
    }

    private sealed class FastTransition
    {
        private bool? previous;
        public void Reset() { previous = null; }
        public bool Observe(bool? current)
        {
            if (!current.HasValue) return false;
            bool enabled = previous == false && current == true;
            previous = current;
            return enabled;
        }
    }

    private static Observation ReadCodex(ref IntPtr listeningWindow)
    {
        IntPtr foreground = GetForegroundWindow();
        if (listeningWindow != IntPtr.Zero && !IsWindow(listeningWindow)) {
            listeningWindow = IntPtr.Zero;
            var current = ReadCodexWindow(foreground);
            if (current.Dictating == true) listeningWindow = foreground;
            else current.Dictating = false;
            return current;
        }
        // Pin the recording window so a focus change does not end its animation.
        IntPtr handle = listeningWindow != IntPtr.Zero ? listeningWindow : foreground;
        var observation = ReadCodexWindow(handle);
        if (observation.Dictating == true) listeningWindow = handle;
        else if (observation.Dictating == false) listeningWindow = IntPtr.Zero;
        return observation;
    }

    private static Observation ReadCodexWindow(IntPtr handle)
    {
        uint processId;
        if (handle == IntPtr.Zero || GetWindowThreadProcessId(handle, out processId) == 0) return new Observation(-1, null);
        try {
            using (var process = Process.GetProcessById((int)processId)) {
                if (!process.ProcessName.Equals("ChatGPT", StringComparison.OrdinalIgnoreCase) &&
                    !process.ProcessName.Equals("Codex", StringComparison.OrdinalIgnoreCase)) return new Observation(-1, null);
            }
            var root = AutomationElement.FromHandle(handle);
            if (root == null) return new Observation(-1, null);
            return ReadControls(root);
        } catch (ElementNotAvailableException) { return new Observation(-1, null); }
        catch (InvalidOperationException) { return new Observation(-1, null); }
        catch (ArgumentException) { return new Observation(-1, null); }
        catch (COMException) { return new Observation(-1, null); }
    }

    private static Observation ReadControls(AutomationElement root)
    {
        int level = -1;
        var sliders = root.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Slider));
        foreach (AutomationElement slider in sliders) {
            if (slider.Current.IsOffscreen || !IsEffortControl(slider)) continue;
            int index = ReadSlider(slider);
            if (index >= 0) { level = index; break; }
        }

        var buttons = root.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
        bool sliderOpen = level >= 0;
        bool? fast = ReadFastMode(root);
        bool? dictating = null;
        foreach (AutomationElement button in buttons) {
            var data = button.Current;
            if (data.IsOffscreen) continue;
            bool? state = ParseDictationButton(data.Name);
            if (state == true || (state == false && !dictating.HasValue))
                dictating = state;
            if (level >= 0 || !Model.IsMatch(data.Name ?? "") ||
                !(data.ClassName ?? "").Contains("h-token-button-composer")) continue;
            string text = Regex.Replace(data.Name, @"^GPT[-‑– ]?\S+(?:\s+(?:Sol|Terra|Luna|Astra))?\s*", "",
                RegexOptions.IgnoreCase);
            int index = ParseLevel(text);
            if (index >= 0) level = index;
        }
        return new Observation(level, fast, sliderOpen, dictating);
    }

    private static bool? ParseDictationButton(string label)
    {
        switch ((label ?? "").Trim().ToLowerInvariant()) {
            case "dictation": case "start dictation": case "dictate":
            case "听写": case "開始聽寫": case "开始听写": case "聽寫":
            case "cancel transcription": case "取消转录": case "取消轉錄":
                return false;
            case "stop dictation": case "cancel dictation": case "finish dictation and send":
            case "end dictation": case "finish dictation":
            case "停止听写": case "取消听写": case "结束听写": case "完成听写并发送":
            case "停止聽寫": case "取消聽寫": case "結束聽寫": case "完成聽寫並傳送":
                return true;
            default:
                return null;
        }
    }

    private static bool? ReadFastMode(AutomationElement root)
    {
        var checkboxes = root.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox));
        foreach (AutomationElement checkbox in checkboxes) {
            var data = checkbox.Current;
            if (data.IsOffscreen || !(data.ClassName ?? "").Contains("FastModeToggle-")) continue;
            object pattern;
            if (!checkbox.TryGetCurrentPattern(TogglePattern.Pattern, out pattern)) continue;
            var state = ((TogglePattern)pattern).Current.ToggleState;
            if (state == ToggleState.On) return true;
            if (state == ToggleState.Off) return false;
        }
        return null;
    }

    private static bool IsEffortControl(AutomationElement slider)
    {
        var current = slider.Current;
        if (Context.IsMatch(current.Name ?? "") || Context.IsMatch(current.HelpText ?? "") ||
            Context.IsMatch(current.AutomationId ?? "") || ParseLevel(current.Name) >= 0) return true;
        var walker = TreeWalker.ControlViewWalker;
        var node = walker.GetParent(slider);
        for (int depth = 0; node != null && depth < 3; depth++, node = walker.GetParent(node)) {
            if (node.Current.ControlType == ControlType.Document || node.Current.ControlType == ControlType.Window)
                break;
            if (Context.IsMatch(node.Current.Name ?? "") ||
                (node.Current.ClassName ?? "").Contains("ModelPickerDropdownContent-")) return true;
            var texts = node.FindAll(TreeScope.Children,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
            foreach (AutomationElement text in texts) {
                var name = text.Current.Name ?? "";
                if (name.Length <= 30 && (ParseLevel(name) >= 0 || Context.IsMatch(name))) return true;
            }
        }
        return (current.ClassName ?? "").Contains("ThumbInput-") &&
            (current.ClassName ?? "").Contains("ThumbScale-");
    }

    private static int ReadSlider(AutomationElement slider)
    {
        object pattern;
        if (slider.TryGetCurrentPattern(ValuePattern.Pattern, out pattern)) {
            int named = ParseLevel(((ValuePattern)pattern).Current.Value);
            if (named >= 0) return named;
        }
        int label = ParseLevel(slider.Current.Name);
        if (label >= 0) return label;
        if (!slider.TryGetCurrentPattern(RangeValuePattern.Pattern, out pattern)) return -1;
        var range = ((RangeValuePattern)pattern).Current;
        return RangeLevel(range.Value, range.Minimum, range.Maximum);
    }

    private static int RangeLevel(double value, double minimum, double maximum)
    {
        if (Math.Abs(maximum - minimum - 4) > 0.001 || value < minimum || value > maximum) return -1;
        double offset = value - minimum;
        int step = (int)Math.Round(offset);
        return Math.Abs(step - offset) < 0.001 ? step : -1;
    }

    private static int ParseLevel(string label)
    {
        switch ((label ?? "").Trim().ToLowerInvariant()) {
            case "low": case "低": case "轻度": case "低度": return 0;
            case "medium": case "中": case "中等": case "中度": return 1;
            case "high": case "高": case "高度": return 2;
            case "xhigh": case "extra high": case "extra-high": case "very high": case "极高": case "超高": return 3;
            case "ultra": case "极致": return 4;
            default: return -1;
        }
    }
}








