using System;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

public sealed class SpeechService : IDisposable {
    public event Action<string> Status;
    void Report(string text) { if (Status != null) Status(text); }
    dynamic localVoice;
    SoundPlayer player;
    CancellationTokenSource pending;
    public void Stop() {
        if (pending != null) { pending.Cancel(); pending = null; }
        if (player != null) { player.Stop(); player.Dispose(); player = null; }
        if (localVoice != null) { try { localVoice.Speak("", 3); } catch { } }
    }
    public void Dispose(){ Stop(); }
    public static bool Eligible(string text) {
        return text != null && Regex.IsMatch(text,@"\A[A-Za-z][A-Za-z' -]{0,79}\z");
    }
    public static byte[] Render(string text,int voice,CancellationToken token) {
        if (!Eligible(text)) return null;
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"voice");
        var info = new ProcessStartInfo(Path.Combine(dir,"shiyi-voice.exe")) {
            WorkingDirectory=dir, UseShellExecute=false, CreateNoWindow=true,
            RedirectStandardInput=true, RedirectStandardOutput=true
        };
        token.ThrowIfCancellationRequested();
        using(var process=Process.Start(info))
        using(token.Register(delegate { try {process.Kill();} catch{} }))
        using(var data=new MemoryStream()){
            process.StandardInput.WriteLine((voice==5?"1 ":"0 ")+text);
            process.StandardInput.Close();
            process.StandardOutput.BaseStream.CopyTo(data);
            process.WaitForExit();
            token.ThrowIfCancellationRequested();
            if(process.ExitCode==2)return null;
            if(process.ExitCode!=0 || data.Length<4800 || data.Length>1200000)throw new InvalidDataException();
            return data.ToArray();
        }
    }
    public async Task SpeakAsync(string text, Settings config) {
        Stop();
        text=(text??"").Trim().Replace('’',(char)39);
        if(text.Length==0 || text.Length>120){Report("请选择单词或短语。");return;}
        if(config.SpeechProvider!=0 && Eligible(text)){
            using(var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(15))){
                pending=cancel;
                try {
                    Report("正在本机合成…");
                    byte[] wav=await Task.Run(()=>Render(text,config.SpeechProvider,cancel.Token));
                    if(pending!=cancel)return;
                    if(wav!=null){
                        player=new SoundPlayer(new MemoryStream(wav,false));
                        player.Load();player.Play();
                        Report("本地发音 · "+(config.SpeechProvider==5?"Jasper":"Bella"));return;
                    }
                } catch { if(pending!=cancel)return; }
                finally { if(pending==cancel)pending=null; }
            }
        }
        try {
            if (localVoice == null) localVoice = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice", true));
            bool zh = Regex.IsMatch(text, @"[一-鿿]");
            dynamic voices = localVoice.GetVoices("", "");
            for(int i=0;i<voices.Count;i++){
                dynamic voice=voices.Item(i);
                string language=voice.GetAttribute("Language");
                if((Convert.ToInt32(language.Split(';')[0],16)&1023)!=(zh?4:9))continue;
                localVoice.Voice=voice;localVoice.Speak(text,19);
                Report("系统离线发音 · "+voice.GetDescription());return;
            }
            Report("没有可用的系统语音。");
        }catch{Report("系统语音不可用，请确认已完整解压。");}
    }
}
