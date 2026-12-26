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
    static readonly System.Net.Http.HttpClient downloads = new System.Net.Http.HttpClient {
        Timeout=TimeSpan.FromSeconds(4), MaxResponseContentBufferSize=262144
    };
    static readonly Lazy<System.Collections.Generic.Dictionary<string,string[]>> catalog =
        new Lazy<System.Collections.Generic.Dictionary<string,string[]>>(delegate {
            var result = new System.Collections.Generic.Dictionary<string,string[]>();
            if(!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"voice","human.tsv")))return result;
            foreach(var row in File.ReadLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"voice","human.tsv"))){
                var fields=row.Split(new[]{(char)9},5);
                if(fields.Length>=4){if(fields.Length==5)fields[4]=null;result[fields[0]]=fields;}
            }
            return result;
        });
    public static byte[] Recording(string text,bool british,bool online,CancellationToken token,out string label){
        label="";
        if(!Regex.IsMatch(text,@"^[A-Za-z]+$"))return null;
        foreach(var accent in british?new[]{"UK","US"}:new[]{"US","UK"}){
            token.ThrowIfCancellationRequested();
            try{
                string[] row;
                if(!catalog.Value.TryGetValue(text.ToLowerInvariant()+"-"+accent,out row))continue;
                string id=row[3];
                if(!Regex.IsMatch(id,"^[a-f0-9]{32}$"))continue;
                string cache=Path.Combine(Store.Root,"Pronunciations",id+".mp3");
                byte[] mp3;
                int size=int.Parse(row[2]);
                bool save=false;
                if(size>0 && size<=262144){
                    using(var stream=File.OpenRead(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"voice","human.bin"))){
                        stream.Position=long.Parse(row[1]);
                        using(var reader=new BinaryReader(stream))mp3=reader.ReadBytes(size);
                    }
                }else if(File.Exists(cache) && new FileInfo(cache).Length<=262144)mp3=File.ReadAllBytes(cache);
                else if(online){
                    string url="https://huggingface.co/datasets/Reza2kn/wiktionary-ipa-audio-en/resolve/6fddef704d13100a74e908872e339ea22a8aaaa6/audio/"+id.Substring(0,2)+"/"+id+".mp3";
                    using(var response=downloads.GetAsync(url,token).GetAwaiter().GetResult()){
                        if(!response.IsSuccessStatusCode){online=false;continue;}
                        mp3=response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();save=true;
                    }
                }else continue;
                var wav=Render(text,4,token,mp3);
                if(wav==null)continue;
                if(save)try{Directory.CreateDirectory(Path.GetDirectoryName(cache));File.WriteAllBytes(cache,mp3);}catch(IOException){}
                label=accent=="UK"?"英音":"美音";
                return wav;
            }catch {token.ThrowIfCancellationRequested();online=false;}
        }
        return null;
    }
    public static byte[] Render(string text,int voice,CancellationToken token,byte[] mp3=null) {
        if (!Eligible(text)) return null;
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"voice");
        var info = new ProcessStartInfo(Path.Combine(dir,"shiyi-voice.exe")) {
            Arguments=mp3==null?"":"--decode", WorkingDirectory=dir, UseShellExecute=false, CreateNoWindow=true,
            RedirectStandardInput=true, RedirectStandardOutput=true
        };
        token.ThrowIfCancellationRequested();
        using(var process=Process.Start(info))
        using(token.Register(delegate { try {process.Kill();} catch{} }))
        using(var data=new MemoryStream()){
            if(mp3!=null)process.StandardInput.BaseStream.Write(mp3,0,mp3.Length);
            else process.StandardInput.WriteLine((voice==5?"1 ":"0 ")+text);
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
                    Report("正在查找发音…");
                    string accent="";
                    byte[] wav=await Task.Run(()=>Recording(text,config.British,config.ExpandVoice,cancel.Token,out accent) ?? Render(text,config.SpeechProvider,cancel.Token));
                    if(pending!=cancel)return;
                    if(wav!=null){
                        player=new SoundPlayer(new MemoryStream(wav,false));
                        player.Load();player.Play();
                        Report(accent!=""?"真人录音 · "+accent:"合成发音 · "+(config.SpeechProvider==5?"Jasper":"Bella"));return;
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
