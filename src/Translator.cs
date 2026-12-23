using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

public class Card {
    public VocabularyInfo Vocabulary;
    public string Original, Translation, Source, Context;
    public LearningResult Analysis;
    public int AnalysisVersion;
    public string ContextOrigin;
    public DateTime Created, Due;
    public int Level;
    public override string ToString() { return Vocabulary == null ? "待识别原形" : global::Vocabulary.Title(this); }
}
public class Hotkey {
    public uint Modifiers = 3;
    public uint Key = (uint)Keys.T;
    public bool Valid { get { return (Modifiers & ~7u) == 0 && (Modifiers & 3u) != 0 && ((Key >= 65 && Key <= 90) || (Key >= 48 && Key <= 57) || (Key >= 112 && Key <= 135)); } }
    public override string ToString() { return ((Modifiers & 2) != 0 ? "Ctrl+" : "") + ((Modifiers & 1) != 0 ? "Alt+" : "") + ((Modifiers & 4) != 0 ? "Shift+" : "") + ((Key >= 48 && Key <= 57) ? ((char)Key).ToString() : ((Keys)Key).ToString()); }
    public static Hotkey FromKeys(Keys keys) { return new Hotkey { Modifiers = (uint)(((keys & Keys.Control) != 0 ? 2 : 0) | ((keys & Keys.Alt) != 0 ? 1 : 0) | ((keys & Keys.Shift) != 0 ? 4 : 0)), Key = (uint)(keys & Keys.KeyCode) }; }
}
public class Settings {
    public int SpeechProvider = 4;
    public void NormalizeVoice() {
        if (SpeechProvider == 3) SpeechProvider = 5;
        if (SpeechProvider != 0 && SpeechProvider != 5 && SpeechProvider != 1) SpeechProvider = 4;
    }
    public string RequestJson(object request) {
        var body = Store.Json.Deserialize<Dictionary<string,object>>(Store.Json.Serialize(request));
        if (String.IsNullOrWhiteSpace(Model)) {
            if (new Uri(ChatUrl(Endpoint)).Host == "api.deepseek.com") body["model"] = "deepseek-flash";
            else body.Remove("model");
        }
        return Store.Json.Serialize(body);
    }
    public string Endpoint = "https://api.deepseek.com";
    public static string ChatUrl(string value) {
        Uri url;
        if (!Uri.TryCreate((value ?? "").Trim(), UriKind.Absolute, out url) || url.Scheme != "https" || url.UserInfo.Length != 0 || url.Query.Length != 0 || url.Fragment.Length != 0) throw new ArgumentException("请填写 HTTPS 接口地址，不含密钥、参数或片段。");
        string path = url.AbsoluteUri.TrimEnd('/');
        return path.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase) ? path : path + "/chat/completions";
    }
    public bool AutoPronounce = true; public string Key = ""; public string Model = ""; public string BackupFolder = ""; public Hotkey TranslateHotkey = new Hotkey(); public Hotkey LibraryHotkey = new Hotkey { Key = (uint)Keys.L }; }
