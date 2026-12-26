using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Windows.Documents;

public class WordNote { public string term, meaning, why, example; }
public class SentenceNote { public string pattern, explanation; }
public class ContextCard { public string target, scene, sentence, sentence_translation, meaning, usage, source_excerpt; }
public class LearningResult { public List<VocabularyItem> vocabulary; public string translation, context_note, uncertainty; public List<WordNote> words; public SentenceNote structure; public List<ContextCard> cards; }
public class LibraryRow {
    public Card Card;
    public string Title { get { return Vocabulary.Title(Card); } }
    public string Subtitle { get { return Vocabulary.Label(Card) + " · 查询 " + (Card.Vocabulary == null ? 0 : Card.Vocabulary.queries) + " 次"; } }
}
public class ModernUi {
    public System.Windows.Controls.Grid Root;
    public bool Syncing;
    public int SpeechProvider;
    static readonly int[] VoiceIds = { 4, 5, 0 };
    static readonly string[] Providers = { "真人 / Bella", "真人 / Jasper", "Windows 本机离线" };

    public Action<string> Speak;
    public Action StopSpeech;
    public int ModalDepth;
    Card renderedCard;
    public ModernUi() {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Modern.xaml")) Root = (Grid)XamlReader.Load(stream);
        Get<ComboBox>("CategoryFilter").ItemsSource = new[] { "全部分类", "待分类" }.Concat(Vocabulary.Categories).ToList();
        Get<ComboBox>("CategoryFilter").SelectedIndex = 0;
    }
    public T Get<T>(string name) where T : class { return Root.FindName(name) as T; }
    public void Click(string name, Action action) { Get<Button>(name).Click += delegate { action(); }; }
    public Window Dialog(string title, UIElement content, IntPtr owner, double width, double height) {
        var window = new Window { Title = title, Content = content, Width = width, Height = height, Background = Color("#F7F5F1"), FontFamily = new FontFamily("Microsoft YaHei UI"), FontSize = 13, Foreground = Color("#141210"), WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Resources = Root.Resources };
        new System.Windows.Interop.WindowInteropHelper(window).Owner = owner;
        window.Loaded += delegate { ModalDepth++; };
        window.Closed += delegate { ModalDepth = Math.Max(0, ModalDepth - 1); };
        return window;
    }
    public void Configure(Settings initial, IntPtr owner, Func<Settings, string> save) {
        var panel = new StackPanel { Margin = new Thickness(30, 22, 30, 22) };
        panel.Children.Add(Block("按你的习惯使用", 23, "#141210"));
        panel.Children.Add(Block("支持多种大模型", 12, "#6B6259"));
        panel.Children.Add(Block("接口地址 · Base URL", 12, "#6B6259"));
        var endpoint = new TextBox { Text = initial.Endpoint, Background = Color("#F7F5F1"), Padding = new Thickness(10) };
        panel.Children.Add(endpoint);
        panel.Children.Add(Block("API Key", 12, "#6B6259"));
        var key = new PasswordBox { Password = initial.Key, Padding = new Thickness(10), BorderThickness = new Thickness(0), Background = Color("#F7F5F1") }; panel.Children.Add(key);
        endpoint.TextChanged += delegate { if (key.Password == initial.Key) key.Clear(); };
        panel.Children.Add(Block("模型名称 · 服务有默认模型时可留空", 12, "#6B6259"));
        var model = new TextBox { Text = initial.Model, Background = Color("#F7F5F1"), Padding = new Thickness(10) }; panel.Children.Add(model);
        panel.Children.Add(Block("快捷键 · 点击输入框后，直接按组合键", 12, "#6B6259"));
        var translate = BindingBox(initial.TranslateHotkey); var library = BindingBox(initial.LibraryHotkey);
        panel.Children.Add(Block("选中翻译", 11, "#6B6259")); panel.Children.Add(translate);
        panel.Children.Add(Block("打开收藏", 11, "#6B6259")); panel.Children.Add(library);
        var provider = new ComboBox { ItemsSource = Providers, SelectedIndex = Array.IndexOf(VoiceIds, initial.SpeechProvider), Padding = new Thickness(8,4,8,4), Margin = new Thickness(0,8,0,0) };
        panel.Children.Add(Block("真人录音优先 · 合成备用音色",12,"#6B6259"));
        panel.Children.Add(provider);
        var british=new CheckBox {Content="优先英音（默认优先美音）",IsChecked=initial.British,Margin=new Thickness(0,6,0,6)};
        var expand=new CheckBox {Content="联网扩充真人发音 · 向 Hugging Face 请求录音编号",IsChecked=initial.ExpandVoice};
        panel.Children.Add(british); panel.Children.Add(expand);
        var credits=new Button {Content="录音来源与许可",Padding=new Thickness(10,5,10,5),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,8,0,0)};
        credits.Click += delegate {
            var file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"voice","RECORDINGS.txt");
            if(File.Exists(file))System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("notepad.exe","\""+file+"\"") {UseShellExecute=false});
        };
        panel.Children.Add(credits);

        var listen = new Button { Content = "试听", Padding = new Thickness(13,6,13,6), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0,8,0,0) };
        panel.Children.Add(listen);
        var preview = new SpeechService();
        var pronounce = new CheckBox { Content = "查词后自动发音", IsChecked = initial.AutoPronounce, Margin = new Thickness(0, 12, 0, 4) }; panel.Children.Add(pronounce);
        var notice = Block("Ctrl / Alt（可加 Shift）搭配字母、数字或 F1–F24。", 11, "#6B6259"); notice.MinHeight = 43; panel.Children.Add(notice);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) }; panel.Children.Add(buttons);
        var defaults = new Button { Content = "恢复默认快捷键", Margin = new Thickness(0, 0, 12, 0) }; buttons.Children.Add(defaults);
        defaults.Click += delegate { translate.Tag = new Hotkey(); translate.Text = translate.Tag.ToString(); library.Tag = new Hotkey { Key = (uint)System.Windows.Forms.Keys.L }; library.Text = library.Tag.ToString(); };
        var cancel = new Button { Content = "取消", Margin = new Thickness(0, 0, 12, 0), IsCancel = true }; buttons.Children.Add(cancel);
        var apply = new Button { Content = "保存设置", Background = Color("#141210"), Foreground = Color("#F7F5F1") }; buttons.Children.Add(apply);
        var window = Dialog("拾译 · 设置", new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, owner, 600, Math.Min(772, SystemParameters.WorkArea.Height - 12));
        window.Closed += delegate { preview.Dispose(); };
        preview.Status += delegate(string msg) { notice.Text = msg; };
        listen.Click += async delegate {
            await preview.SpeakAsync("laboratory", new Settings { British=british.IsChecked==true, ExpandVoice=expand.IsChecked==true, SpeechProvider = VoiceIds[provider.SelectedIndex] });
            notice.BringIntoView();
        };
        cancel.Click += delegate { window.Close(); };
        apply.Click += delegate {

            try { Settings.ChatUrl(endpoint.Text); } catch (ArgumentException ex) { notice.Text = ex.Message; return; }
            var next = new Settings { British=british.IsChecked==true, ExpandVoice=expand.IsChecked==true, SpeechProvider = VoiceIds[provider.SelectedIndex], Endpoint = endpoint.Text.Trim(), AutoPronounce = pronounce.IsChecked == true, Key = key.Password.Trim(), Model = model.Text.Trim(), BackupFolder = initial.BackupFolder, TranslateHotkey = (Hotkey)translate.Tag, LibraryHotkey = (Hotkey)library.Tag };
            string error = save(next); if (error == null) window.Close(); else notice.Text = error;
        };
        window.ShowDialog();
    }
    static TextBox BindingBox(Hotkey binding) {
        var box = new TextBox { Text = binding.ToString(), Tag = binding, IsReadOnly = true, Background = Color("#F7F5F1"), Padding = new Thickness(10) };
        box.PreviewKeyDown += delegate(object sender, System.Windows.Input.KeyEventArgs e) {
            var key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
            uint mods = (uint)System.Windows.Input.Keyboard.Modifiers;
            var next = new Hotkey { Key = (uint)System.Windows.Input.KeyInterop.VirtualKeyFromKey(key), Modifiers = mods };
            e.Handled = true;
            if (next.Valid) { box.Tag = next; box.Text = next.ToString(); }
        };
        return box;
    }
    public void Actions(string title, string description, IntPtr owner, IEnumerable<KeyValuePair<string, Func<string>>> actions) {
        var panel = new StackPanel { Margin = new Thickness(28, 20, 28, 20) };
        panel.Children.Add(Block(title, 23, "#141210")); panel.Children.Add(Block(description, 12, "#6B6259"));
        var notice = Block("", 12, "#141210"); notice.Margin = new Thickness(0, 18, 0, 0);
        foreach (var action in actions) {
            var button = new Button { Content = action.Key, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0), Background = Color("#F7F5F1") };
            var callback = action.Value;
            button.Click += delegate { try { notice.Text = callback(); } catch { notice.Text = "操作未完成，请检查文件与目录权限后重试。"; } };
            panel.Children.Add(button);
        }
        panel.Children.Add(notice);
        Dialog(title, panel, owner, 620, 490).ShowDialog();
    }
    public void Text(string name, string text) { var block = Get<TextBlock>(name); if (block != null) block.Text = text ?? ""; else { var box = Get<TextBox>(name); if (box.Text != (text ?? "")) box.Text = text ?? ""; } }
    public void Library(List<Card> cards, string query) {
        Get<TextBlock>("Count").Text = "我的收藏  ·  " + cards.Count;
        string category = Get<ComboBox>("CategoryFilter").SelectedItem as string;
        Get<ListBox>("Library").ItemsSource = cards.OrderByDescending(c => c.Created).Where(c => (category == null || category == "全部分类" || Vocabulary.Label(c).Split(new[] { " · " }, StringSplitOptions.None).Contains(category)) && (c.Original + "\n" + c.Context + "\n" + c.Translation + "\n" + Vocabulary.SearchText(c)).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).Select(c => new LibraryRow { Card = c }).ToList();
    }
    static Brush Color(string color) { return (Brush)new BrushConverter().ConvertFromString(color); }
    static TextBlock Block(string text, double size, string color) { return new TextBlock { Text = text ?? "", FontSize = size, Foreground = Color(color), TextWrapping = TextWrapping.Wrap, LineHeight = size * 1.65, Margin = new Thickness(0, 3, 0, 3) }; }
    static Border Panel(UIElement child) { return new Border { Child = child, Background = Color("#F7F5F1"), CornerRadius = new CornerRadius(12), Padding = new Thickness(17, 13, 17, 13), Margin = new Thickness(0, 0, 0, 10), BorderBrush = Color("#F7F5F1"), BorderThickness = new Thickness(1) }; }
    public void Render(Card card, string fallback, bool review, bool hidden) {
        bool changedCard = renderedCard != card; renderedCard = card;
        var learning = Get<StackPanel>("Learning"); learning.Children.Clear();
        var deck = Get<StackPanel>("StudyDeck"); deck.Children.Clear();
        Get<StackPanel>("ContextReadingPanel").Visibility = Visibility.Collapsed;
        Get<StackPanel>("ReviewActions").Visibility = review ? Visibility.Visible : Visibility.Collapsed;
        Get<Button>("RememberButton").IsEnabled = Get<Button>("AgainButton").IsEnabled = review && !hidden;
        Text("Heading", review ? "回想，再确认" : "语境与词义");
        var result = card == null ? null : card.Analysis;
        bool hasCards = result != null && result.cards != null && result.cards.Count > 0;
        Get<Border>("SourceCard").Visibility = hidden && hasCards ? Visibility.Collapsed : Visibility.Visible;
        Get<StackPanel>("LegacyExplanation").Visibility = hasCards ? Visibility.Collapsed : Visibility.Visible;
        if (hasCards) {
            Text("Heading", review ? "放回语境，试着回想" : "语境词卡");
            if (changedCard) Get<Expander>("SourceSection").IsExpanded = false;
            RenderCards(result.cards, review, hidden);
            if (!String.IsNullOrWhiteSpace(result.uncertainty)) learning.Children.Add(Block(result.uncertainty, 12, "#9A7B4F"));
            return;
        }
        Get<Expander>("SourceSection").IsExpanded = true;
        if (hidden) { Text("Translation", "试着说出这句话的意思，再想想关键表达。准备好后显示答案。"); return; }
        if (result == null) {
            if (card == null) Text("Translation", String.IsNullOrWhiteSpace(fallback) ? "选中一句或一段文字，读懂它在这里的意思。" : fallback);
            else {
                Text("Translation", "这是旧版收藏，点击「重新解析」生成分层讲解。");
                var old = new Expander { Header = "查看原来的完整内容", Content = Block(card.Translation, 14, "#6B6259") }; learning.Children.Add(Panel(old));
            }
            return;
        }
        Text("Translation", result.translation);
        if (!String.IsNullOrWhiteSpace(result.context_note)) { Text("ContextReading", result.context_note); Get<StackPanel>("ContextReadingPanel").Visibility = Visibility.Visible; }
        if (result.words != null && result.words.Count > 0) {
            learning.Children.Add(Block("再看词语：它在这里为什么这样用", 12, "#6B6259"));
            foreach (var note in result.words.Take(3)) {
                var content = new StackPanel();
                var header = new StackPanel(); header.Children.Add(Block(note.term, 17, "#141210")); header.Children.Add(Block(note.meaning, 13, "#6B6259"));
                var details = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
                if (!String.IsNullOrWhiteSpace(note.why)) details.Children.Add(Block(note.why, 14, "#6B6259"));
                if (!String.IsNullOrWhiteSpace(note.example)) { details.Children.Add(Block("迁移例句", 10, "#6B6259")); details.Children.Add(Block(note.example, 14, "#141210")); }
                content.Children.Add(new Expander { Header = header, Content = details, IsExpanded = false }); learning.Children.Add(Panel(content));
            }
        }
        if (result.structure != null && !String.IsNullOrWhiteSpace(result.structure.explanation)) {
            var details = new StackPanel(); details.Children.Add(Block(result.structure.pattern, 16, "#141210")); details.Children.Add(Block(result.structure.explanation, 14, "#6B6259"));
            learning.Children.Add(Panel(new Expander { Header = "需要时再看句子结构", Content = details, IsExpanded = false }));
        }
        if (!String.IsNullOrWhiteSpace(result.uncertainty)) learning.Children.Add(Block(result.uncertainty, 12, "#9A7B4F"));
    }
    Button AudioButton(string label, string text, bool enabled) {
        var button = new Button { Content = label, Padding = new Thickness(11, 7, 11, 7), Margin = new Thickness(0, 0, 8, 0), Background = Color("#E8E3DB"), Foreground = Color("#141210"), IsEnabled = enabled, ToolTip = Providers[Array.IndexOf(VoiceIds, SpeechProvider)] };
        button.Click += delegate { if (Speak != null) Speak(text); }; return button;
    }
    void RenderCards(List<ContextCard> cards, bool review, bool hidden) {
        var deck = Get<StackPanel>("StudyDeck"); int number = 0;
        foreach (var card in cards.Take(2)) {
            var content = new StackPanel();
            content.Children.Add(Block("语境词卡  " + (++number).ToString("00") + "   ·   基于原文语境改写", 10, "#6B6259"));
            string headword = Vocabulary.Headword(renderedCard, number - 1);
            content.Children.Add(Block(hidden ? "回想空格里的表达" : headword, 25, "#141210"));
            if (!hidden) {
                var meaning = Block(card.meaning, 21, "#141210");
                meaning.FontWeight = FontWeights.SemiBold;
                content.Children.Add(new Border { Child = meaning, BorderBrush = Color("#9A7B4F"), BorderThickness = new Thickness(3,0,0,0), Padding = new Thickness(12,0,0,0), Margin = new Thickness(0,6,0,8) });
            }
            if (!hidden && !String.Equals(headword, card.target, StringComparison.OrdinalIgnoreCase)) content.Children.Add(Block("原文词形 " + card.target + " → " + headword, 12, "#141210"));
            if (!hidden && renderedCard != null && renderedCard.Vocabulary != null) {
                var info = renderedCard.Vocabulary; var word = info.items.ElementAtOrDefault(number - 1);
                content.Children.Add(Block((word == null ? "待分类" : word.category) + "   ·   查询 " + info.queries + " 次", 11, "#6B6259"));
                if (!String.IsNullOrEmpty(info.last_selected) && !String.Equals(info.last_selected, card.target, StringComparison.OrdinalIgnoreCase)) content.Children.Add(Block("本次选中 " + info.last_selected + " → " + (word == null ? card.target : word.lemma), 12, "#141210"));
                if (!String.IsNullOrEmpty(info.last_context) && info.last_context != renderedCard.Context) content.Children.Add(new Expander { Header = "本次阅读语境 · 词义一致，复用下方学习卡", Content = Block(info.last_context, 12, "#6B6259") });
            }
            var sentence = Block("", 20, "#141210"); sentence.Margin = new Thickness(0, 15, 0, 16);
            int offset = 0, at;
            while ((at = card.sentence.IndexOf(card.target, offset, StringComparison.OrdinalIgnoreCase)) >= 0) {
                sentence.Inlines.Add(new Run(card.sentence.Substring(offset, at - offset)));
                sentence.Inlines.Add(new Run(hidden ? "______" : card.sentence.Substring(at, card.target.Length)) { Foreground = Color("#141210"), Background = Color("#E8E3DB"), FontWeight = FontWeights.SemiBold });
                offset = at + card.target.Length;
            }
            sentence.Inlines.Add(new Run(card.sentence.Substring(offset))); content.Children.Add(sentence);
            var playback = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 13) };
            playback.Children.Add(AudioButton("发音", headword, !hidden && headword != "待识别原形"));
            playback.Children.Add(new TextBlock { Text = Providers[Array.IndexOf(VoiceIds, SpeechProvider)], FontSize = 10, Foreground = Color("#6B6259"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            var stop = new Button { Content = "停止", Padding = new Thickness(9, 7, 9, 7), Background = Brushes.Transparent, Foreground = Color("#6B6259") }; stop.Click += delegate { if (StopSpeech != null) StopSpeech(); }; playback.Children.Add(stop); content.Children.Add(playback);
            var answer = new StackPanel { Visibility = hidden ? Visibility.Collapsed : Visibility.Visible, Margin = new Thickness(0, 9, 0, 0) };
            answer.Children.Add(Block(card.sentence_translation, 15, "#6B6259"));
            answer.Children.Add(Block(card.usage, 13, "#6B6259"));
            answer.Children.Add(new Expander { Header = "对照原句", Content = Block(card.source_excerpt, 13, "#6B6259") });
            if (!review) {
                var flip = new Button { Content = "收起译文与用法", Background = Brushes.Transparent, Foreground = Color("#141210"), Padding = new Thickness(0, 7, 0, 7), HorizontalAlignment = HorizontalAlignment.Left };
                flip.Click += delegate { bool show = answer.Visibility != Visibility.Visible; answer.Visibility = show ? Visibility.Visible : Visibility.Collapsed; flip.Content = show ? "收起译文与用法" : "展开译文与用法"; if (show && SystemParameters.ClientAreaAnimation) { answer.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150))); } };
                content.Children.Add(flip);
            }
            content.Children.Add(answer); deck.Children.Add(Panel(content));
        }
    }
    public void Preview(string path) {
        Root.UpdateLayout(); var image = new RenderTargetBitmap((int)Root.ActualWidth, (int)Root.ActualHeight, 96, 96, PixelFormats.Pbgra32); image.Render(Root);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using (var stream = File.Create(path)) encoder.Save(stream);
    }
}
