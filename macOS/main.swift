import SwiftUI
import AppKit
import Carbon
import AVFoundation
import Security

struct Entry: Codable, Identifiable {
    var id = UUID()
    var term: String
    var category: String
    var meaning: String
    var sentence: String
    var translation: String
    var note: String
    var count = 1
}
enum Failure: LocalizedError {
    case message(String)
    var errorDescription: String? { if case .message(let s) = self { return s }; return nil }
}
func parse(_ data: Data, _ word: String) throws -> Entry {
    typealias Dict = [String:Any]
    guard let outer = try JSONSerialization.jsonObject(with:data) as? Dict,
          let choice = (outer["choices"] as? [Dict])?.first,
          let content = (choice["message"] as? Dict)?["content"] as? String,
          let start = content.firstIndex(of:"{"), let end = content.lastIndex(of:"}"), start <= end,
          let body = try JSONSerialization.jsonObject(with:Data(content[start...end].utf8)) as? Dict
    else { throw Failure.message("无法读取模型返回的词卡。") }
    let card = (body["cards"] as? [Dict])?.first ?? [:]
    let vocab = (body["vocabulary"] as? [Dict])?.first ?? [:]
    guard let meaning = card["meaning"] as? String ?? body["translation"] as? String, !meaning.isEmpty else { throw Failure.message("没有收到释义，请重试。") }
    return Entry(term:vocab["lemma"] as? String ?? word,category:vocab["category"] as? String ?? "其他",meaning:meaning,sentence:card["sentence"] as? String ?? word,translation:card["sentence_translation"] as? String ?? "",note:card["usage"] as? String ?? body["context_note"] as? String ?? "")
}
func selection() -> (String,String)? {
    var obj: CFTypeRef?
    guard AXUIElementCopyAttributeValue(AXUIElementCreateSystemWide(), kAXFocusedUIElementAttribute as CFString, &obj) == .success, let item = obj else {return nil}
    let focus = item as! AXUIElement
    func attr(_ name:String) -> CFTypeRef? {
        var value:CFTypeRef?
        AXUIElementCopyAttributeValue(focus,name as CFString,&value)
        return value
    }
    guard (attr(kAXSubroleAttribute) as? String) != "AXSecureTextField",
          let text = attr(kAXSelectedTextAttribute) as? String, !text.isEmpty else {return nil}
    var context = ""
    if let raw = attr(kAXSelectedTextRangeAttribute), CFGetTypeID(raw) == AXValueGetTypeID(),
       let full = attr(kAXValueAttribute) as? String {
        var range = CFRange(location:0,length:0)
        let ns = full as NSString
        if AXValueGetValue(raw as! AXValue,.cfRange,&range), range.location >= 0, range.location <= ns.length,
           range.length >= 0, range.length <= ns.length-range.location,
           ns.substring(with:NSRange(location:range.location,length:range.length)) == text {
            let a = max(0,range.location-200), b = min(ns.length,range.location+range.length+200)
            context = ns.substring(with:NSRange(location:a,length:b-a))
        }
    }
    return (text,context)
}
final class NoRedirect:NSObject,URLSessionTaskDelegate {
    func urlSession(_ session:URLSession,task:URLSessionTask,willPerformHTTPRedirection response:HTTPURLResponse,newRequest request:URLRequest,completionHandler:@escaping (URLRequest?)->Void){completionHandler(nil)}
}
let base = FileManager.default.urls(for:.applicationSupportDirectory,in:.userDomainMask)[0].appendingPathComponent("org.phaseaxis.Shiyi")
let db = base.appendingPathComponent("cards.json")
let prefs = UserDefaults.standard
let service = "org.phaseaxis.Shiyi"
func account(_ url:String) -> [String:Any] {
    [kSecClass as String:kSecClassGenericPassword,kSecAttrService as String:service,kSecAttrAccount as String:url]
}
func readKey(_ url:String)->String {
    var query = account(url)
    query[kSecReturnData as String] = true
    var value:CFTypeRef?
    guard SecItemCopyMatching(query as CFDictionary,&value) == errSecSuccess, let bytes = value as? Data else {return ""}
    return String(decoding:bytes,as:UTF8.self)
}
func endpoint(_ raw:String) -> URL? {
    let s = raw.trimmingCharacters(in:.whitespacesAndNewlines).trimmingCharacters(in:CharacterSet(charactersIn:"/"))
    guard let u = URL(string:s),u.scheme == "https",u.host != nil,u.user == nil,u.password == nil,u.query == nil,u.fragment == nil else{return nil}
    return s.hasSuffix("/chat/completions") ? u : u.appendingPathComponent("chat/completions")
}
enum Recordings {
    struct Clip {
        let offset:Int
        let length:Int
        let id:String
    }
    static let folder = Bundle.main.bundleURL.appendingPathComponent("Contents/Resources/voice")
    static let catalog:[String:Clip] = {
        var items = [String:Clip]()
        guard let data = try? String(contentsOf:folder.appendingPathComponent("human.tsv"),encoding:.utf8) else{return items}
        for line in data.split(separator:"\n"){
            let f = line.split(separator:"\t",maxSplits:4)
            if f.count >= 4, let offset = Int(f[1]), let size = Int(f[2]) {
                items[String(f[0])] = Clip(offset:offset,length:size,id:String(f[3]))
            }
        }
        return items
    }()
    static func find(_ word:String, british:Bool, online:Bool) async -> (Data,String)? {
        var network = online
        for accent in (british ? ["UK","US"] : ["US","UK"]) {
            guard let clip = catalog[word.lowercased()+"-"+accent],
                  clip.id.range(of:"^[a-f0-9]{32}$",options:.regularExpression) != nil else{continue}
            let cache = base.appendingPathComponent("Pronunciations").appendingPathComponent(clip.id+".mp3")
            do {
                var data:Data
                var save = false
                if clip.length>0 && clip.length<=262144 {
                    let file = try FileHandle(forReadingFrom:folder.appendingPathComponent("human.bin"))
                    defer{try? file.close()}
                    try file.seek(toOffset:UInt64(clip.offset))
                    data = try file.read(upToCount:clip.length) ?? Data()
                } else if let local = try? Data(contentsOf:cache){data=local}
                else if network {
                    let path = "https://huggingface.co/datasets/Reza2kn/wiktionary-ipa-audio-en/resolve/6fddef704d13100a74e908872e339ea22a8aaaa6/audio/\(clip.id.prefix(2))/\(clip.id).mp3"
                    guard let url = URL(string:path) else{continue}
                    let (download,response) = try await URLSession.shared.data(for:URLRequest(url:url,timeoutInterval:4))
                    guard (response as? HTTPURLResponse)?.statusCode==200,download.count<=262144 else{network=false;continue}
                    data=download
                    save=true
                } else {continue}
                let player = try AVAudioPlayer(data:data)
                guard player.duration>0.12 && player.duration<8 else{continue}
                if save {
                    try? FileManager.default.createDirectory(at:cache.deletingLastPathComponent(),withIntermediateDirectories:true,attributes:[.posixPermissions:0o700])
                    try? data.write(to:cache,options:.atomic)
                }
                return (data,accent)
            }catch{network=false}
        }
        return nil
    }
}

