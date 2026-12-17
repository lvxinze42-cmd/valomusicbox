#Requires -Version 5.1
[CmdletBinding()]
param(
    [string]$Python = 'python',
    [switch]$Test,
    [switch]$ToneOnly
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = $PSScriptRoot
$build = Join-Path $root 'build'
$dist = Join-Path $build 'app'
$cache = Join-Path $root '.deps'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$meta = Join-Path $env:WINDIR 'System32\WinMetadata'
$csc = Join-Path $fx 'csc.exe'

function Confirm-FileDigest([string]$Path, [string]$Expected) {
    if ((Get-FileHash -Algorithm SHA256 -LiteralPath $Path).Hash -ne $Expected) {
        throw "SHA256 mismatch for $Path. Check the file and its source."
    }
}

function Restore-NAudio {
    $package = Join-Path $cache 'naudio.1.10.0.nupkg'
    $url = 'https://api.nuget.org/v3-flatcontainer/naudio/1.10.0/naudio.1.10.0.nupkg'
    if (!(Test-Path -LiteralPath $package -PathType Leaf)) {
        $staged = $package + '.part'
        Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $staged -TimeoutSec 60
        Confirm-FileDigest $staged 'E4A80EED41DAD794695F9C114432DE4667D20BDFA80825AA94D159708CF29217'
        Move-Item -LiteralPath $staged -Destination $package
    }
    Confirm-FileDigest $package 'E4A80EED41DAD794695F9C114432DE4667D20BDFA80825AA94D159708CF29217'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $dll = Join-Path $dist 'NAudio.dll'
    $zip = [IO.Compression.ZipFile]::OpenRead($package)
    try {
        $entry = $zip.GetEntry('lib/net35/NAudio.dll')
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dll, $true)
    } finally {
        $zip.Dispose()
    }
    Confirm-FileDigest $dll 'BC4BACC3B8B28D898F1671B79F216CCA439F95EB60CD32D3E3ECAFBECAC42780'
}

function Invoke-Compiler([string[]]$Arguments) {
    & $csc /nologo /platform:x64 /optimize+ /codepage:65001 @Arguments
    if ($LASTEXITCODE -ne 0) { throw 'C# compilation failed.' }
}

function New-LocalCues {
    $scratch = Join-Path $build ('synth-' + [guid]::NewGuid().ToString('N'))
    $speech = Join-Path $scratch 'speech'
    [IO.Directory]::CreateDirectory($speech) | Out-Null
    if (!$ToneOnly) {
        $synth = Join-Path $build 'Speech.exe'
        Invoke-Compiler @("/out:$synth", "/r:$fx\WPF\System.Speech.dll", 'tools\Speech.cs')
        & $synth $speech
        if ($LASTEXITCODE -ne 0) { throw 'Speech synthesis failed. Try -ToneOnly.' }
    }
    & $Python -B 'tools\compose.py' $dist
    if ($LASTEXITCODE -ne 0) { throw 'Music synthesis failed.' }
    & $Python -B 'tools\alarm.py' $scratch $dist
    if ($LASTEXITCODE -ne 0) { throw 'Countdown synthesis failed.' }
    # This unique scratch folder contains only our own intermediate speech samples.
    Get-ChildItem -LiteralPath $speech -Filter '*.wav' -File | ForEach-Object {
        Remove-Item -LiteralPath $_.FullName
    }
    [IO.Directory]::Delete($speech)
    [IO.Directory]::Delete($scratch)
}

Push-Location -LiteralPath $root
try {
    if (![Environment]::Is64BitProcess -or !(Test-Path -LiteralPath $csc) -or
        !(Test-Path -LiteralPath "$meta\Windows.Media.winmd")) {
        throw 'Run on 64-bit Windows with 64-bit PowerShell, .NET Framework and WinMetadata.'
    }
    foreach ($folder in $build, $dist, $cache) {
        [IO.Directory]::CreateDirectory($folder) | Out-Null
    }
    & $Python -B -c "import numpy; print('NumPy',numpy.__version__)"
    if ($LASTEXITCODE -ne 0) { throw 'Install requirements.txt in your Python environment.' }
    Restore-NAudio
    Copy-Item -LiteralPath 'assets\hot.tsv', 'licenses\NAudio-LICENSE.txt', 'LICENSE', 'NOTICE.md' -Destination $dist
    New-LocalCues

    $names = @(
        'System', 'System.Core', 'System.Drawing', 'System.Runtime',
        'System.Runtime.WindowsRuntime', 'System.Runtime.InteropServices.WindowsRuntime',
        'System.Xml', 'System.Xaml', 'System.Xml.Linq', 'WPF\PresentationCore',
        'WPF\PresentationFramework', 'WPF\WindowsBase', 'System.Windows.Forms',
        'System.Net.Http', 'System.Web.Extensions', 'System.ComponentModel',
        'System.Threading.Tasks', 'System.Collections'
    )
    $refs = @($names | ForEach-Object { "/r:$fx\$_.dll" })
    $api = @('Foundation','Media','Globalization','Graphics','Storage','System','UI')
    $refs += @($api | ForEach-Object { "/r:$meta\Windows.$_.winmd" })
    $refs += "/r:$dist\NAudio.dll"
    $core = @('src\Clock.cs','src\Sense.cs','src\Words.cs','src\Sound.cs','src\Watch.cs','src\Stream.cs','src\Mix.cs')
    $gui = @('/target:winexe','/win32icon:assets\mark.ico')
    Invoke-Compiler ($refs + $gui + @("/out:$dist\瓦音盒.exe", '/resource:src\Main.xaml,Main.xaml', 'src\App.cs','src\Panel.cs') + $core)
    Invoke-Compiler ($refs + $gui + @('/nowarn:0649', "/out:$dist\语音通道检查.exe", 'src\Mix.cs','src\Stream.cs','src\VoiceStatus.cs'))
    if ($Test) {
        $checks = Join-Path $build 'tests'
        [IO.Directory]::CreateDirectory($checks) | Out-Null
        # Run the standalone checks in their own directory, without any existing preferences.
        foreach ($file in 'NAudio.dll','hot.tsv') { Copy-Item -LiteralPath (Join-Path $dist $file) -Destination $checks }
        foreach ($dir in '曲库','倒计时') {
            $dest = Join-Path $checks $dir
            [IO.Directory]::CreateDirectory($dest) | Out-Null
            Get-ChildItem -LiteralPath (Join-Path $dist $dir) -File -Filter '*.wav' |
                Copy-Item -Destination $dest
        }
        foreach ($name in 'RoundTest','FadeChecks') {
            $exe = Join-Path $checks "$name.exe"
            Invoke-Compiler ($refs + @('/nowarn:0649', "/out:$exe", "tests\$name.cs") + $core)
            & $exe
            if ($LASTEXITCODE -ne 0) { throw "$name failed." }
        }
        $argsForTest = '--selftest "' + $checks + '"'
        $proc = Start-Process -FilePath "$dist\瓦音盒.exe" -ArgumentList $argsForTest -WindowStyle Hidden -Wait -PassThru
        if ($proc.ExitCode -ne 0) { throw "UI self-test failed. See $checks." }
        Get-Content -LiteralPath "$checks\smoke.txt" -Encoding UTF8
    }
    Write-Host "Built $dist\瓦音盒.exe"
} finally {
    Pop-Location
}
