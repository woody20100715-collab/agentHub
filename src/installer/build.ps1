$ErrorActionPreference='Stop'
$framework=Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$package='release'
Push-Location -LiteralPath $PSScriptRoot
try {
    $name='agentHub-Setup.exe'
    $arguments=@('/nologo','/platform:x64','/optimize+','/target:winexe','/warn:4','/warnaserror+','/codepage:65001','/utf8output',
        "/out:$package\$name",'/win32icon:..\AgentHub\Hub.ico','/win32manifest:Installer.manifest',
        '/resource:..\AgentHub\Hub.ico,Icon','/resource:Skin.xaml,Skin','/resource:Text.tsv,Text','/resource:Starlight.png,Artwork',
        "/resource:$package\inventory.tsv,Inventory",'/reference:System.Xaml.dll','/reference:System.Core.dll','/reference:System.dll',
        "/reference:$framework\WPF\PresentationFramework.dll","/reference:$framework\WPF\PresentationCore.dll","/reference:$framework\WPF\WindowsBase.dll",
        'SetupWindow.cs','Screens.cs','FolderPicker.cs','Engine.cs',"$package\Release.cs")
    $arguments+="/resource:$package\agentHub.msi,AgentHub.msi"
    & "$framework\csc.exe" @arguments
    if($LASTEXITCODE -ne 0){throw 'Build failed'}
    Get-Item -LiteralPath "$package\$name" | Select-Object Name,Length
} finally {Pop-Location}
