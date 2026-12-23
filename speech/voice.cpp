#include <onnxruntime_cxx_api.h>
#include <algorithm>
#include <cmath>
#include <fstream>
#include <iostream>
#include <sstream>
#include <vector>
#include <cstdint>
#ifdef _WIN32
#include <io.h>
#include <fcntl.h>
#endif
using namespace std;
static void put32(uint32_t n) { cout.write(reinterpret_cast<char*>(&n),4); }
static void put16(uint16_t n) { cout.write(reinterpret_cast<char*>(&n),2); }

// Input is a voice index and a short ASCII phrase over stdin. Write only PCM WAV to stdout.
int main() try {
#ifdef _WIN32
    _setmode(_fileno(stdout),_O_BINARY);
#endif
    int voice;
    string line;
    if (!(cin>>voice) || voice<0 || voice>1 || !getline(cin>>ws,line) || line.size()>80) return 2;
    for(char& c:line) {
        if (c=='-') c=' ';
        if (c>='A' && c<='Z') c+='a'-'A';
        if (!(c>='a' && c<='z') && c!=' ' && c!=39) return 2;
    }
    vector<string> words;
    istringstream phrase(line);
    for(string w; phrase>>w;) words.push_back(w);
    if(words.empty() || words.size()>12) return 2;
    vector<string> phones(words.size());
    ifstream lex("words.bin",ios::binary);
    if (!lex) return 3;
    unsigned char h[2];
    size_t missing=words.size();
    while(missing && lex.read((char*)h,2)) {
        char key[256],data[256];
        if (!lex.read(key,h[0]) || !lex.read(data,h[1])) return 3;
        for(size_t i=0;i<words.size();++i)
            if(phones[i].empty() && words[i].size()==h[0] && !words[i].compare(0,h[0],key,h[0])){
                phones[i].assign(data,h[1]); --missing;
            }
    }
    if(missing) return 2;
    vector<int64_t> ids{0};
    for(const auto& phone: phones) {
        if(ids.size()>1)ids.push_back(16);
        for(unsigned char c:phone) ids.push_back(c);
    }
    ids.insert(ids.end(),{16,4,0});
    if(ids.size()>240)return 2;
    float style[256], speed=0.96f;
    ifstream styles("styles.bin",ios::binary);
    styles.seekg((81*voice+min(size_t(80),line.size()+1))*sizeof(style));
    if(!styles.read((char*)style,sizeof(style)))return 3;
    Ort::Env env(ORT_LOGGING_LEVEL_ERROR,"Shiyi");
    Ort::SessionOptions opts;
    opts.SetIntraOpNumThreads(2);
    opts.SetInterOpNumThreads(1);
    Ort::Session session(env,ORT_TSTR("model.onnx"),opts);
    auto mem=Ort::MemoryInfo::CreateCpu(OrtArenaAllocator,OrtMemTypeDefault);
    int64_t a[]={1,(int64_t)ids.size()},b[]={1,256},c[]={1};
    Ort::Value in[]={
        Ort::Value::CreateTensor<int64_t>(mem,ids.data(),ids.size(),a,2),
        Ort::Value::CreateTensor<float>(mem,style,256,b,2),
        Ort::Value::CreateTensor<float>(mem,&speed,1,c,1)
    };
    const char* names[]={"input_ids","style","speed"};
    const char* outputs[]={"waveform"};
    auto result=session.Run(Ort::RunOptions{nullptr},names,in,3,outputs,1);
    const float* pcm=result[0].GetTensorData<float>();
    size_t n=result[0].GetTensorTypeAndShapeInfo().GetElementCount();
    if(n<2400 || n>24*24000) return 3;
    float peak=0;
    for(size_t i=0;i<n;++i){
        if(!isfinite(pcm[i])) return 3;
        peak=max(peak,abs(pcm[i]));
    }
    if(peak<0.01f) return 3;
    size_t start=0,end=n;
    while(start<n && abs(pcm[start])<peak*0.065f)++start;
    while(end>start && abs(pcm[end-1])<peak*0.015f)--end;
    start=start>3600?start-3600:0;
    end=min(n,end+3600);
    uint32_t bytes=uint32_t(end-start)*2;
    cout.write("RIFF",4);put32(36+bytes);cout.write("WAVEfmt ",8);
    put32(16);put16(1);put16(1);put32(24000);put32(48000);put16(2);put16(16);
    cout.write("data",4);put32(bytes);
    for(size_t i=start;i<end;++i){
        float fade=min(size_t(240),min(i-start,end-i))/240.0f;
        put16((int16_t)(pcm[i]*fade*28000/peak));
    }
    return 0;
} catch (...) {return 3;}
