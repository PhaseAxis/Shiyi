param([string]$OutputName = '')
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$appName = [string][char]0x62FE + [char]0x8BD1 + '.exe'
if ($OutputName) { $appName = $OutputName }
$output = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot $appName))
$wpf = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF'
$iconPath = Join-Path $PSScriptRoot 'assets\icon.ico'
$iconArgs = @()
if (Test-Path -LiteralPath $iconPath) { $iconArgs = @("/win32icon:$iconPath", "/resource:$iconPath,icon.ico") }
& $compiler @iconArgs /nologo /target:winexe "/out:$output" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll /reference:System.Security.dll /reference:Microsoft.CSharp.dll /reference:System.Xaml.dll "/reference:$wpf\WindowsBase.dll" "/reference:$wpf\PresentationCore.dll" "/reference:$wpf\PresentationFramework.dll" "/reference:$wpf\WindowsFormsIntegration.dll" "/reference:$wpf\UIAutomationClient.dll" "/reference:$wpf\UIAutomationTypes.dll" "/resource:$PSScriptRoot\src\Modern.xaml,Modern.xaml" "/resource:$PSScriptRoot\src\LearningPrompt.txt,LearningPrompt.txt" (Join-Path $PSScriptRoot 'src\Translator.cs') (Join-Path $PSScriptRoot 'src\ModernUi.cs') (Join-Path $PSScriptRoot 'src\SelectionContext.cs') (Join-Path $PSScriptRoot 'src\FloatingShell.cs') (Join-Path $PSScriptRoot 'src\SpeechService.cs') (Join-Path $PSScriptRoot 'src\Vocabulary.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed' }
if (-not (Test-Path -LiteralPath $iconPath)) {
    $iconBuild = Start-Process -FilePath $output -ArgumentList '--build-icon' -WindowStyle Hidden -PassThru
    if (-not $iconBuild.WaitForExit(15000)) { $iconBuild.Kill(); throw 'Icon build timed out' }
    if ($iconBuild.ExitCode -ne 0) { throw 'Icon build failed' }
    $iconArgs = @("/win32icon:$iconPath", "/resource:$iconPath,icon.ico")
    & $compiler @iconArgs /nologo /target:winexe "/out:$output" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll /reference:System.Security.dll /reference:Microsoft.CSharp.dll /reference:System.Xaml.dll "/reference:$wpf\WindowsBase.dll" "/reference:$wpf\PresentationCore.dll" "/reference:$wpf\PresentationFramework.dll" "/reference:$wpf\WindowsFormsIntegration.dll" "/reference:$wpf\UIAutomationClient.dll" "/reference:$wpf\UIAutomationTypes.dll" "/resource:$PSScriptRoot\src\Modern.xaml,Modern.xaml" "/resource:$PSScriptRoot\src\LearningPrompt.txt,LearningPrompt.txt" (Join-Path $PSScriptRoot 'src\Translator.cs') (Join-Path $PSScriptRoot 'src\ModernUi.cs') (Join-Path $PSScriptRoot 'src\SelectionContext.cs') (Join-Path $PSScriptRoot 'src\FloatingShell.cs') (Join-Path $PSScriptRoot 'src\SpeechService.cs') (Join-Path $PSScriptRoot 'src\Vocabulary.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Icon compilation failed' }
}
$check = Start-Process -FilePath $output -ArgumentList '--self-test' -WindowStyle Hidden -PassThru
if (-not $check.WaitForExit(30000)) { $check.Kill(); throw 'Self-test timed out' }
if ($check.ExitCode -ne 0) { throw "Self-test failed: $($check.ExitCode)" }
Write-Output "Build and self-test passed: $output"
