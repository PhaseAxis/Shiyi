using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Automation.Text;

public class SelectionCapture {
    public string Text = "", Context = "", Note = "当前软件未提供上下文";
}
public static class SelectionContext {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    static Task<SelectionCapture> pending;
    public static async Task<SelectionCapture> CaptureAsync(IntPtr foreground) {
        // A provider can hang. Never queue more than one outstanding UIA request.
        if (pending != null && !pending.IsCompleted) return null;
        var request = Task.Run(() => Read(foreground)); pending = request;
        if (await Task.WhenAny(request, Task.Delay(1800)) != request) return null;
        try { return await request; } catch { return null; }
    }
    static SelectionCapture Read(IntPtr foreground) {
        try {
            if (GetForegroundWindow() != foreground) return null;
            var window = AutomationElement.FromHandle(foreground);
            var focus = AutomationElement.FocusedElement;
            int process = window.Current.ProcessId;
            if (focus == null || focus.Current.ProcessId != process || focus.Current.IsPassword) return null;
            var candidate = focus;
            for (int depth = 0; candidate != null && depth < 8; depth++) {
                if (candidate.Current.ProcessId != process) break;
                var result = FromElement(candidate);
                if (result != null) return GetForegroundWindow() == foreground ? result : null;
                candidate = TreeWalker.ControlViewWalker.GetParent(candidate);
            }
            // Chromium/PDF viewers sometimes focus a pane while the document owns TextPattern.
            var document = window.FindFirst(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document), new PropertyCondition(AutomationElement.IsOffscreenProperty, false)));
            var fallback = document == null ? null : FromElement(document);
            return GetForegroundWindow() == foreground ? fallback : null;
        } catch { return null; }
    }
    public static SelectionCapture FromElement(AutomationElement element) {
        if (element.Current.IsPassword) return null;
        object pattern;
        if (!element.TryGetCurrentPattern(TextPattern.Pattern, out pattern)) return null;
        var ranges = ((TextPattern)pattern).GetSelection();
        // Disjoint selections cannot be reliably assigned one surrounding passage.
        if (ranges == null || ranges.Length != 1) return null;
        return FromRange(ranges[0]);
    }
    static SelectionCapture FromRange(TextPatternRange selected) {
        string text = selected.GetText(16001).Trim();
        if (String.IsNullOrEmpty(text)) return null;
        var capture = new SelectionCapture { Text = text };
        if (text.Length > 16000) return capture;
        foreach (var unit in new[] { TextUnit.Paragraph, TextUnit.Line }) {
            try {
                var expanded = selected.Clone();
                expanded.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, unit, -2);
                expanded.MoveEndpointByUnit(TextPatternRangeEndpoint.End, unit, 2);
                string surrounding = expanded.GetText(20001).Trim();
                if (surrounding.Length <= 20000 && surrounding.Length > text.Length && surrounding.Contains(text)) {
                    capture.Context = surrounding; capture.Note = unit == TextUnit.Paragraph ? "已自动读取前后段落" : "已自动读取附近文字"; return capture;
                }
            } catch { }
        }
        capture.Note = "只取得所选文字，当前软件未提供前后文";
        return capture;
    }
}
public static class ContextSelfTest {
    public static void Run() {
        var text = new System.Windows.Controls.TextBox { Text = "Before: this paragraph provides background.\r\nSelected sentence with a context-dependent word.\r\nAfter: this paragraph explains the result.", AcceptsReturn = true };
        var window = new System.Windows.Window { Content = text, Width = 600, Height = 250, Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false };
        try {
            window.Show();
            string selected = "Selected sentence with a context-dependent word.";
            text.Select(text.Text.IndexOf(selected, StringComparison.Ordinal), selected.Length);
            window.UpdateLayout();
            var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            var task = Task.Run(delegate {
                var root = AutomationElement.FromHandle(handle);
                var editor = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
                return editor == null ? null : SelectionContext.FromElement(editor);
            });
            var timeout = DateTime.UtcNow.AddSeconds(8);
            while (!task.IsCompleted && DateTime.UtcNow < timeout) { System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(10); }
            if (!task.IsCompleted) throw new Exception("Context provider test timed out");
            var capture = task.GetAwaiter().GetResult();
            if (capture == null || capture.Text != selected || !capture.Context.Contains("Before:") || !capture.Context.Contains("After:")) throw new Exception("Automatic context extraction failed");
        } finally { window.Close(); }
    }
}
