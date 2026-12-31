# Builds Kingfisher.exe with the C# compiler bundled in PowerShell 7. No SDK needed.
#requires -Version 7
param([string]$Out = "$PSScriptRoot\Kingfisher.exe")
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSHOME\Microsoft.CodeAnalysis.dll", "$PSHOME\Microsoft.CodeAnalysis.CSharp.dll"
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"

$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('Latest')
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
Get-ChildItem "$PSScriptRoot\src\*.cs" | ForEach-Object {
    $text = [Microsoft.CodeAnalysis.Text.SourceText]::From([IO.File]::ReadAllText($_.FullName), [Text.Encoding]::UTF8)
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $parse, $_.FullName))
}
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
'mscorlib', 'System', 'System.Core', 'System.Drawing', 'System.Windows.Forms' | ForEach-Object {
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$fx\$_.dll"))
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('WindowsApplication').
    WithOptimizationLevel('Release').WithNullableContextOptions('Enable').WithPlatform('AnyCpu')
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('Kingfisher', $trees, $refs, $options)

$resources = [Collections.Generic.List[Microsoft.CodeAnalysis.ResourceDescription]]::new()
foreach ($name in 'sprites.png', 'call.wav') {
    $file = "$PSScriptRoot\assets\$name"
    $resources.Add([Microsoft.CodeAnalysis.ResourceDescription]::new($name, [Func[IO.Stream]] { [IO.File]::OpenRead($file) }.GetNewClosure(), $true))
}
$manifest = [IO.File]::OpenRead("$PSScriptRoot\app.manifest")
$icon = [IO.File]::OpenRead("$PSScriptRoot\assets\bird.ico")
$win32 = $compilation.CreateDefaultWin32Resources($true, $false, $manifest, $icon)
$exe = [IO.MemoryStream]::new()
$none = [Threading.CancellationToken]::None
$result = $compilation.Emit($exe, $null, $null, $win32, $resources, $null, $none)
$manifest.Dispose(); $icon.Dispose()

$result.Diagnostics | Where-Object Severity -ge 2 | ForEach-Object { "$_" }
if (-not $result.Success) { throw 'Build failed' }
[IO.File]::WriteAllBytes($out, $exe.ToArray())
"Built $out ($([math]::Round($exe.Length / 1MB, 2)) MB)"
