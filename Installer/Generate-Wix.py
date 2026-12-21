from pathlib import Path
import sys, hashlib, uuid
import xml.etree.ElementTree as ET
from xml.sax.saxutils import escape, quoteattr
root=Path(__file__).resolve().parent.parent
version=ET.parse(root/"src/TORB/TORB.csproj").findtext("PropertyGroup/Version")
if not version or not all(part.isdigit() for part in version.split(".")): raise ValueError("Invalid product version")
payload=Path(sys.argv[1]).resolve()
out=Path(sys.argv[2]).resolve()
if not payload.is_relative_to(root) or not out.is_relative_to(root): raise ValueError('Unexpected build path')
files=sorted(p for p in payload.rglob('*') if p.is_file())
if any(p.suffix.lower()=='.pdb' or p.relative_to(payload).parts[0].lower()=='data' or p.name.lower() in {'appearance.json','bookmarks.json','site-rules.json'} for p in files): raise ValueError('Private data or debug symbols in payload')
ns=uuid.UUID('170c0106-3cf2-45ef-8fae-1d6f2d047412')
def ident(prefix,value): return prefix+hashlib.sha256(value.encode()).hexdigest()[:24]
lines=[f'<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs"><Package Name="TORB" Manufacturer="mujikp" Version="{version}" UpgradeCode="C436AE1C-F5DB-451C-A8FA-944B3649EAA8" Scope="perUser" Language="1041" Codepage="932">','<MajorUpgrade AllowSameVersionUpgrades="yes" DowngradeErrorMessage="新しいTORBが既にインストールされています。"/><MediaTemplate EmbedCab="yes"/>','<Property Id="ARPNOMODIFY" Value="1"/><Property Id="ARPPRODUCTICON" Value="TORBIcon"/>',f'<Icon Id="TORBIcon" SourceFile={quoteattr(str(root/"Assets/Brand/TORB-white.ico"))}/>', '<StandardDirectory Id="LocalAppDataFolder"><Directory Id="TORBPrograms" Name="Programs"><Directory Id="INSTALLFOLDER" Name="TORB"/></Directory></StandardDirectory>','<StandardDirectory Id="ProgramMenuFolder"><Directory Id="TORBMenu" Name="TORB"/></StandardDirectory>']
lines += [
    f'<Binary Id="CloseTorbHelper" SourceFile={quoteattr(str(root/"Installer/bin/CloseTorb.dll"))}/>',
    '<CustomAction Id="CloseTorbForUpdate" BinaryRef="CloseTorbHelper" DllEntry="CloseTorbForUpdate" Execute="immediate" Return="check"/>',
    '<Property Id="MSIRESTARTMANAGERCONTROL" Value="Disable"/>',
    '<InstallExecuteSequence><Custom Action="CloseTorbForUpdate" Before="InstallValidate" Condition="NOT UPGRADINGPRODUCTCODE"/></InstallExecuteSequence>',

    '<Property Id="DESKTOPSHORTCUT" Secure="yes"/>',
    '<StandardDirectory Id="DesktopFolder"/>',
    '<UI><TextStyle Id="TorbUiFont" FaceName="Segoe UI" Size="9"/><Property Id="DefaultUIFont" Value="TorbUiFont"/>',
    # Avoid the seam at 50% when the installer positions dialogs across a vertically stacked desktop.
    '<Dialog Id="TorbInstallOptions" X="50" Y="25" Width="370" Height="220" Title="TORB セットアップ">',
    '<Control Id="Title" Type="Text" X="20" Y="18" Width="330" Height="24" Text="TORBをインストールします"/>',
    '<Control Id="Description" Type="Text" X="20" Y="53" Width="330" Height="48" Text="現在のユーザーのローカルアプリ領域にインストールします。スタートメニューにTORBを追加します。"/>',
    '<Control Id="DesktopOption" Type="CheckBox" X="20" Y="112" Width="330" Height="24" Property="DESKTOPSHORTCUT" CheckBoxValue="1" Text="デスクトップにショートカットを作成する"/>',
    '<Control Id="Install" Type="PushButton" X="174" Y="174" Width="82" Height="26" Default="yes" Text="インストール"><Publish Event="EndDialog" Value="Return"/></Control>',
    '<Control Id="Cancel" Type="PushButton" X="266" Y="174" Width="82" Height="26" Cancel="yes" Text="キャンセル"><Publish Event="EndDialog" Value="Exit"/></Control>',
    '</Dialog>',
    '<Dialog Id="TorbInstallProgress" X="50" Y="25" Width="370" Height="170" Title="TORB セットアップ" Modeless="yes">',
    '<Control Id="Title" Type="Text" TabSkip="no" X="20" Y="20" Width="330" Height="32" Text="TORBのセットアップを実行しています。"/>',
    '<Control Id="Action" Type="Text" X="20" Y="65" Width="330" Height="32"><Subscribe Event="ActionText" Attribute="Text"/></Control>',
    '<Control Id="Progress" Type="ProgressBar" X="20" Y="112" Width="330" Height="18" ProgressBlocks="yes"><Subscribe Event="SetProgress" Attribute="Progress"/></Control>',
    '</Dialog>',
    '<Dialog Id="TorbInstallComplete" X="50" Y="25" Width="370" Height="190" Title="TORB セットアップ">',
    '<Control Id="Title" Type="Text" X="20" Y="25" Width="330" Height="50" Text="TORBのセットアップが完了しました。"/>',
    '<Control Id="Finish" Type="PushButton" X="266" Y="140" Width="82" Height="26" Default="yes" Cancel="yes" Text="完了"><Publish Event="DoAction" Value="LaunchUpdatedTorb" Order="1" Condition="NOT REMOVE AND NOT UPGRADINGPRODUCTCODE"/><Publish Event="EndDialog" Value="Return" Order="2"/></Control>',
    '</Dialog></UI>',
    '<InstallUISequence><Custom Action="CloseTorbForUpdate" Sequence="1292" Condition="NOT UPGRADINGPRODUCTCODE"/><Show Dialog="TorbInstallOptions" Sequence="1290" Condition="NOT Installed"/><Show Dialog="TorbInstallProgress" Sequence="1295"/><Show Dialog="TorbInstallComplete" OnExit="success"/></InstallUISequence>'
]
directories={Path('.'): 'INSTALLFOLDER'}
for path in files:
    rel=path.relative_to(payload)
    parent=Path('.')
    for part in rel.parts[:-1]:
        child=parent/part
        if child not in directories:
            directories[child]=ident('D',child.as_posix())
            lines.append(f'<DirectoryRef Id="{directories[parent]}"><Directory Id="{directories[child]}" Name={quoteattr(part)}/></DirectoryRef>')
        parent=child
    cid=ident('C',rel.as_posix());fid=ident('F',rel.as_posix());guid=str(uuid.uuid5(ns,rel.as_posix()))
    lines.append(f'<Component Id="{cid}" Directory="{directories[parent]}" Guid="{guid}"><File Id="{fid}" Source={quoteattr(str(path))} KeyPath="no"/><RegistryValue Root="HKCU" Key="Software\\mujikp\\TORB\\Components" Name="{cid}" Type="integer" Value="1" KeyPath="yes"/></Component>')
    if rel.as_posix()=='TORB.exe': exe=fid
