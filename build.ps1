param([string]$Python='python',[switch]$SkipRestore,[switch]$Installer,[switch]$Archive)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $app=Join-Path $PSScriptRoot 'src\AgentHub'
    $setup=Join-Path $PSScriptRoot 'src\installer'
    if (!$SkipRestore) {
        $restore=@((Join-Path $PSScriptRoot 'tools\restore.py'))
        if ($Installer) { $restore+='--installer' }
        & $Python @restore
        if ($LASTEXITCODE -ne 0) {throw 'Failed to restore pinned dependencies'}
    }
    & (Join-Path $app 'build.cmd')
    if ($LASTEXITCODE -ne 0) {throw 'Failed to build the WPF app'}
    $binary=Join-Path $app 'bin\AgentHub.exe'
    $version=[Reflection.AssemblyName]::GetAssemblyName($binary).Version.ToString(3)
    if($Archive -or $Installer){
        $out=Join-Path $PSScriptRoot 'outputs'
        $stage=Join-Path $out ("v"+$version)
        $zip=Join-Path $out ("agentHub-v"+$version+"-运行版.zip")
        if((Test-Path -LiteralPath $stage) -or (Test-Path -LiteralPath $zip)){throw "Release already exists at $out"}
        [void][IO.Directory]::CreateDirectory($stage)
        Copy-Item -LiteralPath $binary -Destination (Join-Path $stage 'agentHub.exe')
        $encoding=[Text.UTF8Encoding]::new($true)
        $manual=[IO.File]::ReadAllText((Join-Path $app 'README.md')).Replace('../../README','README')
        [IO.File]::WriteAllText((Join-Path $stage '使用说明.md'),$manual,$encoding)
        foreach ($guide in @('README.md','README.zh-CN.md','README.zh-TW.md','README.ja.md','README.ko.md')) {
            $body=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $guide))
            $body=$body -replace '(?s)<p align="center">\s*<picture>.*?</picture>\s*</p>', ''
            $body=$body -replace '(?s)<details>.*?</details>', ''
            $body=$body -replace '(?m)^!\[.*?\]\(docs/images/.*?\)\r?$', ''
            $body=$body -replace '(?m)^<a id=".*?"></a>\r?$', ''
            $body=$body -replace '(?m)^\[.*?\]\(#install\).*?\r?$', ''
            $body=$body -replace '(?m)^<p align="center">\[.*?\]\(src/AgentHub/README.md\).*?</p>\r?$', ''
            $body=$body -replace '</?(h1|p|strong)( align="center")?>',''
            $body=$body.Replace('src/AgentHub/README.md','使用说明.md')
            $body=$body.Replace('src/installer/README.md','使用说明.md')
            $body=$body -replace '\((docs/[^)]+\.md)\)','(https://github.com/woody20100715-collab/agentHub/blob/main/$1)'
            $body=$body -replace '(\r?\n){3,}',([Environment]::NewLine+[Environment]::NewLine)
            [IO.File]::WriteAllText((Join-Path $stage $guide),$body,$encoding)
        }
        foreach ($file in @('ICSharpCode.AvalonEdit.dll','DiffPlex.dll','AvalonEdit-LICENSE.txt','DiffPlex-LICENSE.txt')){
            Copy-Item -LiteralPath (Join-Path $app ('bin\'+$file)) -Destination $stage
        }
        Copy-Item -LiteralPath (Join-Path $app 'bin\voice') -Destination $stage -Recurse
        foreach ($file in @('LICENSE','COPYRIGHT.md','THIRD_PARTY_NOTICES.md')){
            Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $stage
        }
        if (@(Get-ChildItem -LiteralPath $stage -Recurse -File).Count -ne 31){throw 'Unexpected application inventory'}
        foreach ($readme in (Get-ChildItem -LiteralPath $stage -Filter 'README*.md')) {
            foreach ($link in [regex]::Matches([IO.File]::ReadAllText($readme.FullName),'\]\(([^)]+)\)')) {
                $reference=$link.Groups[1].Value.Split('#')[0]
                if ($reference -and !$reference.StartsWith('https://') -and !(Test-Path -LiteralPath (Join-Path $stage $reference))) {
                    throw "Missing document $reference in $($readme.Name)"
                }
            }
        }
        if($Archive){
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            [IO.Compression.ZipFile]::CreateFromDirectory($stage,$zip,[IO.Compression.CompressionLevel]::Optimal,$false)
            (Get-FileHash -LiteralPath $zip).Hash | Write-Output
        }
        if($Installer) {
            & $Python (Join-Path $setup 'payload.py')
            if ($LASTEXITCODE -ne 0) {throw 'MSI build failed'}
            & (Join-Path $setup 'build.ps1')
            & (Join-Path $setup 'publish.ps1')
        }
    }
    Write-Output "Built agentHub $version"
} finally { Pop-Location }