func synthesize(_ term:String,_ voice:Int) throws -> Data {
    let tool = Process(), input = Pipe(), output = Pipe()
    let root = Bundle.main.bundleURL.appendingPathComponent("Contents")
    tool.executableURL = root.appendingPathComponent("MacOS/shiyi-voice")
    tool.currentDirectoryURL = root.appendingPathComponent("Resources/voice")
    tool.standardInput = input
    tool.standardOutput = output
    try tool.run()
    let timeout = DispatchWorkItem { if tool.isRunning {tool.terminate()} }
    DispatchQueue.global().asyncAfter(deadline:.now()+20,execute:timeout)
    defer {timeout.cancel()}
    input.fileHandleForWriting.write(Data("\(voice) \(term)\n".utf8))
    input.fileHandleForWriting.closeFile()
    let data = output.fileHandleForReading.readDataToEndOfFile()
    tool.waitUntilExit()
    guard tool.terminationStatus == 0, data.count > 4800 else {throw Failure.message("未能合成发音")}
    return data
}
final class Model:ObservableObject {
    @Published var url = prefs.string(forKey:"endpoint") ?? "https://api.deepseek.com"
    @Published var model = prefs.string(forKey:"model") ?? ""
    @Published var key = ""
    @Published var word = ""
    @Published var notice = ""
    @Published var cards:[Entry] = []
    @Published var current:Entry?
    @Published var screen = 0
    @Published var busy = false
    var audio:AVAudioPlayer?
    var readable = true
    var session = URLSession(configuration:.ephemeral,delegate:NoRedirect(),delegateQueue:nil)
    init(){
        key = readKey(url)
        if key.isEmpty {screen = 2}
        if FileManager.default.fileExists(atPath:db.path){
            do {cards = try JSONDecoder().decode([Entry].self,from:Data(contentsOf:db))}
            catch {readable = false;notice = "无法读取收藏，已暂停写入。"}
        }
    }
    func save(){
        guard endpoint(url) != nil,!key.isEmpty else {notice = "请填写 HTTPS 地址和密钥";return}
        let q = account(url), d = [kSecValueData as String:Data(key.utf8)]
        var result = SecItemUpdate(q as CFDictionary,d as CFDictionary)
        if result == errSecItemNotFound {result = SecItemAdd(q.merging(d){_,v in v} as CFDictionary,nil)}
        guard result == errSecSuccess else {notice = "钥匙串保存失败";return}
        prefs.set(url,forKey:"endpoint");prefs.set(model,forKey:"model")
        screen = 0;notice = "设置已保存"
    }
    let fallback = AVSpeechSynthesizer()
    var speechTicket = 0
    @MainActor func speak(_ term:String) async {
        let voice = prefs.integer(forKey:"voice")
        speechTicket += 1
        let ticket = speechTicket
        audio?.stop()
        fallback.stopSpeaking(at:.immediate)
        guard voice != 2,!term.isEmpty,term.count<=120 else{return}
        let word = term.replacingOccurrences(of:"’",with:"'")
        if word.range(of:"^[A-Za-z][A-Za-z' -]{0,79}$",options:.regularExpression) != nil {
            do {
                let recording = await Recordings.find(word,british:prefs.bool(forKey:"british"),online:prefs.bool(forKey:"expandVoice"))
                guard ticket == speechTicket, prefs.integer(forKey:"voice") == voice else{return}
                if let (bytes,accent) = recording, let player = try? AVAudioPlayer(data:bytes) {
                    audio = player
                    if player.play(){notice = accent=="UK" ? "真人录音 · 英音":"真人录音 · 美音";return}
                }
                let data = try await Task.detached {try synthesize(word,voice)}.value
                guard ticket == speechTicket, prefs.integer(forKey:"voice") == voice else{return}
                audio = try AVAudioPlayer(data:data)
                if audio?.play() == true {notice = voice==0 ? "合成发音 · Bella":"合成发音 · Jasper";return}
            }catch{}
        }
        guard ticket == speechTicket, prefs.integer(forKey:"voice") == voice else{return}
        let utterance = AVSpeechUtterance(string:word)
        utterance.voice = AVSpeechSynthesisVoice(language:word.range(of:"[一-鿿]",options:.regularExpression) == nil ? "en-US":"zh-CN")
        fallback.speak(utterance)
        notice = "使用系统语音"
    }
    @MainActor func lookup(_ input:String,_ context:String = "") async {
        guard !busy else{return}
        let text = input.trimmingCharacters(in:.whitespacesAndNewlines)
        guard !text.isEmpty,text.count <= 1000 else{notice = "请选择 1 至 1000 个字符";return}
        guard let api = endpoint(url),!key.isEmpty,url == prefs.string(forKey:"endpoint") else{screen = 2;notice = "请先保存接口设置";return}
        word = text;screen = 0;busy = true;notice = "正在解析…"; current = nil
        defer{busy = false}
        do {
            let prompt = try String(contentsOf:Bundle.main.url(forResource:"LearningPrompt",withExtension:"txt")!,encoding:.utf8)
            let material:[String:Any] = ["selected_text":text,"surrounding_text":context,"context_available":!context.isEmpty]
            let json = String(decoding:try JSONSerialization.data(withJSONObject:material),as:UTF8.self)
            var body:[String:Any] = ["messages":[["role":"system","content":prompt],["role":"user","content":json]],"response_format":["type":"json_object"]]
            if !model.isEmpty {body["model"] = model} else if api.host == "api.deepseek.com" {body["model"] = "deepseek-flash"}
            var req = URLRequest(url:api,timeoutInterval:60)
            req.httpMethod = "POST";req.httpBody = try JSONSerialization.data(withJSONObject:body)
            req.setValue("application/json",forHTTPHeaderField:"Content-Type")
            req.setValue("Bearer "+key,forHTTPHeaderField:"Authorization")
            let (data,response) = try await session.data(for:req)
            guard let http = response as? HTTPURLResponse,http.statusCode == 200 else {throw Failure.message("请求失败，请检查接口、密钥及模型名。")}
            var card = try parse(data,text)
            if let i = cards.firstIndex(where:{$0.term.lowercased()==card.term.lowercased() && $0.meaning==card.meaning}) {card.count = cards.remove(at:i).count+1}
            current = card;cards.insert(card,at:0)
            guard readable else{throw Failure.message("原收藏读取失败，本次未写入。")}
            try FileManager.default.createDirectory(at:base,withIntermediateDirectories:true,attributes:[.posixPermissions:0o700])
            try JSONEncoder().encode(cards).write(to:db,options:.atomic)
            notice = context.isEmpty ? "已收藏 · 仅使用选区":"已收藏 · 已结合上下文"
            if prefs.object(forKey:"auto") as? Bool ?? true {await speak(card.term)}
        }catch{notice = error.localizedDescription}
    }
}

