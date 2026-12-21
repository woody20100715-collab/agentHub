import hashlib
import subprocess
import uuid
import xml.etree.ElementTree as xml
from pathlib import Path

HERE = Path(__file__).resolve().parent
BASE = HERE.parents[1]
WIX = BASE / 'src/installer-tools/wix/tools'
NAMESPACE = 'http://schemas.microsoft.com/wix/2006/wi'
VERSION = '1.6.29'
PAYLOAD = BASE / 'outputs' / ('v' + VERSION)
SOURCE = HERE.parent / 'AgentHub'
UPGRADE = uuid.UUID('e8d8c755-de0a-4c3e-b290-bfc05b8d7a4e')

def checksum(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream,'sha256').hexdigest().upper()

def build():
    destination=HERE/'release'
    destination.mkdir(exist_ok=True)
    package=destination/'agentHub.msi'
    family=UPGRADE
    name='agentHub'
    key='Software\\'+name+'\\Setup'
    product_id=str(uuid.uuid5(family,'product-'+VERSION)).upper()
    def add(parent, element, **values):
        return xml.SubElement(parent,element,values)

    root=xml.Element('Wix',xmlns=NAMESPACE)
    product=add(root,'Product',Id=product_id,Name=name,Manufacturer='agentHub',Language='1033',
                Codepage='936',Version=VERSION,UpgradeCode=str(family))
    add(product,'Package',Id='*',InstallerVersion='500',Compressed='yes',InstallScope='perUser',
        InstallPrivileges='limited',SummaryCodepage='936',Description=name+' for Windows')
    add(product,'MajorUpgrade',Schedule='afterInstallInitialize',DowngradeErrorMessage='A newer version of agentHub is installed.')
    add(product,'MediaTemplate',EmbedCab='yes',CompressionLevel='mszip')
    add(product,'Icon',Id='Hub.ico',SourceFile=str(SOURCE/'Hub.ico'))
    for prop,value in {'ARPPRODUCTICON':'Hub.ico','ARPNOMODIFY':'1','ARPNOREPAIR':'1',
                       'MSIRESTARTMANAGERCONTROL':'Disable','REBOOT':'ReallySuppress'}.items():
        add(product,'Property',Id=prop,Value=value)
    for prop,entry in [('INSTALLFOLDER','Location'),('DESKTOPLINK','Desktop')]:
        saved=add(product,'Property',Id=prop,Secure='yes')
        add(saved,'RegistrySearch',Id='Read'+entry,Root='HKCU',Key=key,Name=entry,Type='raw',Win64='yes')
    add(product,'SetProperty',Id='ARPINSTALLLOCATION',Value='[INSTALLFOLDER]',After='CostFinalize',Sequence='execute')
    add(product,'Condition',Message='Windows 10 or later is required.').text='Installed OR (VersionNT64 AND WindowsBuild >= 9600)'
    target=add(product,'Directory',Id='TARGETDIR',Name='SourceDir')
    local=add(target,'Directory',Id='LocalAppDataFolder')
    apps=add(local,'Directory',Id='LocalPrograms',Name='Programs')
    install=add(apps,'Directory',Id='INSTALLFOLDER',Name=name)
    voice=add(install,'Directory',Id='VoiceDirectory',Name='voice')
    menu=add(target,'Directory',Id='ProgramMenuFolder')
    desktop=add(target,'Directory',Id='DesktopFolder')
    feature=add(product,'Feature',Id='Application',Title=name,Level='1',Absent='disallow')
    def component(parent,identifier,unique):
        part=add(parent,'Component',Id=identifier,Guid=str(uuid.uuid5(family,unique)),Win64='yes')
        add(feature,'ComponentRef',Id=identifier)
        return part
    def registration(parent,entry,content,is_key=False,section=key):
        add(parent,'RegistryValue',Root='HKCU',Key=section,Name=entry,Value=content,Type='string',
            KeyPath='yes' if is_key else 'no')
    files=sorted((path for path in PAYLOAD.rglob('*') if path.is_file()),key=lambda path:str(path).lower())
    required=('agentHub.exe','ICSharpCode.AvalonEdit.dll','DiffPlex.dll','voice/VoiceDecoder.exe',
              'COPYRIGHT.md','THIRD_PARTY_NOTICES.md','LICENSE','README.md','README.zh-CN.md','README.zh-TW.md','README.ja.md','README.ko.md')
    if len(files)!=31 or not all((PAYLOAD/path).is_file() for path in required):
        raise ValueError('Unexpected application package')
    inventory=[]
    for file in files:
        relative=file.relative_to(PAYLOAD)
        suffix=uuid.uuid5(family,relative.as_posix().lower()).hex[:16]
        main=relative.as_posix()=='agentHub.exe'
        parent=voice if relative.parent.name=='voice' else install
        part=component(parent,'Component_'+suffix,'file:'+relative.as_posix().lower())
        file_id='AgentHubExe' if main else 'File_'+suffix
        add(part,'File',Id=file_id,Source=str(file),Name=file.name,ReadOnly='no',Vital='yes',Checksum='yes')
        registration(part,suffix,'[#'+file_id+']',True,key+'\\Files')
        inventory.append(checksum(file)+'\t'+str(file.stat().st_size)+'\t'+str(relative))
    info=component(install,'AppInformation','registration')
    registration(info,'Location','[INSTALLFOLDER]',True)
    registration(info,'Product','[ProductCode]')
    registration(info,'Version','[ProductVersion]')
    add(info,'RemoveFolder',Id='EmptyVoice',Directory='VoiceDirectory',On='uninstall')
    add(info,'RemoveFolder',Id='EmptyProgram',Directory='INSTALLFOLDER',On='uninstall')
    for directory,identifier in [(menu,'StartMenu'),(desktop,'Desktop')]:
        part=component(directory,identifier+'Shortcut','link:'+identifier)
        if identifier=='Desktop':
            add(part,'Condition').text='DESKTOPLINK="1"'
        add(part,'Shortcut',Id=identifier+'Item',Name=name,Target='[#AgentHubExe]',
            WorkingDirectory='INSTALLFOLDER',Icon='Hub.ico',Description='agentHub')
        registration(part,identifier,'1',True)
    xml.indent(root,space='  ')
    source=destination/'Product.wxs'
    xml.ElementTree(root).write(source,encoding='utf-8',xml_declaration=True)
    subprocess.run([str(WIX/'candle.exe'),'-nologo','-arch','x64','-out','Product.wixobj',source.name],cwd=destination,check=True)
    subprocess.run([str(WIX/'light.exe'),'-nologo','-sval','-spdb','-out',package.name,'Product.wixobj'],cwd=destination,check=True)
    (destination/'inventory.tsv').write_text('\n'.join(inventory)+'\n',encoding='utf-8')
    constants=[
        'namespace AgentHubSetup {',
        '    internal static class Release {',
        '        internal const string Name="'+name+'";',
        '        internal const string ProductCode="{'+product_id+'}";',
        '        internal const string RegistryKey=@"'+key+'";',
        '        internal const string Version="'+VERSION+'";',
        '        internal const string Digest="'+checksum(package)+'";',
        '        internal const long PackageBytes='+str(package.stat().st_size)+'L;',
        '        internal const long ApplicationBytes='+str(sum(file.stat().st_size for file in files))+'L;',
        '    }',
        '}',
    ]
    (destination/'Release.cs').write_text('\n'.join(constants)+'\n',encoding='utf-8')
    print(package.name,package.stat().st_size,product_id)

if __name__=='__main__':
    build()
