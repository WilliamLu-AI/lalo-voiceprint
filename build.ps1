$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath "$framework\csc.exe")) {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}
$wpf = Join-Path $framework 'WPF'
$output = Join-Path $PSScriptRoot 'dist'
[void][IO.Directory]::CreateDirectory($output)
$exe = Join-Path $output 'lalo-voiceprint.exe'
$src = Join-Path $PSScriptRoot 'src'

& "$framework\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /warnaserror+ `
    "/out:$exe" "/win32icon:$src\voiceprint.ico" "/resource:$src\MainWindow.xaml,MainWindow.xaml" `
    "/resource:$src\FloatingBar.xaml,FloatingBar.xaml" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll `
    "/reference:$wpf\PresentationCore.dll" "/reference:$wpf\PresentationFramework.dll" `
    "/reference:$wpf\WindowsBase.dll" "/reference:$framework\System.Xaml.dll" `
    "$src\AudioInput.cs" "$src\Recording.cs" "$src\Program.cs"
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
Write-Output $exe
