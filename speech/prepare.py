from pathlib import Path
import hashlib, zipfile, tarfile, shutil, subprocess, sys, re, struct, string
here=Path(__file__).resolve().parent
out=Path("voice")
out.mkdir(exist_ok=True)
def fetch(url,sha):
    p=Path(url.split("/")[-1])
    if not p.exists():
        print("Fetching", p, flush=True)
        subprocess.run(["curl","--max-time","100","--retry","2","-fsSL",url,"-o",str(p)],check=True)
    if hashlib.sha256(p.read_bytes()).hexdigest().upper()!=sha:
        raise RuntimeError("Invalid checksum: "+str(p))
    return p
hf="https://huggingface.co/KittenML/kitten-tts-nano-0.8-int8/resolve/84781d74e29ee25217551556398b42f80593a813/"
shutil.copyfile(fetch(hf+"kitten_tts_nano_v0_8.onnx","F7B0AFCBEE92870B32B8E0276D855B954DC25470C9F051B376AC7EEE537C76FC"),out/"model.onnx")
with zipfile.ZipFile(fetch(hf+"voices.npz","8AA7CEE235ABB0739CB51E6559685F65A4DACD95568833D05699B1633F519B3F")) as z:
    with (out/"styles.bin").open("wb") as f:
        for name in ["2-f","2-m"]:
            a=z.read("expr-voice-"+name+".npy")
            assert b"<f4" in a[:128] and len(a)==128+400*1024
            f.write(a[128:128+81*1024])
shutil.copyfile(here/"Apache-2.0.txt",out/"Kitten-LICENSE.txt")
(out/"NOTICE.txt").write_text("""Kitten ML KittenTTS Nano 0.8 int8 (Apache-2.0)
https://huggingface.co/KittenML/kitten-tts-nano-0.8-int8
Unmodified model. styles.bin contains selected short-text styles extracted from voices.npz (Bella, Jasper).
CMU Pronouncing Dictionary, via cmudict 1.1.3, converted to primary pronunciations and model token IDs.
https://github.com/cmusphinx/cmudict
Microsoft ONNX Runtime v1.23.2 https://github.com/microsoft/onnxruntime
See accompanying licenses and third-party notices.
""",encoding="utf8")
wheel=fetch("https://files.pythonhosted.org/packages/py3/c/cmudict/cmudict-1.1.3-py3-none-any.whl","E4D421341BF9FA774BCDED8E7D6C5D73A1BF8F88EDBE129207713850ABAC4995")
symbols='$;:,.!?¡¿—…"«»"" '+string.ascii_letters[26:]+string.ascii_letters[:26]+"ɑɐɒæɓʙβɔɕçɗɖðʤəɘɚɛɜɝɞɟʄɡɠɢʛɦɧħɥʜɨɪʝɭɬɫɮʟɱɯɰŋɳɲɴøɵɸθœɶʘɹɺɾɻʀʁɽʂʃʈʧʉʊʋⱱʌɣɤʍχʎʏʑʐʒʔʡʕʢǀǁǂǃˈˌːˑʼʴʰʱʲʷˠˤ˞↓↑→↗↘'̩'ᵻ"
ipa=dict(zip("AA AE AH AO AW AY B CH D DH EH ER EY F G HH IH IY JH K L M N NG OW OY P R S SH T TH UH UW V W Y Z ZH".split(),
             "ɑː æ ʌ ɔː aʊ aɪ b tʃ d ð ɛ ɜː eɪ f ɡ h ɪ iː dʒ k l m n ŋ oʊ ɔɪ p ɹ s ʃ t θ ʊ uː v w j z ʒ".split()))
def convert(ph):
    base=ph.rstrip("012")
    sound={"AH0":"ə","ER0":"ɚ","ER1":"ɜːɹ","ER2":"ɜːɹ","IY0":"i"}.get(ph,ipa[base])
    return {"1":"ˈ","2":"ˌ"}.get(ph[-1],"")+sound
with zipfile.ZipFile(wheel) as z, (out/"words.bin").open("wb") as f:
    (out/"CMU-LICENSE.txt").write_bytes(z.read("cmudict/data/LICENSE"))
    for row in z.read("cmudict/data/cmudict.dict").decode().splitlines():
        w,*phones=row.split("#")[0].split()
        if not re.fullmatch("[a-z']{1,80}",w):continue
        text="".join(map(convert,phones))
        ids=bytes(symbols.index(c) for c in " ".join(re.findall(r"\w+|[^\w\s]",text)))
        f.write(bytes([len(w),len(ids)])+w.encode()+ids)
for platform,sha in {
 "win-x64":"0B38DF9AF21834E41E73D602D90DB5CB06DBD1CA618948B8F1D66D607AC9F3CD",
 "osx-arm64":"B4D513AB2B26F088C66891DBBC1408166708773D7CC4163DE7BDCA0E9BBB7856",
 "osx-x86_64":"D10359E16347B57D9959F7E80A225A5B4A66ED7D7E007274A15CAE86836485A6"
}.items():
    win=platform=="win-x64"
    if win!=(sys.platform=="win32"):continue
    folder="onnxruntime-"+platform+"-1.23.2"
    archive=fetch("https://github.com/microsoft/onnxruntime/releases/download/v1.23.2/"+folder+(".zip" if win else ".tgz"),sha)
    if win:zipfile.ZipFile(archive).extractall()
    else:subprocess.run(["tar","-xzf",archive],check=True)
    for name in ["LICENSE","ThirdPartyNotices.txt"]:
        shutil.copyfile(Path(folder)/name,out/("ORT-"+name))

for asset in ['human.tsv','human.bin','RECORDINGS.txt']:
    shutil.copyfile(here/asset,out/asset)