lines.append('<CustomAction Id="LaunchUpdatedTorb" BinaryRef="CloseTorbHelper" DllEntry="LaunchUpdatedTorb" Execute="immediate" Return="check"/>')
lines.append(f'<Component Id="StartMenuShortcut" Directory="INSTALLFOLDER" Guid="AE37DEB8-9EE1-45E8-ABAA-A90CDA7EB23B"><Shortcut Id="TORBStart" Directory="TORBMenu" Name="TORB" Target="[#{exe}]" WorkingDirectory="INSTALLFOLDER" Icon="TORBIcon"/><RemoveFolder Id="TORBMenuRemove" Directory="TORBMenu" On="uninstall"/><RegistryValue Root="HKCU" Key="Software\\mujikp\\TORB" Name="Installed" Type="integer" Value="1" KeyPath="yes"/></Component>')
lines.append(f'<Component Id="DesktopShortcut" Directory="DesktopFolder" Guid="4DD217EA-9964-45EF-ADE4-8F1E43AF1F08" Condition="DESKTOPSHORTCUT = &quot;1&quot;"><Shortcut Id="TORBDesktop" Name="TORB" Target="[#{exe}]" WorkingDirectory="INSTALLFOLDER" Icon="TORBIcon"/><RegistryValue Root="HKCU" Key="Software\\mujikp\\TORB" Name="DesktopShortcutInstalled" Type="integer" Value="1" KeyPath="yes"/></Component>')
lines.append('<Component Id="DirectoryCleanup" Directory="INSTALLFOLDER" Guid="60DFF9A8-CB71-459C-88C1-A341CE6CEB9E"><RegistryValue Root="HKCU" Key="Software\\mujikp\\TORB" Name="DirectoriesInstalled" Type="integer" Value="1" KeyPath="yes"/>')
for directory in directories.values(): lines.append(f'<RemoveFolder Id="R{directory}" Directory="{directory}" On="uninstall"/>')
lines.append('</Component>')
lines.append('<Feature Id="Main" Title="TORB" Level="1"><ComponentRef Id="StartMenuShortcut"/><ComponentRef Id="DirectoryCleanup"/><ComponentRef Id="DesktopShortcut"/>')
for path in files: lines.append(f'<ComponentRef Id="{ident("C",path.relative_to(payload).as_posix())}"/>')
lines.append('</Feature></Package></Wix>')
(out/'TORB.generated.wxs').write_text('\n'.join(lines),encoding='utf-8')
print(f'Prepared {len(files)} installer files, no settings or user images included')
