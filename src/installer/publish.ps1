param([switch]$VerifyOnly)
$ErrorActionPreference='Stop'
$release=Join-Path $PSScriptRoot 'release'
$source=Join-Path $release 'agentHub-Setup.exe'
$directory=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\outputs')).Path
$library=[Reflection.Assembly]::LoadFrom($source)
$metadata=$library.GetType('AgentHubSetup.Release',$true)
$flags=[Reflection.BindingFlags]'NonPublic,Static'
$version=$metadata.GetField('Version',$flags).GetRawConstantValue()
$target=Join-Path $directory ("agentHub-Setup-"+$version+"-x64.exe")
if ($metadata.GetField('Name',$flags).GetRawConstantValue() -cne 'agentHub'){throw 'Unexpected identity'}
if ($library.GetName().Version.ToString() -cne ($version+'.0')) {throw 'Unexpected executable version'}
$package=$library.GetManifestResourceStream('AgentHub.msi')
try {
    if ($null -eq $package -or $package.Length -ne $metadata.GetField('PackageBytes',$flags).GetRawConstantValue()){throw 'Incorrect embedded MSI size'}
    $msiHash=(Get-FileHash -InputStream $package -Algorithm SHA256).Hash
    if($msiHash -ne $metadata.GetField('Digest',$flags).GetRawConstantValue() -or $msiHash -ne (Get-FileHash -LiteralPath (Join-Path $release 'agentHub.msi')).Hash){throw 'MSI verification failed'}
} finally { if ($package) {$package.Dispose()} }
$manifest=$library.GetManifestResourceStream('Inventory')
$reader=[IO.StreamReader]::new($manifest,[Text.Encoding]::UTF8)
$total=0
$bytes=0L
try {
    while(!$reader.EndOfStream) {
        $entry=$reader.ReadLine() -split [char]9
        $file=Get-Item -LiteralPath (Join-Path (Join-Path $directory "v$version") $entry[2])
        if($file.Length -ne [long]$entry[1] -or (Get-FileHash -LiteralPath $file.FullName).Hash -ne $entry[0]){throw "Payload changed $($file.Name)"}
        $bytes+=$file.Length
        $total++
    }
} finally { $reader.Dispose() }
if($total -ne 31 -or $bytes -ne $metadata.GetField('ApplicationBytes',$flags).GetRawConstantValue()){throw 'Wrong inventory'}
$hash=(Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
$sidecar=[IO.Path]::ChangeExtension($target,'.sha256')
$receipt=$hash+'  '+[IO.Path]::GetFileName($target)
if(!$VerifyOnly) {
    if((Test-Path -LiteralPath $target) -or (Test-Path -LiteralPath $sidecar)){throw 'Release already published'}
    Copy-Item -LiteralPath $source -Destination $target
    [IO.File]::WriteAllText($sidecar,$receipt+[Environment]::NewLine,[Text.Encoding]::ASCII)
}
if((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $hash -or [IO.File]::ReadAllText($sidecar).Trim() -ne $receipt){throw 'Output hash mismatch'}
Write-Output "PASS setup $version, $total payload files, $bytes installed bytes"
Write-Output $receipt
Write-Output (Get-AuthenticodeSignature -LiteralPath $target).Status
Write-Output $target
