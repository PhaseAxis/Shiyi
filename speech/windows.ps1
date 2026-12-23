$ErrorActionPreference = 'Stop'
python speech/prepare.py
if ($LASTEXITCODE) { throw 'Speech assets failed' }
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'Install Visual Studio C++ build tools' }
Import-Module "$vs\Common7\Tools\Microsoft.VisualStudio.DevShell.dll"
Enter-VsDevShell -VsInstallPath $vs -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64'
$ort='onnxruntime-win-x64-1.23.2'
cl.exe /nologo /std:c++17 /DNOMINMAX /O2 /EHsc /MT /I"$ort\include" speech\voice.cpp "$ort\lib\onnxruntime.lib" /Fe:voice\shiyi-voice.exe
if ($LASTEXITCODE) { throw 'Voice compiler failed' }
Copy-Item "$ort/lib/onnxruntime.dll" voice
$runtime = Get-ChildItem "$env:VCToolsRedistDir\x64\Microsoft.VC*.CRT" -Directory | Select-Object -First 1
if (!$runtime) { throw 'Missing runtime' }
foreach ($dll in 'msvcp140.dll','msvcp140_1.dll','vcruntime140.dll','vcruntime140_1.dll') {
    Copy-Item (Join-Path $runtime.FullName $dll) voice
}
