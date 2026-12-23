using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;

public sealed class SpeechService : IDisposable {
    readonly HttpClient client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
    readonly Dictionary<string, byte[]> cache = new Dictionary<string, byte[]>();
    CancellationTokenSource request;
    MediaPlayer playing;
    string temporaryAudio;
    int generation;
    public event Action<string> Status;
    void Report(string text) { if (Status != null) Status(text); }
    dynamic localVoice;
    public void Stop() {
        if (localVoice != null) { try { localVoice.Speak("", 3); } catch { } }
        generation++;
        if (request != null) { request.Cancel(); request.Dispose(); request = null; }
        if (playing != null) { playing.Close(); playing = null; }
        DeleteAudio();
    }
    void DeleteAudio() { if (temporaryAudio == null) return; try { File.Delete(temporaryAudio); } catch { } temporaryAudio = null; }
    public static string PronunciationUrl(string text) {
        text = (text ?? "").Trim();
        if (text.Length == 0 || text.Length > 120 || text.Split(new[] { ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length > 12) throw new Exception("发音只用于目标单词或短语，不朗读整句。");
        string language = System.Text.RegularExpressions.Regex.IsMatch(text, @"[\u3400-\u9fff]") ? "zh-CN" : "en";
        return "https://translate.google.com/translate_tts?ie=UTF-8&client=tw-ob&tl=" + language + "&q=" + Uri.EscapeDataString(text);
    }
    public static bool IsMp3(byte[] data) {
        if (data == null || data.Length < 100) return false;
        if (data[0] == (byte)'I' && data[1] == (byte)'D' && data[2] == (byte)'3') return true;
        return data[0] == 0xff && (data[1] & 0xe0) == 0xe0 && (data[1] & 0x06) != 0 && (data[2] & 0xf0) != 0xf0;
    }
    public static async Task<byte[]> FetchAsync(HttpClient client, string text, CancellationToken token, int provider = 1) {
        string source = provider == 1 ? "Google" : "有道词典";
        string url = PronunciationUrl(text);
        if(provider == 4 || provider == 5) {
            if (!System.Text.RegularExpressions.Regex.IsMatch(text, @"^[A-Za-z][A-Za-z'’ -]*$")) throw new Exception("有道词典仅用于英语单词或短语，请切换发音来源。");
            url = "https://dict.youdao.com/dictvoice?audio=" + Uri.EscapeDataString(text) + "&type=" + (provider == 4 ? "2" : "1");
        }
        using (var message = new HttpRequestMessage(HttpMethod.Get, url)) {
            message.Headers.UserAgent.ParseAdd("Mozilla/5.0");
            using (var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token)) {
                if (!response.IsSuccessStatusCode) throw new Exception(source + " 发音暂不可用（HTTP " + (int)response.StatusCode + "）。请稍后重试。");
                var type = response.Content.Headers.ContentType;
                if (type == null || !type.MediaType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase)) throw new Exception(source + " 未返回音频，请检查网络后重试。");
                using (var input = await response.Content.ReadAsStreamAsync()) using (var output = new MemoryStream()) {
                    byte[] buffer = new byte[8192]; int count;
                    while ((count = await input.ReadAsync(buffer, 0, buffer.Length, token)) != 0) { output.Write(buffer, 0, count); if (output.Length > 1024 * 1024) throw new Exception("发音数据过大，未播放。"); }
                    var bytes = output.ToArray(); if (!IsMp3(bytes)) throw new Exception("收到的发音数据无效，未播放。"); return bytes;
                }
            }
        }
    }
    public async Task SpeakAsync(string text, Settings config) {
        bool online = config.SpeechProvider != 0, yd = config.SpeechProvider >= 2;
        string source = yd ? "有道" : "Google";
        Stop(); int ticket = generation;
        if (!online) {
            try {
                if (localVoice == null) localVoice = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice", true));
                bool zh = System.Text.RegularExpressions.Regex.IsMatch(text, @"[一-鿿]");
                dynamic voices = localVoice.GetVoices("", "");
                for (int i=0; i < voices.Count; i++) {
                    dynamic voice = voices.Item(i);
                    string language = voice.GetAttribute("Language");
                    if ((Convert.ToInt32(language.Split(';')[0],16) & 1023) != (zh ? 4 : 9)) continue;
                    localVoice.Voice = voice; localVoice.Speak(text, 19);
                    Report("本机离线发音 · " + voice.GetDescription()); return;
                }
                Report("未安装对应语言的 Windows 语音包，请安装后重试或选择在线发音。");
            } catch { Report("本机朗读不可用，请检查 Windows 语音包或切换发音方式。"); }
            return;
        }
        var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20)); request = cancellation;
        try {
            PronunciationUrl(text);
            string cacheKey = config.SpeechProvider + ":" + text;
            Report("正在获取" + source + "发音…");
            byte[] bytes;
            if (yd || !cache.TryGetValue(cacheKey, out bytes)) {
                bytes = await FetchAsync(client, text, cancellation.Token, config.SpeechProvider);
                if (ticket != generation) return;
                if (!yd) { if (cache.Count >= 40) cache.Clear(); cache[cacheKey] = bytes; }
            }
            if (ticket != generation) return;
            // MediaPlayer decodes MP3 through Windows; no browser or speech-model key is used.
            temporaryAudio = Path.Combine(Path.GetTempPath(), "ShiyiWord-" + Guid.NewGuid().ToString("N") + ".mp3");
            File.WriteAllBytes(temporaryAudio, bytes);
            var player = new MediaPlayer(); playing = player;
            player.MediaOpened += delegate { if (ticket == generation) { Report(source + " · 正在播放"); player.Play(); } };
            player.MediaEnded += delegate { if (ticket == generation) { player.Close(); playing = null; DeleteAudio(); Report("发音结束 · " + source); } };
            player.MediaFailed += delegate { if (ticket == generation) { player.Close(); playing = null; DeleteAudio(); Report("音频播放失败，请重试。"); } };
            player.Open(new Uri(temporaryAudio));
        } catch (OperationCanceledException) { if (ticket == generation) Report(source + "发音连接超时，请检查网络后重试。"); }
        catch (Exception ex) { if (ticket == generation) { if (playing != null) playing.Close(); playing = null; DeleteAudio(); Report(ex is HttpRequestException ? "无法连接" + source + "发音，请检查网络后重试。" : ex.Message); } }
        finally { if (request == cancellation) { request = null; cancellation.Dispose(); } }
    }
    public static void VerifyDecode(string path) {
        var player = new MediaPlayer(); bool opened = false, failed = false;
        player.MediaOpened += delegate { opened = player.NaturalDuration.HasTimeSpan && player.NaturalDuration.TimeSpan.TotalMilliseconds > 50; };
        player.MediaFailed += delegate { failed = true; };
        try {
            player.Open(new Uri(Path.GetFullPath(path)));
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (!opened && !failed && timer.ElapsedMilliseconds < 10000) { System.Windows.Forms.Application.DoEvents(); Thread.Sleep(10); }
            if (!opened || failed) throw new Exception("Windows MP3 decode failed");
        } finally { player.Close(); }
    }
    public void Dispose() { Stop(); cache.Clear(); client.Dispose(); }
}