struct Panel:View {
    @ObservedObject var m:Model
    @AppStorage("british") var british = false
    @AppStorage("expandVoice") var expand = false
    @AppStorage("voice") var voice = 0
    @AppStorage("auto") var autoPlay = true
    @AppStorage("shortcut") var shortcut = 0
    var body:some View {
        VStack(alignment:.leading,spacing:16){
            Picker("",selection:$m.screen){
                Text("查词").tag(0);Text("收藏").tag(1);Text("设置").tag(2)
            }.pickerStyle(.segmented).labelsHidden()
            if m.screen == 2 {
                ScrollView { VStack(alignment:.leading,spacing:12) {
                Text("大模型服务").font(.headline)
                TextField("HTTPS 接口地址",text:Binding(get:{m.url},set:{if m.url != $0 {m.key = "";m.url = $0}}))
                SecureField("API Key · 保存到钥匙串",text:$m.key)
                TextField("模型名（可留空）",text:$m.model)
                Picker("真人优先 · 备用音色",selection:$voice){Text("Bella · 美式离线").tag(0);Text("Jasper · 美式离线").tag(1);Text("关闭").tag(2)}
                HStack{
                    Toggle("优先英音（默认美音）",isOn:$british)
                    Spacer()
                    Button("录音许可"){NSWorkspace.shared.open(Recordings.folder.appendingPathComponent("RECORDINGS.txt"))}
                    Button("试听"){Task{await m.speak("laboratory")}}.disabled(voice == 2)
                }
                Toggle("联网扩充真人发音 · 向 Hugging Face 请求录音编号",isOn:$expand)
                Toggle("查词后自动发音",isOn:$autoPlay)
                Picker("全局查词",selection:$shortcut){Text("⌥⌘T").tag(0);Text("⌥⌘D").tag(1);Text("⌥⌘J").tag(2)}.onChange(of:shortcut){ _ in registerShortcut() }
                Text("快捷键需要辅助功能权限。查词将选区和可读取的附近文字发送到所选服务。默认离线发音。收藏以明文保存在本机。").font(.callout).foregroundStyle(.secondary).fixedSize(horizontal:false,vertical:true)
                HStack{
                    Button("打开辅助功能设置"){NSWorkspace.shared.open(URL(string:"x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")!)}
                    Spacer()
                    Button("保存设置"){m.save()}.buttonStyle(.borderedProminent)
                }
                }}
            } else if m.screen == 1 {
                HStack {
                    Text("本机收藏 · "+String(m.cards.count)).font(.headline)
                    Spacer()
                    Button("显示收藏文件"){NSWorkspace.shared.activateFileViewerSelecting([db])}.disabled(m.cards.isEmpty)
                }
                List(m.cards){item in
                    Button(action:{m.current = item;m.word = item.term;m.screen = 0;m.notice = ""}){
                        VStack(alignment:.leading){Text(item.term).font(.headline);Text(item.meaning).foregroundStyle(.secondary)}
                    }.buttonStyle(.plain)
                }
            } else {
                HStack{
                    TextField("输入或粘贴要查的词句",text:$m.word).onSubmit{Task{await m.lookup(m.word)}}
                    Button("查词"){Task{await m.lookup(m.word)}}.disabled(m.busy)
                }
                ScrollView {
                    VStack(alignment:.leading,spacing:16){
                        if let c = m.current {
                            HStack{
                                Text(c.term).font(.system(size:30,weight:.medium,design:.serif))
                                Spacer()
                                if voice != 2 {Button(action:{Task{await m.speak(c.term)}}){Image(systemName:"speaker.wave.2")}}
                            }
                            Text(c.meaning).font(.title2.bold())
                            Text(c.category+" · "+String(c.count)+" 次").foregroundStyle(.secondary)
                            Divider()
                            Text(c.sentence).font(.title3)
                            Text(c.translation).foregroundStyle(.secondary)
                            Text(c.note).lineSpacing(5)
                        }else{
                            Text("在其他应用中选中单词，按 "+["⌥⌘T","⌥⌘D","⌥⌘J"][shortcut]+" 查词。").foregroundStyle(.secondary)
                        }
                    }.frame(maxWidth:.infinity,alignment:.leading).textSelection(.enabled)
                }
            }
            Spacer(minLength:0)
            Text(m.notice).font(.callout).foregroundStyle(.secondary)
        }.padding(24).frame(minWidth:430,minHeight:530).background(.regularMaterial)
    }
}
var hotKey:EventHotKeyRef?
var controller:Delegate!
func registerShortcut(){
    if let old = hotKey {UnregisterEventHotKey(old);hotKey = nil}
    let code = [kVK_ANSI_T,kVK_ANSI_D,kVK_ANSI_J][prefs.integer(forKey:"shortcut")]
    let id = EventHotKeyID(signature:0x53485949,id:1)
    if RegisterEventHotKey(UInt32(code),UInt32(cmdKey|optionKey),id,GetApplicationEventTarget(),0,&hotKey) != noErr {controller.m.notice = "快捷键冲突，请在设置中更换"}
}
final class Delegate:NSObject,NSApplicationDelegate {
    let m = Model()
    var window:NSWindow!
    func applicationDidFinishLaunching(_ notification:Notification){
        let menu = NSMenu()
        let appMenu = NSMenu()
        appMenu.addItem(withTitle:"退出拾译",action:#selector(NSApplication.terminate(_:)),keyEquivalent:"q")
        let root = NSMenuItem();root.submenu = appMenu;menu.addItem(root)
        let edit = NSMenu(title:"编辑")
        for (title,action,key) in [("剪切","cut:","x"),("复制","copy:","c"),("粘贴","paste:","v"),("全选","selectAll:","a")] {edit.addItem(withTitle:title,action:Selector(action),keyEquivalent:key)}
        let item = NSMenuItem();item.submenu = edit;menu.addItem(item);NSApp.mainMenu = menu
        window = NSWindow(contentRect:NSRect(x:0,y:0,width:500,height:660),styleMask:[.titled,.closable,.miniaturizable,.resizable],backing:.buffered,defer:false)
        window.title = "拾译";window.isReleasedWhenClosed = false
        window.contentView = NSHostingView(rootView:Panel(m:m))
        window.center();window.setFrameAutosaveName("Shiyi");show()
        var event = EventTypeSpec(eventClass:OSType(kEventClassKeyboard),eventKind:UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(),{_,_,_ in
            DispatchQueue.main.async {controller.translate()}
            return noErr
        },1,&event,nil,nil)
        registerShortcut()
    }
    func show(){NSApp.activate(ignoringOtherApps:true);window.makeKeyAndOrderFront(nil)}
    func applicationShouldHandleReopen(_ sender:NSApplication,hasVisibleWindows flag:Bool)->Bool{show();return true}
    func translate(){
        let pair = selection()
        show()
        if let (word,context) = pair {Task{@MainActor in await m.lookup(word,context)}}
        else {m.screen = AXIsProcessTrusted() ? 0:2;m.notice = "未读取到选区，请检查辅助功能权限或手动粘贴。"}
    }
}
if CommandLine.arguments.contains("--self-test"){
    precondition(endpoint("http://example.org")==nil)
    precondition(endpoint("https://example.org/v1")?.path == "/v1/chat/completions")
    let fixture = try JSONSerialization.data(withJSONObject:["choices":[["message":["content":"{\"translation\":\"学习\",\"vocabulary\":[{\"lemma\":\"study\"}]}"]]]])
    let card = try parse(fixture,"studies")
    precondition(card.term=="study" && card.meaning=="学习")
    precondition(Bundle.main.url(forResource:"LearningPrompt",withExtension:"txt") != nil)
    for uk in [false,true] {
        guard let clip = Recordings.catalog[uk ? "laboratory-UK":"laboratory-US"], clip.length>1000 else {fatalError("Missing recordings")}
        let packed = try Data(contentsOf:Recordings.folder.appendingPathComponent("human.bin"),options:.mappedIfSafe)
        let sample = try AVAudioPlayer(data:packed.subdata(in:clip.offset..<(clip.offset+clip.length)))
        precondition(sample.duration>0.1)
    }
    for speaker in [0,1] {
        let sample = try AVAudioPlayer(data:synthesize("example",speaker))
        precondition(sample.duration>0.15 && sample.duration<6)
    }
    exit(0)
}
let application = NSApplication.shared
application.setActivationPolicy(.regular)
controller = Delegate()
application.delegate = controller
application.run()

