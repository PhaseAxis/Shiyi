using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Media.Animation;
using System.Windows.Threading;

public sealed class GentleSpring : EasingFunctionBase {
    protected override double EaseInCore(double t) { return (1 - Math.Exp(-7 * t) * (Math.Cos(9 * t) + (7.0 / 9) * Math.Sin(9 * t))) / (1 - Math.Exp(-7) * (Math.Cos(9) + (7.0 / 9) * Math.Sin(9))); }
    protected override Freezable CreateInstanceCore() { return new GentleSpring(); }
}

public static class Brand {
    public static FrameworkElement Visual(double size) {
        var canvas = new Canvas { Width = 40, Height = 40 };
        canvas.Children.Add(new Rectangle { Width = 40, Height = 40, RadiusX = 12, RadiusY = 12, Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#141210")) });
        canvas.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M10,18 L10,11 L18,11 M30,22 L30,29 L22,29 M17,17 L28,17 M12,23 L23,23"), Stroke = (System.Windows.Media.Brush)new BrushConverter().ConvertFromString("#F7F5F1"), StrokeThickness = 2.7, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round });
        // Same fixed brand accent as ShengJian (#FF3B30).
        var dot = new Ellipse { Width = 20.0 / 3, Height = 20.0 / 3, Fill = new SolidColorBrush(Color.FromRgb(255, 59, 48)) };
        Canvas.SetLeft(dot, 245.0 / 9);
        Canvas.SetTop(dot, 55.0 / 9);
        canvas.Children.Add(dot);
        return new Viewbox { Width = size, Height = size, Child = canvas };
    }
    public static void BuildIcon(string folder) {
        Directory.CreateDirectory(folder);
        int[] sizes = { 16, 32, 48, 256 }; var buffers = new System.Collections.Generic.List<byte[]>();
        foreach (int size in sizes) {
            var visual = Visual(size); visual.Measure(new Size(size, size)); visual.Arrange(new Rect(0, 0, size, size)); visual.UpdateLayout();
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var memory = new MemoryStream()) { encoder.Save(memory); buffers.Add(memory.ToArray()); }
        }
        File.WriteAllBytes(System.IO.Path.Combine(folder, "icon.png"), buffers[3]);
        using (var writer = new BinaryWriter(File.Create(System.IO.Path.Combine(folder, "icon.ico")))) {
            writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)sizes.Length); int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++) { writer.Write((byte)(sizes[i] == 256 ? 0 : sizes[i])); writer.Write((byte)(sizes[i] == 256 ? 0 : sizes[i])); writer.Write((byte)0); writer.Write((byte)0); writer.Write((ushort)1); writer.Write((ushort)32); writer.Write(buffers[i].Length); writer.Write(offset); offset += buffers[i].Length; }
            foreach (var bytes in buffers) writer.Write(bytes);
        }
    }
}
public class FloatingShell : IDisposable {
    public Window Window;
    public Grid Surface;
    readonly ModernUi ui;
    readonly Grid expanded;
    readonly Border chip;
    readonly Border glass;
    readonly ScaleTransform panelScale = new ScaleTransform(1, 1);
    readonly TranslateTransform panelOffset = new TranslateTransform();
    readonly ScaleTransform chipScale = new ScaleTransform(1, 1);
    readonly DispatcherTimer autoClose = new DispatcherTimer();
    readonly DispatcherTimer snap = new DispatcherTimer();
    Button pinButton;
    bool pinned;
    int transition;
    bool Motion { get { return SystemParameters.ClientAreaAnimation && !MainForm.TestMode; } }
    public bool IsCollapsed { get { return collapsed; } }
    public bool IsPinned { get { return pinned; } }
    bool closing, collapsed = true;
    Point dock = new Point(Double.NaN, Double.NaN);
    public class Layout { public double x, y, width, height; public bool moved; }
    public class Positions { public Layout reading = new Layout(), library = new Layout(); public bool pinned; public double? dockX, dockY; }
    Positions positions = new Positions();
    Layout active;
    readonly Grid edges = new Grid();
    void SaveLayout() {
        if (active != null && !collapsed && Window.WindowState == WindowState.Normal) {
            active.x = Window.Left; active.y = Window.Top; active.width = Window.Width; active.height = Window.Height;
        }
        positions.pinned = pinned;
        if (!Double.IsNaN(dock.X)) { positions.dockX = dock.X; positions.dockY = dock.Y; }
        try { Store.Write("layout.bin", positions); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    void AddEdge(int x, int y, Cursor cursor) {
        var thumb = new System.Windows.Controls.Primitives.Thumb { Cursor = cursor, Opacity = 0,
            HorizontalAlignment = x < 0 ? HorizontalAlignment.Left : x > 0 ? HorizontalAlignment.Right : HorizontalAlignment.Stretch,
            VerticalAlignment = y < 0 ? VerticalAlignment.Top : y > 0 ? VerticalAlignment.Bottom : VerticalAlignment.Stretch };
        if (x != 0) thumb.Width = y == 0 ? 10 : 22;
        if (y != 0) thumb.Height = x == 0 ? 10 : 22;
        thumb.DragDelta += delegate(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e) {
            var area = WorkArea(true);
            double w = Window.Width, h = Window.Height;
            if (x != 0) Window.Width = Math.Max(Window.MinWidth, Math.Min(w + x * e.HorizontalChange, x < 0 ? Window.Left + w - area.Left : area.Right - Window.Left));
            if (y != 0) Window.Height = Math.Max(Window.MinHeight, Math.Min(h + y * e.VerticalChange, y < 0 ? Window.Top + h - area.Top : area.Bottom - Window.Top));
            if (x < 0) Window.Left += w - Window.Width;
            if (y < 0) Window.Top += h - Window.Height;
            active.moved = true;
        };
        thumb.DragCompleted += delegate { SaveLayout(); };
        edges.Children.Add(thumb);
    }
    public IntPtr Handle { get { return new System.Windows.Interop.WindowInteropHelper(Window).EnsureHandle(); } }
    public FloatingShell(ModernUi modern, Action settings) {
        ui = modern;
        Window = new Window { Title = "拾译", WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, Topmost = true, ResizeMode = ResizeMode.NoResize, Width = 78, Height = 78, FontFamily = new FontFamily("Microsoft YaHei UI"), FontSize = 13, Resources = ui.Root.Resources };
        Surface = new Grid { Background = Brushes.Transparent };
        glass = new Border { CornerRadius = new CornerRadius(22), Background = new SolidColorBrush(Color.FromArgb(240, 247, 245, 241)), BorderBrush = new SolidColorBrush(Color.FromArgb(220, 232, 227, 219)), BorderThickness = new Thickness(1), Margin = new Thickness(12), Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Opacity = .16, Color = Color.FromRgb(20, 18, 16) } };
        var transforms = new TransformGroup(); transforms.Children.Add(panelScale); transforms.Children.Add(panelOffset); glass.RenderTransform = transforms; glass.RenderTransformOrigin = new Point(.5, .08);
        expanded = new Grid(); expanded.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) }); expanded.RowDefinitions.Add(new RowDefinition());
        var chrome = new DockPanel { Margin = new Thickness(18, 9, 15, 3), LastChildFill = true };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(IconButton("M5,5 L12,5 L12,19 L5,19 Z M15,5 L22,5 L22,19 L15,19 Z", "打开收藏库", delegate { Expand(true, false); }));
        pinButton = IconButton("M7,5 L17,5 L17,10 L20,14 L14,14 L14,22 M10,14 L4,14 L7,10 Z", "固定面板（当前：返回原页面自动收起）", delegate { SetPinned(!pinned); }); actions.Children.Add(pinButton);
        actions.Children.Add(IconButton("M5,6 L21,6 M5,13 L21,13 M5,20 L21,20 M10,3 L10,9 M16,10 L16,16 M9,17 L9,23", "设置", settings));
        actions.Children.Add(IconButton("M6,13 L20,13", "最小化到任务栏 · Esc 收起为浮标", Minimize));
        DockPanel.SetDock(actions, Dock.Right); chrome.Children.Add(actions);
        var title = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
        title.Children.Add(Brand.Visual(28)); title.Children.Add(new TextBlock { Text = "拾译", Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 15, Foreground = new SolidColorBrush(Color.FromRgb(20, 18, 16)), FontWeight = FontWeights.SemiBold });
        title.Children.Add(new TextBlock { Text = "语境优先", Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(107, 98, 89)) });
        title.MouseLeftButtonDown += delegate { if (Mouse.LeftButton == MouseButtonState.Pressed) {
            var before = new Point(Window.Left, Window.Top); Window.DragMove();
            if ((before - new Point(Window.Left, Window.Top)).Length > 2) { active.moved = true; SaveLayout(); }
        } };
        chrome.Children.Add(title); expanded.Children.Add(chrome);
        Grid.SetRow(ui.Root, 1); expanded.Children.Add(ui.Root); glass.Child = expanded; Surface.Children.Add(glass);
        chip = new Border { CornerRadius = new CornerRadius(21), Background = new SolidColorBrush(Color.FromArgb(215, 247, 245, 241)), BorderBrush = new SolidColorBrush(Color.FromArgb(230, 232, 227, 219)), BorderThickness = new Thickness(1), Margin = new Thickness(10), Child = Brand.Visual(36), ToolTip = "拾译 · 点击展开 / 拖动移动", Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = .18 } };
        chip.RenderTransform = chipScale; chip.RenderTransformOrigin = new Point(.5, .5);
        chip.MouseLeftButtonDown += delegate {
            snap.Stop(); var before = new Point(Window.Left, Window.Top); var watch = System.Diagnostics.Stopwatch.StartNew();
            Window.DragMove(); dock = new Point(Window.Left, Window.Top);
            if ((dock - before).Length < 4) Expand(false, false); else SnapToEdge((dock.Y - before.Y) / Math.Max(.1, watch.Elapsed.TotalSeconds));
        };
        chip.MouseEnter += delegate { Animate(chip, UIElement.OpacityProperty, chip.Opacity, 1, 130, false); };
        chip.MouseLeave += delegate { Animate(chip, UIElement.OpacityProperty, chip.Opacity, .72, 200, false); };
        Surface.Children.Add(chip); Window.Content = Surface;
        edges.Margin = new Thickness(6); edges.Visibility = Visibility.Collapsed;
        AddEdge(-1,0,Cursors.SizeWE); AddEdge(1,0,Cursors.SizeWE); AddEdge(0,-1,Cursors.SizeNS); AddEdge(0,1,Cursors.SizeNS);
        AddEdge(-1,-1,Cursors.SizeNWSE); AddEdge(1,1,Cursors.SizeNWSE); AddEdge(1,-1,Cursors.SizeNESW); AddEdge(-1,1,Cursors.SizeNESW);
        Surface.Children.Add(edges);
        try { positions = Store.Read("layout.bin", new Positions()) ?? new Positions(); } catch { positions = new Positions(); }
        if (positions.dockX.HasValue && positions.dockY.HasValue) dock = new Point(positions.dockX.Value, positions.dockY.Value);
        if (positions.pinned) SetPinned(true);
        Window.StateChanged += delegate { autoClose.Stop(); };
        Window.PreviewKeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) { Collapse(); e.Handled = true; } };
        Window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) { if (!closing) { e.Cancel = true; Collapse(); } };
        autoClose.Interval = TimeSpan.FromMilliseconds(240);
        autoClose.Tick += delegate { autoClose.Stop(); if (ShouldAutoCollapse(Window.IsActive, ui.ModalDepth)) Collapse(); };
        Window.Deactivated += delegate { if (!collapsed && !pinned) { autoClose.Stop(); autoClose.Start(); } };
        Window.Activated += delegate { autoClose.Stop(); };
        Window.MouseLeave += delegate { if (!collapsed && !Window.IsActive && !pinned) { autoClose.Stop(); autoClose.Start(); } };
    }
    void Minimize() { autoClose.Stop(); SaveLayout(); Window.WindowState = WindowState.Minimized; }
    public void Restore() {
        if (collapsed) { Expand(false, false); return; }
        Window.WindowState = WindowState.Normal; Window.Activate();
    }
    public bool ShouldAutoCollapse(bool active, int modalDepth) { return Window.WindowState == WindowState.Normal && !closing && !collapsed && !pinned && !active && modalDepth == 0; }
    public void SetPinned(bool value) {
        pinned = value; autoClose.Stop();
        SaveLayout();
        pinButton.Background = value ? new SolidColorBrush(Color.FromRgb(232, 227, 219)) : Brushes.Transparent;
        pinButton.ToolTip = value ? "已固定位置 · 新查词只更新内容，不跟随选区" : "固定面板（当前：返回原页面自动收起）";
        if (!value && !Window.IsActive && !collapsed) autoClose.Start();
    }
    void Animate(DependencyObject target, DependencyProperty property, double from, double to, int milliseconds, bool spring) {
        if (!Motion) { var view = target as UIElement; if (view != null) view.BeginAnimation(property, null); else ((Animatable)target).BeginAnimation(property, null); target.SetValue(property, to); return; }
        var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(Motion ? milliseconds : 0)) { EasingFunction = spring ? (IEasingFunction)new GentleSpring { EasingMode = EasingMode.EaseIn } : new CubicEase { EasingMode = EasingMode.EaseOut } };
        var element = target as UIElement; if (element != null) element.BeginAnimation(property, animation);
        else ((System.Windows.Media.Animation.Animatable)target).BeginAnimation(property, animation);
    }
    void SnapToEdge(double releaseVelocity) {
        snap.Stop(); var area = WorkArea(); double targetX = Window.Left + 39 < area.Left + area.Width / 2 ? area.Left + 6 : area.Right - 84;
        double targetY = Math.Max(area.Top + 8, Math.Min(Window.Top + Math.Max(-90, Math.Min(90, releaseVelocity * .065)), area.Bottom - 86));
        if (!Motion) { Window.Left = targetX; Window.Top = targetY; dock = new Point(targetX, targetY); return; }
        double vx = 0, vy = Math.Max(-450, Math.Min(450, releaseVelocity)); var watch = System.Diagnostics.Stopwatch.StartNew(); double previous = 0;
        EventHandler tick = null;
        tick = delegate {
            double now = watch.Elapsed.TotalSeconds, dt = Math.Min(.032, now - previous); previous = now;
            vx += ((targetX - Window.Left) * 210 - vx * 27) * dt; vy += ((targetY - Window.Top) * 210 - vy * 27) * dt;
            Window.Left += vx * dt; Window.Top += vy * dt;
            if ((Math.Abs(targetX - Window.Left) + Math.Abs(targetY - Window.Top) < .5 && Math.Abs(vx) + Math.Abs(vy) < 4) || now > 1.3) { snap.Stop(); snap.Tick -= tick; Window.Left = targetX; Window.Top = targetY; dock = new Point(targetX, targetY); }
        };
        // A drag interrupts an earlier snap, so replace its timer and callbacks cleanly.
        if (snapTick != null) snap.Tick -= snapTick; snapTick = tick;
        snap.Interval = TimeSpan.FromMilliseconds(16); snap.Tick += tick; snap.Start();
    }
    EventHandler snapTick;
    Button IconButton(string geometry, string hint, Action action) {
        var icon = new System.Windows.Shapes.Path { Data = Geometry.Parse(geometry), Stroke = new SolidColorBrush(Color.FromRgb(107, 98, 89)), StrokeThickness = 1.65, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Width = 20, Height = 20, Stretch = Stretch.Uniform };
        var button = new Button { Content = icon, ToolTip = hint, Padding = new Thickness(9), Background = Brushes.Transparent, Margin = new Thickness(1, 0, 1, 0) }; button.Click += delegate { action(); }; return button;
    }
    Rect WorkArea(bool atWindow = false) {
        var point = System.Windows.Forms.Cursor.Position;
        var source = System.Windows.Interop.HwndSource.FromHwnd(Handle); var transform = source.CompositionTarget.TransformFromDevice;
        if (atWindow && !Double.IsNaN(Window.Left) && !Double.IsNaN(Window.Top)) {
            var location = source.CompositionTarget.TransformToDevice.Transform(new Point(Window.Left + 30, Window.Top + 30));
            point = new System.Drawing.Point((int)location.X, (int)location.Y);
        }
        var screen = System.Windows.Forms.Screen.FromPoint(point).WorkingArea;
        return new Rect(transform.Transform(new Point(screen.Left, screen.Top)), transform.Transform(new Point(screen.Right, screen.Bottom)));
    }
    public void Collapse() {
        autoClose.Stop(); snap.Stop(); int ticket = ++transition;
        SaveLayout(); edges.Visibility = Visibility.Collapsed;
        if (!collapsed && Double.IsNaN(dock.X)) dock = new Point(Window.Left, Window.Top);
        bool animate = !collapsed && Window.IsVisible && Motion; collapsed = true;
        if (animate) {
            glass.IsHitTestVisible = false;
            Animate(panelScale, ScaleTransform.ScaleXProperty, 1, .965, 150, false); Animate(panelScale, ScaleTransform.ScaleYProperty, 1, .965, 150, false);
            Animate(panelOffset, TranslateTransform.YProperty, 0, 7, 150, false);
            var fade = new DoubleAnimation(glass.Opacity, 0, TimeSpan.FromMilliseconds(140));
            fade.Completed += delegate { if (transition == ticket && !closing) CompleteCollapse(); };
            glass.BeginAnimation(UIElement.OpacityProperty, fade);
        } else CompleteCollapse();
    }
    void CompleteCollapse() {
        Window.ShowInTaskbar = false; Window.MinWidth = Window.MinHeight = 0;
        glass.Visibility = Visibility.Collapsed; chip.Visibility = Visibility.Visible; Window.Width = 78; Window.Height = 78;
        if (!Double.IsNaN(dock.X)) { Window.Left = dock.X; Window.Top = dock.Y; }
        var area = WorkArea(true);
        if (Double.IsNaN(dock.X)) dock = new Point(area.Right - 100, area.Bottom - 160);
        Window.Left = Math.Max(area.Left, Math.Min(dock.X, area.Right - 78)); Window.Top = Math.Max(area.Top, Math.Min(dock.Y, area.Bottom - 78));
        Window.ShowActivated = false; Window.Show();
        Animate(chipScale, ScaleTransform.ScaleXProperty, .86, 1, 250, true); Animate(chipScale, ScaleTransform.ScaleYProperty, .86, 1, 250, true); Animate(chip, UIElement.OpacityProperty, 0, .85, 180, false);
    }
    public void Expand(bool library, bool nearPointer) {
        // A pinned reading surface is updated in place: no relocation, resizing,
        // focus stealing, or repeat entrance animation for a newly selected word.
        if (Window.WindowState == WindowState.Minimized) { Window.WindowState = WindowState.Normal; Window.Activate(); }
        if (pinned && nearPointer && !collapsed && Window.IsVisible) return;
        if (!collapsed) SaveLayout();
        var next = library ? positions.library : positions.reading;
        bool restore = next.width > 0 && (!nearPointer || pinned || next.moved);
        autoClose.Stop(); snap.Stop(); ++transition;
        if (collapsed && Window.IsVisible && chip.Visibility == Visibility.Visible) dock = new Point(Window.Left, Window.Top);
        active = next;
        if (restore) { Window.Left = next.x; Window.Top = next.y; }
        Window.ShowInTaskbar = true; edges.Visibility = Visibility.Visible;
        collapsed = false; chip.Visibility = Visibility.Collapsed; glass.Visibility = Visibility.Visible; glass.IsHitTestVisible = true;
        ui.Root.ColumnDefinitions[0].Width = new GridLength(library ? 210 : 0);
        ui.Get<Border>("Sidebar").Visibility = library ? Visibility.Visible : Visibility.Collapsed;
        ui.Get<Grid>("ContentPane").Margin = new Thickness(20, 10, 20, 10);
        var area = WorkArea(restore || !nearPointer);
        Window.MinWidth = Math.Min(library ? 680 : 460, area.Width - 16); Window.MinHeight = Math.Min(360, area.Height - 16);
        Window.Width = Math.Max(Window.MinWidth, Math.Min(next.width > 0 ? next.width : library ? 980 : 590, area.Width - 16));
        Window.Height = Math.Max(Window.MinHeight, Math.Min(next.height > 0 ? next.height : 800, area.Height - 16));
        if ((!restore && nearPointer) || Double.IsNaN(Window.Left)) {
            var source = System.Windows.Interop.HwndSource.FromHwnd(Handle); var mouse = System.Windows.Forms.Cursor.Position;
            var position = source.CompositionTarget.TransformFromDevice.Transform(new Point(mouse.X, mouse.Y)); Window.Left = position.X + 20; Window.Top = position.Y + 16;
        }
        Window.Left = Math.Max(area.Left, Math.Min(Window.Left, area.Right - Window.Width)); Window.Top = Math.Max(area.Top, Math.Min(Window.Top, area.Bottom - Window.Height));
        Window.Show(); Window.Activate();
        Animate(panelScale, ScaleTransform.ScaleXProperty, .96, 1, 260, true); Animate(panelScale, ScaleTransform.ScaleYProperty, .96, 1, 260, true); Animate(panelOffset, TranslateTransform.YProperty, 9, 0, 260, true); Animate(glass, UIElement.OpacityProperty, 0, 1, 150, false);
    }
    public void Preview(string path) {
        Expand(false, false); Window.Left = -20000; Window.Top = -20000; Surface.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Window.Width, (int)Window.Height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(Surface);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using (var stream = File.Create(path)) encoder.Save(stream);
    }
    public void VerifyBehavior() {
        Expand(false, false);
        if (!ShouldAutoCollapse(false, 0) || ShouldAutoCollapse(true, 0) || ShouldAutoCollapse(false, 1)) throw new Exception("Auto-collapse policy failed");
        SetPinned(true); if (ShouldAutoCollapse(false, 0)) throw new Exception("Pinned panel would collapse");
        var fixedArea = WorkArea(); Window.Left = fixedArea.Left + 16; Window.Top = fixedArea.Top + 16;
        var fixedPoint = new Point(Window.Left, Window.Top); double fixedWidth = Window.Width;
        Expand(false, true);
        if (Math.Abs(Window.Left - fixedPoint.X) > 1 || Math.Abs(Window.Top - fixedPoint.Y) > 1 || Math.Abs(Window.Width - fixedWidth) > 1) throw new Exception("Pinned lookup moved or resized the window");
        Window.Left += 10; fixedPoint = new Point(Window.Left, Window.Top); Expand(false, true);
        if (Math.Abs(Window.Left - fixedPoint.X) > 1) throw new Exception("Pinned dragged position was not retained");
        Collapse(); Expand(false, true);
        if (Math.Abs(Window.Left - fixedPoint.X) > 1 || Math.Abs(Window.Top - fixedPoint.Y) > 1) throw new Exception("Pinned position was lost after collapse");
        SetPinned(false); Collapse(); if (!IsCollapsed || Math.Abs(Window.Width - 78) > 1) throw new Exception("Collapse failed: " + IsCollapsed + ", width=" + Window.Width);
        Expand(false,false); Window.Width = 512; Window.Height = 446; active.moved = true; SaveLayout();
        var saved = new Point(Window.Left,Window.Top);
        Minimize(); Pump(330);
        if (!Window.ShowInTaskbar || IsCollapsed || Window.WindowState != WindowState.Minimized) throw new Exception("Taskbar minimize failed");
        Expand(false,true); Expand(true,false); Collapse(); Expand(false,true);
        if (Math.Abs(Window.Width-512)>1 || Math.Abs(Window.Height-446)>1 || (saved-new Point(Window.Left,Window.Top)).Length>2 || edges.Children.Count!=8) throw new Exception("Reading layout restore failed");
        if (!Store.Read("layout.bin",new Positions()).reading.moved) throw new Exception("Layout persistence failed");
        Expand(false, false); Collapse(); Expand(false, false); if (IsCollapsed || Window.Width <= 78) throw new Exception("Interrupted transition failed");
        var ease = new GentleSpring { EasingMode = EasingMode.EaseIn };
        if (Math.Abs(ease.Ease(0)) > .001 || Math.Abs(ease.Ease(1) - 1) > .001 || ease.Ease(.7) < .95) throw new Exception("Spring endpoints failed");
        var sink = new Window { Width = 90, Height = 90, Left = -20000, Top = -20000, ShowInTaskbar = false, WindowStyle = WindowStyle.None };
        bool testMode = MainForm.TestMode;
        try {
            Expand(false, false); Window.Left = -20000; Window.Top = -20000;
            sink.Show(); sink.Activate(); Pump(550);
            if (!IsCollapsed) throw new Exception("Window deactivation did not auto-collapse");
            SetPinned(true); Expand(false, false); Window.Left = -20000; Window.Top = -20000; sink.Activate(); Pump(550);
            if (IsCollapsed) throw new Exception("Pinned panel collapsed on deactivation");
            SetPinned(false); autoClose.Stop(); MainForm.TestMode = false;
            Expand(false, false); Window.Left = -20000; Window.Top = -20000; Collapse(); Expand(false, false); autoClose.Stop(); Pump(350);
            if (IsCollapsed || glass.Opacity < .98) throw new Exception("Interrupted open animation failed");
            Collapse(); Pump(350); if (!IsCollapsed || Math.Abs(Window.Width - 78) > 1) throw new Exception("Animated collapse failed");
        } finally { MainForm.TestMode = testMode; sink.Close(); autoClose.Stop(); }
    }
    static void Pump(int milliseconds) { var watch = System.Diagnostics.Stopwatch.StartNew(); while (watch.ElapsedMilliseconds < milliseconds) { System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(5); } }
    public void Dispose() { SaveLayout(); closing = true; autoClose.Stop(); snap.Stop(); transition++; Window.Close(); }
}