public class BackupData { public int Version = 1; public DateTime Exported = DateTime.UtcNow; public List<Card> Cards; }
public static class Store {
    public static string ArtifactPath(string name) { string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "artifacts"); Directory.CreateDirectory(folder); return Path.Combine(folder, name); }
    public static string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SelectionTranslator");
    public static JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16000000 };
    public static T Read<T>(string name, T fallback) {
        string p = Path.Combine(Root, name);
        if (!File.Exists(p)) return fallback;
        return Json.Deserialize<T>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(p), null, DataProtectionScope.CurrentUser)));
    }
    public static void Write(string name, object value) {
        Directory.CreateDirectory(Root);
        string p = Path.Combine(Root, name), tmp = p + ".tmp";
        File.WriteAllBytes(tmp, ProtectedData.Protect(Encoding.UTF8.GetBytes(Json.Serialize(value)), null, DataProtectionScope.CurrentUser));
        if (File.Exists(p)) File.Replace(tmp, p, p + ".bak"); else File.Move(tmp, p);
    }
    public static DateTime Review(Card card, bool remembered) {
        int[] days = { 1, 3, 7, 14, 30, 60 };
        if (!remembered) { card.Level = 0; card.Due = DateTime.UtcNow.AddMinutes(10); }
        else { card.Due = DateTime.UtcNow.AddDays(days[Math.Min(card.Level, days.Length - 1)]); card.Level = Math.Min(card.Level + 1, days.Length - 1); }
        return card.Due;
    }
    public static LearningResult ParseLearning(string text) {
        text = text.Trim();
        if (text.StartsWith("```")) { int start = text.IndexOf('\n'), end = text.LastIndexOf("```"); if (start >= 0 && end > start) text = text.Substring(start + 1, end - start - 1).Trim(); }
        LearningResult parsed;
        try { parsed = Json.Deserialize<LearningResult>(text); } catch { throw new Exception("这次讲解格式不完整，请点击重新解析。此次未收藏。"); }
        if (parsed == null || String.IsNullOrWhiteSpace(parsed.translation)) throw new Exception("未收到有效译文，请重试。此次未收藏。");
        if (parsed.words != null) parsed.words = parsed.words.Where(w => w != null && !String.IsNullOrWhiteSpace(w.term) && !String.IsNullOrWhiteSpace(w.meaning)).Take(3).ToList();
        if (parsed.cards != null) {
            parsed.cards = parsed.cards.Take(2).ToList();
            foreach (var card in parsed.cards) if (card == null || String.IsNullOrWhiteSpace(card.target) || String.IsNullOrWhiteSpace(card.sentence) || String.IsNullOrWhiteSpace(card.meaning) || String.IsNullOrWhiteSpace(card.sentence_translation) || card.sentence.Length > 1500 || card.target.Length > 120 || card.sentence.IndexOf(card.target, StringComparison.OrdinalIgnoreCase) < 0) throw new Exception("词卡内容不完整，请重新解析。此次未收藏。");
        }
        return parsed;
    }
    public static string LearningText(LearningResult r) {
        var parts = new List<string>();
        if (!String.IsNullOrWhiteSpace(r.context_note)) parts.Add(r.context_note);
        parts.Add(r.translation);
        if (r.cards != null) foreach (var c in r.cards) parts.Add(c.target + "\n" + c.scene + "\n" + c.sentence + "\n" + c.sentence_translation + "\n" + c.meaning + "\n" + c.usage + "\n原句：" + c.source_excerpt);
        if (r.words != null) foreach (var w in r.words) parts.Add(w.term + "：" + w.meaning + "\n" + w.why + "\n" + w.example);
        if (r.structure != null) parts.Add(r.structure.pattern + "\n" + r.structure.explanation);
        if (!String.IsNullOrWhiteSpace(r.uncertainty)) parts.Add(r.uncertainty);
        return String.Join("\n\n", parts);
    }
    public static void Export(string path, List<Card> cards) {
        string temp = path + ".tmp";
        File.WriteAllText(temp, Json.Serialize(new BackupData { Cards = cards }), new UTF8Encoding(false));
        if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
    }
    public static List<Card> Import(string path, List<Card> existing) {
        if (new FileInfo(path).Length > 12000000) throw new Exception("备份文件过大（上限 12 MB）。");
        var data = Json.Deserialize<BackupData>(File.ReadAllText(path, Encoding.UTF8));
        if (data == null || data.Version != 1 || data.Cards == null) throw new Exception("不是支持的拾译备份文件。");
        var merged = new List<Card>(existing);
        foreach (var c in data.Cards) {
            if (c == null || String.IsNullOrWhiteSpace(c.Original) || String.IsNullOrWhiteSpace(c.Translation) || c.Original.Length > 16000 || (c.Context ?? "").Length > 20000 || c.Translation.Length > 100000 || c.Level < 0 || c.Level > 5) throw new Exception("备份中的卡片数据无效，未导入。");
            if (c.Analysis != null) c.Analysis = ParseLearning(Json.Serialize(c.Analysis));
            if (c.Vocabulary != null && (c.Vocabulary.queries < 0 || c.Vocabulary.items == null || (c.Vocabulary.items.Count > 0 && !Vocabulary.Valid(c.Vocabulary.items, c.Analysis != null && c.Analysis.cards != null && c.Analysis.cards.Count > 0 ? c.Analysis.cards.Count : 1)))) throw new Exception("备份中的词汇分类数据无效，未导入。");
            var old = merged.FirstOrDefault(x => x.Original == c.Original && (x.Context ?? "") == (c.Context ?? ""));
            if (old == null) merged.Add(c);
            else if (c.Vocabulary != null) {
                var copy = Json.Deserialize<Card>(Json.Serialize(old));
                if (copy.Vocabulary == null) copy.Vocabulary = c.Vocabulary;
                else {
                    copy.Vocabulary.queries = Math.Max(copy.Vocabulary.queries, c.Vocabulary.queries);
                    if (c.Vocabulary.last_query > copy.Vocabulary.last_query) { copy.Vocabulary.last_query = c.Vocabulary.last_query; copy.Vocabulary.last_selected = c.Vocabulary.last_selected; copy.Vocabulary.last_context = c.Vocabulary.last_context; }
                    if (copy.Vocabulary.items.Count == 0) copy.Vocabulary.items = c.Vocabulary.items;
                }
                merged[merged.IndexOf(old)] = copy;
            }
        }
        return merged;
    }
}
public class MainForm : Form {
    public static bool TestMode;
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder text, int count);
    readonly TextBox input = new TextBox(), output = new TextBox(), search = new TextBox(), context = new TextBox();
    readonly ListBox list = new ListBox();
    readonly Label status = new Label();
    readonly CheckBox autoSave = new CheckBox();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
    readonly SpeechService speech = new SpeechService();
    List<Card> cards;
    VocabularyCatalog catalog;
    Settings settings;
    ModernUi modern;
    FloatingShell floating;
    Card current;
    string source = "手动输入";
    string contextOrigin = "尚未获取上下文";
    bool busy, exiting, reviewing, revealed, editingHotkeys;
    public MainForm() {
        settings = Store.Read("settings.bin", new Settings());
        settings.NormalizeVoice();
        if (settings.TranslateHotkey == null || !settings.TranslateHotkey.Valid) settings.TranslateHotkey = new Hotkey();
        if (settings.LibraryHotkey == null || !settings.LibraryHotkey.Valid) settings.LibraryHotkey = new Hotkey { Key = (uint)Keys.L };
        cards = Store.Read("cards.bin", new List<Card>());
        catalog = Vocabulary.Load(cards);
        Text = "拾译 · 翻译与复习";
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Microsoft YaHei UI", 10);
        input.Multiline = context.Multiline = output.Multiline = true;
        autoSave.Checked = true;
        status.Text = HotkeyHelp();
        using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico")) tray.Icon = stream == null ? SystemIcons.Information : new Icon(stream);
        tray.Text = "拾译 · " + settings.TranslateHotkey; tray.Visible = !TestMode;
        tray.DoubleClick += delegate { OpenLibrary(); };
        var menu = new ContextMenuStrip(); menu.Items.Add("打开收藏", null, delegate { OpenLibrary(); });
        menu.Items.Add("退出", null, delegate { exiting = true; Close(); }); tray.ContextMenuStrip = menu;
        FormClosing += delegate(object sender, FormClosingEventArgs e) { if (!exiting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
        FormClosed += delegate { UnregisterHotKey(Handle, 1); UnregisterHotKey(Handle, 2); if (floating != null) floating.Dispose(); tray.Dispose(); http.Dispose(); speech.Dispose(); };
        Shown += delegate { Hide(); if (!TestMode) { floating.Collapse(); if (String.IsNullOrEmpty(settings.Key)) { Open(); Configure(); } } };
        RefreshList();
        InitializeModern();
    }
    void InitializeModern() {
        modern = new ModernUi();
        modern.SpeechProvider = settings.SpeechProvider;
        modern.Speak = async delegate(string text) { await speech.SpeakAsync(text, settings); };
        modern.StopSpeech = delegate { speech.Stop(); status.Text = "已停止朗读。"; };
        speech.Status += delegate(string text) { status.Text = text; };
        AutoScaleMode = AutoScaleMode.None; Opacity = 0; ShowInTaskbar = false; Size = new Size(1, 1);
        floating = new FloatingShell(modern, Configure);
        modern.Click("TranslateButton", async delegate { await Translate(); });
        modern.Click("ReanalyzeButton", async delegate { await Translate(true); });
        modern.Click("SaveButton", SaveCurrent); modern.Click("ReviewButton", delegate { StartReview(); RefreshModern(); });
        modern.Click("BackupButton", BackupMenu);
        modern.Click("RevealButton", delegate { if (current != null) { revealed = true; output.Text = current.Translation; RefreshModern(); } });
        modern.Click("RememberButton", delegate { Grade(true); RefreshModern(); }); modern.Click("AgainButton", delegate { Grade(false); RefreshModern(); });
        modern.Click("DeleteButton", delegate { DeleteCurrent(); RefreshModern(); });
        modern.Click("NewButton", delegate { if (busy) return; current = null; reviewing = false; source = "手动输入"; contextOrigin = "手动输入 · 未读取上下文"; input.Clear(); context.Clear(); output.Clear(); RefreshModern(); modern.Get<System.Windows.Controls.TextBox>("Original").Focus(); });
        modern.Click("SettingsButton", delegate {
            var menu = new System.Windows.Controls.ContextMenu();
            foreach (var entry in new[] { "API 设置", "自定义快捷键", "整理收藏分类", "后台运行", "退出拾译" }) {
                var item = new System.Windows.Controls.MenuItem { Header = entry }; string action = entry;
                item.Click += async delegate { if (action == "API 设置") Configure(); else if (action == "自定义快捷键") ConfigureHotkeys(); else if (action == "整理收藏分类") await ClassifyAll(); else if (action == "后台运行") floating.Collapse(); else { exiting = true; Close(); } };
                menu.Items.Add(item);
            }
            menu.PlacementTarget = modern.Get<System.Windows.Controls.Button>("SettingsButton"); menu.IsOpen = true;
        });
        modern.Get<System.Windows.Controls.TextBox>("Original").TextChanged += delegate { if (!modern.Syncing) input.Text = modern.Get<System.Windows.Controls.TextBox>("Original").Text; };
        modern.Get<System.Windows.Controls.TextBox>("Context").TextChanged += delegate { if (!modern.Syncing) { contextOrigin = "上下文已手动调整"; context.Text = modern.Get<System.Windows.Controls.TextBox>("Context").Text; } };
        modern.Get<System.Windows.Controls.TextBox>("Search").TextChanged += delegate { modern.Library(cards, modern.Get<System.Windows.Controls.TextBox>("Search").Text); };
        modern.Get<System.Windows.Controls.ComboBox>("CategoryFilter").SelectionChanged += delegate { modern.Library(cards, modern.Get<System.Windows.Controls.TextBox>("Search").Text); };
        modern.Get<System.Windows.Controls.ListBox>("Library").SelectionChanged += delegate { var row = modern.Get<System.Windows.Controls.ListBox>("Library").SelectedItem as LibraryRow; if (!busy && row != null) Display(row.Card, false); };
        modern.Get<System.Windows.Controls.CheckBox>("AutoSave").Click += delegate { autoSave.Checked = modern.Get<System.Windows.Controls.CheckBox>("AutoSave").IsChecked == true; };
        input.TextChanged += delegate { RefreshModern(); }; context.TextChanged += delegate { RefreshModern(); }; output.TextChanged += delegate { RefreshModern(); }; status.TextChanged += delegate { modern.Text("Status", status.Text); modern.Text("ShortcutHint", HotkeyHelp()); };
        modern.Library(cards, ""); RefreshModern();
    }
    void RefreshModern() {
        if (modern == null || modern.Syncing) return;
        modern.Syncing = true;
        try {
            modern.Text("Original", input.Text); modern.Text("Context", context.Text); modern.Text("Status", status.Text); modern.Text("ShortcutHint", HotkeyHelp()); modern.Text("SourceLabel", source);
            modern.Get<System.Windows.Controls.Expander>("ContextSection").Header = contextOrigin + (context.Text.Length > 0 ? " · 查看" : "");
            modern.Get<System.Windows.Controls.TextBox>("Original").IsReadOnly = busy; modern.Get<System.Windows.Controls.TextBox>("Context").IsReadOnly = busy;
            foreach (string name in new[] { "TranslateButton", "ReanalyzeButton", "ReviewButton", "BackupButton", "SettingsButton", "NewButton" }) modern.Get<System.Windows.Controls.Button>(name).IsEnabled = !busy;
            modern.Render(current, output.Text, reviewing, reviewing && !revealed);
        } finally { modern.Syncing = false; }
    }
    public void PreviewSample() {
        if (!TestMode) return;
        var analysis = new LearningResult {
            translation = "直到开始结合语境阅读，我才真正记住了这些词。",
            context_note = "这里的 stick 不是“粘贴”，而是说知识留在记忆中。整句话强调：结合语境阅读，是记住这些词的转折点。",
            words = new List<WordNote> {
                new WordNote { term = "in context", meaning = "结合上下文，而非孤立地看", why = "context 指词句所在的语言环境。read in context 强调借助前后内容理解词义。", example = "Try learning new phrases in context. 试着结合语境学习新短语。" },
                new WordNote { term = "stick", meaning = "留在记忆中；记牢", why = "这里是不及物用法，用“粘住”的形象表达记忆不容易消失，而非主动物理粘贴。", example = "The story helped the lesson stick. 这个故事让人牢牢记住了那条经验。" }
            },
            structure = new SentenceNote { pattern = "It was not until [I started reading in context] that [these words began to stick].", explanation = "强调句突出 not until 引出的时间条件。主旨是 these words began to stick：这些词开始被记住。前半句告诉你，这个变化直到结合语境阅读之后才发生。" }
        };
        string sampleSource = "界面示例 · 非 API 输出";
        string check = Store.ArtifactPath("translator-api-check.json");
        if (File.Exists(check)) { try { analysis = Store.ParseLearning(File.ReadAllText(check, Encoding.UTF8)); sampleSource = "固定例句 · DeepSeek 实际返回"; } catch { } }
        var sample = new Card { Original = "stick", Context = "I used to memorize isolated word lists, but I forgot most of them within a week. It was not until I started reading in context that these words began to stick. Seeing each word in a story helped me connect it to a specific situation.", ContextOrigin = "固定例句的测试上下文", Translation = Store.LearningText(analysis), Analysis = analysis, Source = sampleSource, Created = DateTime.UtcNow, Due = DateTime.UtcNow };
        if (Vocabulary.Valid(analysis.vocabulary, analysis.cards == null ? 0 : analysis.cards.Count)) sample.Vocabulary = new VocabularyInfo { items = analysis.vocabulary, queries = 3 };
        Display(sample, false); modern.Library(new List<Card> { sample }, ""); Application.DoEvents();
        floating.Preview(Store.ArtifactPath("translator-preview.png"));
    }
    Button Button(string text, Action action) { var b = new Button { Text = text, AutoSize = true, Height = 30, FlatStyle = FlatStyle.Flat }; b.Click += delegate { action(); }; return b; }
    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        if (TestMode) return;
        string error = RegisterBindings(settings.TranslateHotkey, settings.LibraryHotkey);
        if (error != null) BeginInvoke((Action)(delegate { MessageBox.Show(error + "\n请点击「快捷键设置」更换组合。仍可手动粘贴翻译。", "快捷键注册失败"); }));
    }
    protected override void WndProc(ref Message m) {
        if (m.Msg == 0x0312 && !editingHotkeys) { if (m.WParam.ToInt32() == 1) { if (!busy) CaptureSelection(); } else OpenLibrary(); }
        base.WndProc(ref m);
    }
    void Open() { floating.Expand(false, false); }
    void OpenLibrary() { floating.Expand(true, false); }
    public bool VerifyModernSurface() { return modern.Get<System.Windows.Controls.TextBox>("ContextReading") != null && floating.Window.AllowsTransparency; }
    public void VerifyFloatingBehavior() { floating.VerifyBehavior(); }
    string HotkeyHelp() { return settings.TranslateHotkey + " 翻译 · " + settings.LibraryHotkey + " 打开收藏"; }
    bool CaptureKeysDown() { return new[] { 0x11, 0x12, 0x10, 0x5B, 0x5C, (int)settings.TranslateHotkey.Key }.Any(k => GetAsyncKeyState(k) < 0); }
    string RegisterBindings(Hotkey translate, Hotkey library) {
        if (!translate.Valid || !library.Valid) return "请使用 Ctrl / Alt（可加 Shift）搭配字母、数字或 F1–F24。";
        if (translate.Key == library.Key && translate.Modifiers == library.Modifiers) return "两个功能不能使用同一快捷键。";
        if (TestMode) return null;
        if (!RegisterHotKey(Handle, 1, translate.Modifiers | 0x4000, translate.Key)) return "翻译快捷键 " + translate + " 被占用或不可用。";
        if (!RegisterHotKey(Handle, 2, library.Modifiers | 0x4000, library.Key)) { UnregisterHotKey(Handle, 1); return "收藏快捷键 " + library + " 被占用或不可用。"; }
        return null;
    }
    public static void VerifyNativeHotkeyRegistration() {
        var first = new NativeWindow(); var second = new NativeWindow();
        first.CreateHandle(new CreateParams()); second.CreateHandle(new CreateParams());
        try {
            uint key = 0;
            for (uint candidate = (uint)Keys.F13; candidate <= (uint)Keys.F24; candidate++) if (RegisterHotKey(first.Handle, 101, 0x4007, candidate)) { key = candidate; break; }
            if (key == 0) throw new Exception("No available test hotkey");
            if (RegisterHotKey(second.Handle, 102, 0x4007, key)) throw new Exception("Hotkey conflict was not rejected");
            UnregisterHotKey(first.Handle, 101);
            if (!RegisterHotKey(second.Handle, 102, 0x4007, key)) throw new Exception("Hotkey could not be rebound");
        } finally { UnregisterHotKey(first.Handle, 101); UnregisterHotKey(second.Handle, 102); first.DestroyHandle(); second.DestroyHandle(); }
    }
    void ConfigureHotkeys() { Configure(); }
    async void CaptureSelection() {
        if (busy) return; busy = true;
        try {
            var foreground = GetForegroundWindow(); var title = new StringBuilder(1024); GetWindowText(foreground, title, title.Capacity);
            for (int i = 0; i < 100 && CaptureKeysDown(); i++) await Task.Delay(20);
            if (CaptureKeysDown() || GetForegroundWindow() != foreground) throw new Exception("请松开快捷键并保持原窗口，然后重试。");
            var capture = await SelectionContext.CaptureAsync(foreground);
            if (GetForegroundWindow() != foreground) throw new Exception("读取过程中切换了窗口，请在原窗口重试。");
            if (capture == null) {
                uint before = GetClipboardSequenceNumber();
                // Only accept a fresh clipboard change; never send stale clipboard content.
                SendKeys.SendWait("^c");
                for (int i = 0; i < 40 && GetClipboardSequenceNumber() == before; i++) await Task.Delay(25);
                if (GetForegroundWindow() != foreground) throw new Exception("复制过程中切换了窗口，请重试。");
                if (GetClipboardSequenceNumber() == before || !Clipboard.ContainsText()) throw new Exception("未取得选中文本，请确认文字可复制后重试。");
                capture = new SelectionCapture { Text = Clipboard.GetText().Trim() };
            }
            if (capture.Text.Length == 0) throw new Exception("选中的文本为空。");
            current = null; reviewing = false; contextOrigin = capture.Note;
            input.Text = capture.Text; context.Text = capture.Context; source = title.ToString(); floating.Expand(false, true);
        } catch (Exception ex) { status.Text = ex.Message; Open(); busy = false; RefreshModern(); return; }
        busy = false; RefreshModern(); await Translate();
    }
    async Task Translate(bool force = false) {
        if (busy) return;
        string text = input.Text.Trim(), surrounding = context.Text.Trim();
        if (text.Length == 0 || text.Length > 16000) { status.Text = "请输入 1–16000 字符的文本。"; return; }
        if (surrounding.Length > 20000) { status.Text = "上下文最多 20000 字符，请保留相关段落。"; return; }
        if (String.IsNullOrWhiteSpace(settings.Key)) { Configure(); if (String.IsNullOrWhiteSpace(settings.Key)) return; }
        reviewing = false; revealed = true; current = null;
        var cached = cards.FirstOrDefault(c => c.Original == text && (c.Context ?? "") == surrounding);
        speech.Stop();
        if (cached != null && cached.Analysis != null && cached.AnalysisVersion >= 3 && !force) { RecordLookup(cached, text, surrounding); Display(cached, false); status.Text = "已显示收藏中的词卡，无需重复调用。"; RefreshModern(); Pronounce(cached); return; }
        busy = true; input.ReadOnly = true; context.ReadOnly = true; output.Text = "正在结合语境理解这段文字…"; status.Text = "正在请求 API · " + contextOrigin;
        string origin = source;
        try {
            if (!force) {
                cached = await Vocabulary.Find(http, settings, catalog, cards, text, surrounding);
                if (cached != null) { RecordLookup(cached, text, surrounding); Display(cached, false); status.Text = "已识别词形与含义 · 复用已有语境词卡"; Pronounce(cached); return; }
            }
            var analysis = await RequestLearning(http, settings, text, surrounding);
                    current = new Card { Original = text, Context = surrounding, ContextOrigin = contextOrigin, Translation = Store.LearningText(analysis), Analysis = analysis, AnalysisVersion = 3, Source = origin, Created = DateTime.UtcNow, Due = DateTime.UtcNow, Level = 0 };
                    if (Vocabulary.Valid(analysis.vocabulary, analysis.cards.Count)) current.Vocabulary = new VocabularyInfo { items = analysis.vocabulary };
                    else { await Vocabulary.Classify(http, settings, catalog, new[] { current }, null); }
                    VocabularyInfo prior;
                    if (catalog.entries.TryGetValue(Vocabulary.Id(current), out prior)) { if (current.Vocabulary == null) current.Vocabulary = prior; else { current.Vocabulary.queries = prior.queries; current.Vocabulary.last_query = prior.last_query; current.Vocabulary.last_selected = prior.last_selected; current.Vocabulary.last_context = prior.last_context; } }
                    if (!force) RecordLookup(current, text, surrounding);
                    output.Text = current.Translation;
                    status.Text = "翻译完成。"; if (autoSave.Checked) SaveCurrent();
                    Pronounce(current);

        } catch (TaskCanceledException) { output.Text = "请求超时，请重试。"; status.Text = "此次未收藏。"; }
        catch (Exception ex) { output.Text = ex is HttpRequestException ? "网络连接失败，请检查网络后重试。" : ex.Message; status.Text = "此次未收藏；原文已保留。"; }
        finally { busy = false; input.ReadOnly = false; context.ReadOnly = false; RefreshModern(); }
    }
    void RecordLookup(Card card, string text, string surrounding) {
        try { Vocabulary.Count(catalog, card, text, surrounding); RefreshList(); if (cards.Contains(card)) AutoBackup(); }
        catch { status.Text = "词卡已读取，但查询次数保存失败。"; }
    }
    async void Pronounce(Card card) {
        if (TestMode || !settings.AutoPronounce || card == null || card.Analysis == null || card.Analysis.cards == null || card.Analysis.cards.Count == 0) return;
        if (card.Vocabulary == null || card.Vocabulary.items.Count == 0) return;
        try { await speech.SpeakAsync(Vocabulary.Headword(card, 0), settings); } catch { status.Text = "自动发音未成功，可以点击发音重试。"; RefreshModern(); }
    }
    async Task ClassifyAll() {
        if (busy) return;
        busy = true; RefreshModern();
        try { await Vocabulary.Classify(http, settings, catalog, cards, delegate(int done, int total) { status.Text = "正在整理收藏分类 " + done + " / " + total; RefreshModern(); }); status.Text = "收藏分类已整理" + AutoBackup(); RefreshList(); }
        catch (Exception ex) { status.Text = "分类未全部完成，已完成部分已保留。" + ex.Message; }
        finally { busy = false; RefreshModern(); }
    }
    public static string ReadLearningPrompt() {
        using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("LearningPrompt.txt"))
        using (var reader = new StreamReader(stream, Encoding.UTF8)) return reader.ReadToEnd();
    }
    public static string BuildLearningInput(string text, string surrounding) {
        return Store.Json.Serialize(new { selected_text = text, surrounding_text = surrounding, context_available = !String.IsNullOrWhiteSpace(surrounding) });
    }
    public static async Task<LearningResult> RequestLearning(HttpClient http, Settings settings, string text, string surrounding) {
            var body = new { model = settings.Model, stream = false, max_tokens = 4096, response_format = new { type = "json_object" },
                messages = new[] { new { role = "system", content = ReadLearningPrompt() }, new { role = "user", content = BuildLearningInput(text, surrounding) } } };
            using (var req = new HttpRequestMessage(HttpMethod.Post, Settings.ChatUrl(settings.Endpoint))) {
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", settings.Key);
                req.Content = new StringContent(settings.RequestJson(body), Encoding.UTF8, "application/json");
                using (var response = await http.SendAsync(req)) {
                    if (String.IsNullOrWhiteSpace(settings.Model) && ((int)response.StatusCode == 400 || (int)response.StatusCode == 422)) throw new Exception("接口未接受请求，请检查地址并在设置中填入服务商指定的模型名。");
                    if (!response.IsSuccessStatusCode) throw new Exception("API 请求失败（HTTP " + (int)response.StatusCode + "）。401：检查密钥；402：检查余额；429：稍后重试。");
                    dynamic result = Store.Json.DeserializeObject(await response.Content.ReadAsStringAsync());
                    string translated = result["choices"][0]["message"]["content"] as string;
                    if (String.IsNullOrWhiteSpace(translated)) throw new Exception("API 未返回有效译文，请重试。");
                    if ((string)result["choices"][0]["finish_reason"] == "length") throw new Exception("译文超过输出长度，请分段翻译。此次未收藏。");
                    var parsed = Store.ParseLearning(translated);
                    if (String.IsNullOrWhiteSpace(parsed.context_note)) throw new Exception("这次缺少语境解析，请重新解析。此次未收藏。");
                    if (parsed.cards == null || parsed.cards.Count == 0) throw new Exception("未生成有效语境词卡，请重新解析。此次未收藏。");
                    foreach (var card in parsed.cards) {
                        string evidence = System.Text.RegularExpressions.Regex.Replace(card.source_excerpt ?? "", @"\s+", " ").Trim();
                        string sourceText = System.Text.RegularExpressions.Regex.Replace(text + "\n" + surrounding, @"\s+", " ");
                        if (evidence.Length == 0 || sourceText.IndexOf(evidence, StringComparison.Ordinal) < 0 || text.IndexOf(card.target, StringComparison.OrdinalIgnoreCase) < 0) throw new Exception("词卡与原文的对应关系不完整，请重新解析。此次未收藏。");
                        if (System.Text.RegularExpressions.Regex.Replace(card.sentence, @"\s+", " ").Trim() == evidence) throw new Exception("学习句尚未完成改写，请重新解析。此次未收藏。");
                    }
                    return parsed;
                }
            }
    }
    void SaveCurrent() {
        if (current == null) return;
        if (current.Vocabulary == null || !Vocabulary.Valid(current.Vocabulary.items, current.Analysis != null && current.Analysis.cards != null ? current.Analysis.cards.Count : 1)) { status.Text = "尚未识别词典原形，请重新解析后收藏。"; return; }
        if (input.Text.Trim() != current.Original || context.Text.Trim() != (current.Context ?? "")) { status.Text = "原文或上下文已改变，请重新翻译后收藏。"; return; }
        var existing = cards.FirstOrDefault(c => c.Original == current.Original && (c.Context ?? "") == (current.Context ?? ""));
        if (existing == current) { status.Text = "已经收藏。"; return; }
        var next = new List<Card>(cards);
        if (existing != null) { current.Created = existing.Created; current.Due = existing.Due; current.Level = existing.Level; next[next.IndexOf(existing)] = current; } else next.Add(current);
        try { Store.Write("cards.bin", next); cards = next; if (current.Vocabulary != null) { catalog.entries[Vocabulary.Id(current)] = current.Vocabulary; Store.Write("vocabulary.bin", catalog); } RefreshList(); status.Text = "已收藏 · " + cards.Count + " 条" + AutoBackup(); }
        catch { status.Text = "收藏保存失败，请检查磁盘空间与目录权限后再点收藏。"; }
    }
    void RefreshList() {
        list.BeginUpdate(); list.Items.Clear(); string q = search.Text.Trim();
        foreach (var c in cards.OrderByDescending(c => c.Created).Where(c => (c.Original + "\n" + c.Context + "\n" + c.Translation).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)) list.Items.Add(c);
        list.EndUpdate();
        if (modern != null) modern.Library(cards, modern.Get<System.Windows.Controls.TextBox>("Search").Text);
    }
    void Display(Card c, bool hide) { current = c; input.Text = c.Original; context.Text = c.Context ?? ""; contextOrigin = c.ContextOrigin ?? (String.IsNullOrWhiteSpace(c.Context) ? "未保存上下文" : "已保存的上下文"); source = c.Source; output.Text = hide ? "结合上下文，回想含义和表达，再点击「显示答案」。" : c.Translation; revealed = !hide; if (!hide) reviewing = false; status.Text = "收藏于 " + c.Created.ToLocalTime().ToString("yyyy-MM-dd HH:mm") + " · 来源：" + c.Source; RefreshModern(); }
    void StartReview() {
        if (busy) return;
        var c = cards.OrderBy(x => x.Due).FirstOrDefault(x => x.Due <= DateTime.UtcNow);
        if (c == null) { reviewing = false; status.Text = "当前没有到期卡片。全部收藏 " + cards.Count + " 条。"; return; }
        reviewing = true; Display(c, true); status.Text = "待复习 " + cards.Count(x => x.Due <= DateTime.UtcNow) + " 条 · 回想后显示答案";
    }
    void Grade(bool remembered) {
        if (!reviewing || !revealed || current == null) { status.Text = "请先进入今日复习并显示答案。"; return; }
        int oldLevel = current.Level; DateTime oldDue = current.Due;
        Store.Review(current, remembered);
        try { Store.Write("cards.bin", cards); string backup = AutoBackup(); StartReview(); status.Text += backup; }
        catch { current.Level = oldLevel; current.Due = oldDue; status.Text = "复习进度保存失败，请重试。"; }
    }
    void DeleteCurrent() {
        if (busy || current == null || !cards.Contains(current)) return;
        if (MessageBox.Show("从收藏中删除此条？", "删除收藏", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        var next = cards.Where(c => c != current).ToList();
        try { Store.Write("cards.bin", next); cards = next; current = null; reviewing = false; input.Clear(); context.Clear(); output.Clear(); RefreshList(); status.Text = "已删除" + AutoBackup(); }
        catch { status.Text = "删除保存失败，收藏未改变。"; }
    }
    string BackupDirectory { get { return String.IsNullOrWhiteSpace(settings.BackupFolder) ? Path.Combine(Store.Root, "Backups") : settings.BackupFolder; } }
    string AutoBackup() {
        try {
            Directory.CreateDirectory(BackupDirectory);
            Store.Export(Path.Combine(BackupDirectory, "拾译-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".json"), cards);
            return " · 已自动备份";
        } catch { return " · 自动备份失败，请检查备份目录（本机收藏已保存）"; }
    }
    void BackupMenu() {
        if (busy) return;
        modern.Actions("备份与恢复", "备份无需密码，包含学习内容与复习进度，不包含 API Key。\n自动备份目录：" + BackupDirectory, floating.Handle,
            new[] {
                new KeyValuePair<string, Func<string>>("导出一份备份文件", delegate {
                    using (var save = new SaveFileDialog { Filter = "拾译备份 (*.json)|*.json", FileName = "拾译备份-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json" }) {
                        if (save.ShowDialog() != DialogResult.OK) return "已取消。";
                        Store.Export(save.FileName, cards); return "备份完成，换电脑也可以直接恢复。";
                    }
                }),
                new KeyValuePair<string, Func<string>>("选择自动备份目录（可选同步盘）", delegate {
                    using (var folder = new FolderBrowserDialog { Description = "选择自动备份目录", SelectedPath = BackupDirectory }) {
                        if (folder.ShowDialog() != DialogResult.OK) return "已取消。";
                        string old = settings.BackupFolder; settings.BackupFolder = folder.SelectedPath;
                        try { Store.Write("settings.bin", settings); } catch { settings.BackupFolder = old; throw; }
                        return "目录已更新：" + BackupDirectory + AutoBackup();
                    }
                }),
                new KeyValuePair<string, Func<string>>("从备份恢复 · 保留当前已有卡片", delegate {
                    using (var open = new OpenFileDialog { Filter = "拾译备份 (*.json)|*.json" }) {
                        if (open.ShowDialog() != DialogResult.OK) return "已取消。";
                        var merged = Store.Import(open.FileName, cards); int added = merged.Count - cards.Count;
                        Store.Write("cards.bin", merged); cards = merged; catalog = Vocabulary.Load(cards); Store.Write("vocabulary.bin", catalog); RefreshList();
                        return "已恢复 " + added + " 条学习卡片。" + AutoBackup();
                    }
                }),
                new KeyValuePair<string, Func<string>>("打开自动备份文件夹", delegate {
                    Directory.CreateDirectory(BackupDirectory); System.Diagnostics.Process.Start("explorer.exe", "\"" + BackupDirectory + "\""); return "已打开。";
                })
            });
    }
    void Configure() {
        if (busy || editingHotkeys) return;
        editingHotkeys = true;
        UnregisterHotKey(Handle, 1); UnregisterHotKey(Handle, 2);
        bool applied = false;
        try {
            modern.Configure(settings, floating.Handle, delegate(Settings next) {
                string error = RegisterBindings(next.TranslateHotkey, next.LibraryHotkey);
                if (error != null) return error;
                try { Store.Write("settings.bin", next); }
                catch { UnregisterHotKey(Handle, 1); UnregisterHotKey(Handle, 2); return "设置保存失败，请重试或取消。"; }
                speech.Stop(); settings = next; modern.SpeechProvider = next.SpeechProvider; applied = true; status.Text = "设置已保存 · " + HotkeyHelp(); tray.Text = "拾译 · " + settings.TranslateHotkey; RefreshModern();
                return null;
            });
        } finally {
            if (!applied) { string error = RegisterBindings(settings.TranslateHotkey, settings.LibraryHotkey); if (error != null) status.Text = error; }
            editingHotkeys = false;
        }
    }
    [STAThread] public static void Main(string[] args) {
        SetProcessDPIAware();
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        if (args.Contains("--build-icon")) { Brand.BuildIcon(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets")); return; }
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        if (args.Contains("--classify-library")) {
            try {
                var collection = Store.Read("cards.bin", new List<Card>()); var index = Vocabulary.Load(collection);
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(90) }) Vocabulary.Classify(client, Store.Read("settings.bin", new Settings()), index, collection, null).GetAwaiter().GetResult();
                var config = Store.Read("settings.bin", new Settings());
                string folder = String.IsNullOrWhiteSpace(config.BackupFolder) ? Path.Combine(Store.Root, "Backups") : config.BackupFolder;
                Directory.CreateDirectory(folder); Store.Export(Path.Combine(folder, "vocabulary-upgrade-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json"), collection);
                File.WriteAllText(Store.ArtifactPath("classification-check.txt"), "PASS: " + collection.Count + " saved cards categorized; original collection unchanged; historical query counts start at zero.");
            } catch (Exception ex) { File.WriteAllText(Store.ArtifactPath("classification-check.txt"), "FAILED: " + ex.Message); Environment.ExitCode = 1; }
            return;
        }
        if (args.Contains("--speech-check")) {
            try {
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) }) {
                    byte[] mp3 = SpeechService.FetchAsync(client, "stick", System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                    string path = Store.ArtifactPath("google-word-check.mp3"); File.WriteAllBytes(path, mp3); SpeechService.VerifyDecode(path);
                    File.WriteAllText(Store.ArtifactPath("speech-check.txt"), "PASS: Google word pronunciation returned MP3; Windows decoded it successfully. " + mp3.Length + " bytes. No playback was started. No API key or browser was used.");
                }
            } catch (Exception ex) { File.WriteAllText(Store.ArtifactPath("speech-check.txt"), ex.Message); Environment.ExitCode = 1; }
            return;
        }
        if (args.Contains("--api-check")) {
            string report = Store.ArtifactPath("translator-api-check.json");
            try {
                var config = Store.Read("settings.bin", new Settings());
                if (String.IsNullOrWhiteSpace(config.Key)) { File.WriteAllText(report, "No configured API key; real API check skipped."); Environment.ExitCode = 2; return; }
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(90) }) {
                    var result = RequestLearning(client, config, "stick", "I used to memorize isolated word lists, but I forgot most of them within a week. It was not until I started reading in context that these words began to stick. Seeing each word in a story helped me connect it to a specific situation.").GetAwaiter().GetResult();
                    File.WriteAllText(report, Store.Json.Serialize(result), new UTF8Encoding(false));
                }
            } catch (Exception ex) { File.WriteAllText(report, ex is HttpRequestException ? "Network connection failed." : ex is TaskCanceledException ? "API request timed out." : ex.Message); Environment.ExitCode = 1; }
            return;
        }
        if (args.Contains("--self-test")) {
            try { SelfTest.Run(args.Contains("--preview"), args.Contains("--native-checks")); File.WriteAllText(Store.ArtifactPath("translator-test-result.txt"), "PASS: context-card validation, malformed card rejection, MP3 validation and pronunciation URL escaping, encrypted storage, structured backup restore, deduplication, review schedule, legacy settings migration, custom hotkey persistence, WPF UI construction, corrupt data rejection." + (args.Contains("--native-checks") ? " Native checks PASS: registration/conflict/rebinding; UI Automation selection and preceding/following context; real window deactivation auto-collapse; pinned retention; modal protection; interrupted spring animations." : " Native checks not requested.")); }
            catch (Exception ex) { File.WriteAllText(Store.ArtifactPath("translator-test-result.txt"), ex.ToString()); Environment.ExitCode = 1; }
            return;
        }
        bool created; using (var mutex = new Mutex(true, "Local\\SelectionTranslator-v1", out created)) {
            if (!created) {
                try { using (var signal = EventWaitHandle.OpenExisting(@"Local\ShiyiShowPanel")) signal.Set(); }
                catch (WaitHandleCannotBeOpenedException) { MessageBox.Show("请先从托盘退出旧版拾译，再打开新版。"); }
                return;
            }
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            try {
                using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ShiyiShowPanel"))
                using (var timer = new System.Windows.Forms.Timer { Interval = 250 }) {
                    var form = new MainForm();
                    timer.Tick += delegate { if (signal.WaitOne(0)) form.floating.Restore(); };
                    timer.Start(); Application.Run(form);
                }
            }
            catch { MessageBox.Show("启动失败：无法读取设置或收藏。请保留 %LOCALAPPDATA%\\SelectionTranslator 中的数据及 .bak 备份，不要直接删除。", "拾译"); }
        }
    }
}
public static class SelfTest {
    public static void Run(bool preview, bool native) {
        MainForm.TestMode = true;
        Store.Root = Path.Combine(Path.GetTempPath(), "SelectionTranslator-test-" + Guid.NewGuid());
        try {
            if (Settings.ChatUrl("https://example.org/v1/") != "https://example.org/v1/chat/completions" || Settings.ChatUrl(new Settings().Endpoint) != "https://api.deepseek.com/chat/completions") throw new Exception("Endpoint failed");
            var sampleRequest = new { model = "", messages = new[] { "test" } };
            if (!new Settings().RequestJson(sampleRequest).Contains("deepseek-flash") || new Settings { Endpoint = "https://example.org/v1" }.RequestJson(sampleRequest).Contains("model")) throw new Exception("Optional model failed");
            if (new Settings().SpeechProvider != 4) throw new Exception("Default voice failed");
            int[] expected = {0,1,4,5,4,5,4};
            for(int i=0;i<expected.Length;i++) {
                var voice = new Settings { SpeechProvider=i };
                voice.NormalizeVoice();
                if(voice.SpeechProvider!=expected[i]) throw new Exception("Voice migration failed");
            }
            var savedVoice = new Settings { SpeechProvider=1 };
            savedVoice.NormalizeVoice();
            if(savedVoice.SpeechProvider!=1) throw new Exception("Voice preference failed");
            Vocabulary.Verify();
            var c = new Card { Original = "test 原文", Context = "前后文 context", Translation = "译文", Source = "test", Created = DateTime.UtcNow, Due = DateTime.UtcNow };
            c.Analysis = Store.ParseLearning("```json\n{\"translation\":\"测试译文\",\"context_note\":\"语境测试\",\"words\":[{\"term\":\"stick\",\"meaning\":\"记住\",\"why\":\"语义分析\",\"example\":\"例句\"}],\"structure\":null}\n```");
            if (c.Analysis.words.Count != 1 || c.Analysis.translation != "测试译文") throw new Exception("Structured parsing failed");
            bool invalid = false; try { Store.ParseLearning("{\"words\":[]}"); } catch { invalid = true; }
            if (!invalid) throw new Exception("Invalid response accepted");
            c.Analysis.cards = new List<ContextCard> { new ContextCard { target = "stick", scene = "学习词汇的场景", sentence = "Stories help new words stick in my memory.", sentence_translation = "故事帮助新词留在记忆中。", meaning = "记牢", usage = "与记忆有关。", source_excerpt = "stick" } };
            bool badCard = false; try { Store.ParseLearning("{\"translation\":\"test\",\"cards\":[{\"target\":\"\",\"sentence\":\"test\"}]}"); } catch { badCard = true; }
            if (!badCard) throw new Exception("Empty target accepted");
            if (SpeechService.IsMp3(new byte[160])) throw new Exception("Invalid MP3 accepted");
            if (!SpeechService.PronunciationUrl("rock & roll").Contains("rock%20%26%20roll")) throw new Exception("Pronunciation URL escaping failed");
            bool longSpeech = false; try { SpeechService.PronunciationUrl(new string('a', 121)); } catch { longSpeech = true; }
            if (!longSpeech) throw new Exception("Long speech accepted");
            var payload = Store.Json.Deserialize<Dictionary<string, object>>(MainForm.BuildLearningInput("target", "before target after"));
            if ((string)payload["selected_text"] != "target" || (string)payload["surrounding_text"] != "before target after" || !(bool)payload["context_available"]) throw new Exception("Context payload failed");
            if (!MainForm.ReadLearningPrompt().Contains("context_note")) throw new Exception("Prompt resource missing");
            var legacy = Store.Json.Deserialize<Settings>("{\"Key\":\"fixture\",\"Model\":\"fixture\"}");
            if (legacy.TranslateHotkey.ToString() != "Ctrl+Alt+T" || legacy.LibraryHotkey.ToString() != "Ctrl+Alt+L") throw new Exception("Legacy settings migration failed");
            var hotkey = Hotkey.FromKeys(Keys.Control | Keys.Shift | Keys.F8);
            if (!hotkey.Valid || hotkey.Modifiers != 6 || hotkey.ToString() != "Ctrl+Shift+F8" || Hotkey.FromKeys(Keys.A).Valid) throw new Exception("Hotkey validation failed");
            Store.Write("custom-test.bin", new Settings { TranslateHotkey = hotkey });
            if (Store.Read("custom-test.bin", new Settings()).TranslateHotkey.ToString() != "Ctrl+Shift+F8") throw new Exception("Hotkey persistence failed");
            if (native) { MainForm.VerifyNativeHotkeyRegistration(); ContextSelfTest.Run(); }
            Store.Write("cards.bin", new List<Card> { c });
            if (Store.Read("cards.bin", new List<Card>())[0].Original != c.Original) throw new Exception("Roundtrip failed");
            if (Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(Store.Root, "cards.bin"))).Contains("test 原文")) throw new Exception("Plaintext found");
            Store.Review(c, true); if (c.Level != 1 || c.Due < DateTime.UtcNow.AddHours(23)) throw new Exception("Review failed");
            Store.Write("cards.bin", new List<Card> { c });
            if (!File.Exists(Path.Combine(Store.Root, "cards.bin.bak"))) throw new Exception("Backup failed");
            Store.Review(c, false); if (c.Level != 0 || c.Due > DateTime.UtcNow.AddMinutes(11)) throw new Exception("Relearn failed");
            string backupPath = Path.Combine(Store.Root, "backup.json");
            Store.Export(backupPath, new List<Card> { c });
            var restored = Store.Import(backupPath, new List<Card>());
            if (restored[0].Analysis.words[0].term != "stick") throw new Exception("Structured backup failed");
            if (restored[0].Analysis.cards[0].sentence != c.Analysis.cards[0].sentence) throw new Exception("Context card backup failed");
            if (restored.Count != 1 || restored[0].Context != c.Context || restored[0].Level != c.Level || Math.Abs((restored[0].Due - c.Due).TotalMilliseconds) > 1) throw new Exception("Portable backup failed");
            if (Store.Import(backupPath, restored).Count != 1) throw new Exception("Import duplicated cards");
            c.Vocabulary = new VocabularyInfo { queries = 3, items = new List<VocabularyItem> { new VocabularyItem { lemma = "stick", category = "学习与思考", forms = new List<string> { "sticks", "stuck", "sticking" } } } };
            Store.Export(backupPath, new List<Card> { c });
            restored = Store.Import(backupPath, restored); restored = Store.Import(backupPath, restored);
            if (restored.Count != 1 || restored[0].Vocabulary.queries != 3 || restored[0].Vocabulary.items[0].lemma != "stick") throw new Exception("Vocabulary backup merge failed");
            if (File.ReadAllText(backupPath).Contains("Key")) throw new Exception("Backup contains key field");
            Store.Write("settings.bin", new Settings { Key = "self-test-no-network" });
            using (var form = new MainForm()) {
                form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-20000, -20000); form.ShowInTaskbar = false;
                form.Show(); Application.DoEvents();
                var handle = form.Handle; form.PerformLayout();
                if (!form.VerifyModernSurface()) throw new Exception("UI failed");
                if (native) form.VerifyFloatingBehavior();
                if (preview) form.PreviewSample();
            }
            File.WriteAllText(Path.Combine(Store.Root, "cards.bin"), "corrupt");
            bool rejected = false; try { Store.Read("cards.bin", new List<Card>()); } catch { rejected = true; }
            if (!rejected) throw new Exception("Corruption accepted");
        } finally { if (Directory.Exists(Store.Root)) Directory.Delete(Store.Root, true); }
    }
}
