"""Author a per-user Windows x64 MSI from a self-contained publish; requires pinned WiX 5.0.2."""
from pathlib import Path
import argparse,uuid,xml.etree.ElementTree as ET,subprocess,hashlib,json,shutil
parser=argparse.ArgumentParser()
parser.add_argument("--wix",type=Path,required=True)
parser.add_argument("--output",type=Path,required=True)
args=parser.parse_args()
root=Path(__file__).resolve().parent.parent
published=root/"artifacts/publish-acceptance"
if not (published/"coreclr.dll").exists():raise SystemExit("Publish self-contained win-x64 first")
version="0.10.0"
product="{29F7FD18-07CC-5495-A914-41A1D717E5E8}"
upgrade="{BC855E07-729F-57C5-B414-580224092449}"
args.output.mkdir(parents=True,exist_ok=True)
ns="http://wixtoolset.org/schemas/v4/wxs"
ET.register_namespace("",ns)
def element(parent,name,**attrs):return ET.SubElement(parent,"{"+ns+"}"+name,{k:str(v) for k,v in attrs.items()})
def identity(text):return "X"+uuid.uuid5(uuid.NAMESPACE_URL,"GitHubHub/"+text.lower()).hex
wix=ET.Element("{"+ns+"}Wix")
package=element(wix,"Package",Name="GitHub Hub",Manufacturer="GitHub Hub",Version=version,ProductCode=product,UpgradeCode=upgrade,Scope="perUser",InstallerVersion="500",Compressed="yes",Language="1033")
element(package,"MajorUpgrade",DowngradeErrorMessage="A newer GitHub Hub is already installed.",Schedule="afterInstallInitialize")
element(package,"MediaTemplate",EmbedCab="yes",CompressionLevel="high")
element(package,"Property",Id="ARPNOMODIFY",Value="1")
element(package,"Property",Id="ARPNOREPAIR",Value="1")
element(package,"SetProperty",Id="ARPINSTALLLOCATION",Value="[INSTALLFOLDER]",After="CostFinalize")
local=element(package,"StandardDirectory",Id="LocalAppDataFolder")
programs=element(local,"Directory",Id="UserProgramsFolder",Name="Programs")
install=element(programs,"Directory",Id="INSTALLFOLDER",Name="GitHubHub")
folders={"":install}
files=sorted(p for p in published.rglob("*") if p.is_file())
if any(f.suffix in {".db",".log"} for f in files):raise SystemExit("User/runtime data in publish directory")
for file in files:
 rel=file.relative_to(published).as_posix()
 parent=file.relative_to(published).parent
 current=""
 for part in parent.parts:
  nxt=(current+"/"+part).strip("/")
  if nxt not in folders:folders[nxt]=element(folders[current],"Directory",Id=identity("dir/"+nxt),Name=part)
  current=nxt
 component=element(folders[current],"Component",Id=identity("component/"+rel),Guid=str(uuid.uuid5(uuid.NAMESPACE_URL,"GitHubHub/x64/"+rel.lower())))
 element(component,"File",Id=identity("file/"+rel),Source=str(file),Name=file.name,KeyPath="no")
 element(component,"RegistryValue",Root="HKCU",Key="Software\\GitHubHub\\Installer\\Files",Name=identity(rel),Type="string",Value="[INSTALLFOLDER]"+str(file.relative_to(published)),KeyPath="yes")
feature=element(package,"Feature",Id="MainFeature",Title="GitHub Hub",Level="1")
for c in package.iter("{"+ns+"}Component"):element(feature,"ComponentRef",Id=c.attrib["Id"])
registration=element(install,"Component",Id="InstallationRegistration",Guid="4D1EAC29-3DA1-5F20-B063-AFF96DA27D2A")
element(registration,"RegistryValue",Root="HKCU",Key="Software\\GitHubHub\\Installer",Name="InstallFolder",Type="string",Value="[INSTALLFOLDER]",KeyPath="yes")
for path,node in folders.items():element(registration,"RemoveFolder",Id=identity("remove/"+path),Directory=node.attrib["Id"],On="uninstall")
element(feature,"ComponentRef",Id="InstallationRegistration")
menu=element(package,"StandardDirectory",Id="ProgramMenuFolder")
shortcut_dir=element(menu,"Directory",Id="HubStartMenu",Name="GitHub Hub")
shortcut=element(shortcut_dir,"Component",Id="StartMenuShortcut",Guid="BC783A0F-3BD9-5063-B489-D0BAC35BDD2C")
element(shortcut,"Shortcut",Id="LaunchHub",Name="GitHub Hub",Target="[INSTALLFOLDER]GitHubHub.App.exe",WorkingDirectory="INSTALLFOLDER",Advertise="no")
element(shortcut,"RegistryValue",Root="HKCU",Key="Software\\GitHubHub\\Installer",Name="Shortcut",Type="integer",Value="1",KeyPath="yes")
element(shortcut,"RemoveFolder",Id="RemoveStartMenu",On="uninstall")
element(feature,"ComponentRef",Id="StartMenuShortcut")
source=root/"artifacts/acceptance-installer.wxs"
ET.indent(wix)
ET.ElementTree(wix).write(source,encoding="utf-8",xml_declaration=True)
msi=args.output/f"GitHubHub-{version}-win-x64.msi"
subprocess.run([str(args.wix),"build",str(source),"-arch","x64","-pdbtype","none","-out",str(msi)],check=True)
manifest={"name":"GitHub Hub","version":version,"productCode":product,"upgradeCode":upgrade,"scope":"perUser","architecture":"x64","selfContained":True,"authenticodeSigned":False,"sha256":hashlib.sha256(msi.read_bytes()).hexdigest(),"files":len(files),"defaultInstallDirectory":"%LOCALAPPDATA%/Programs/GitHubHub","defaultUserDataDirectory":"%LOCALAPPDATA%/GitHubHub"}
(args.output/"installer-manifest.json").write_text(json.dumps(manifest,indent=2),encoding="utf-8")
for name in ("Test-CleanWindows.ps1","New-SandboxConfig.ps1"):shutil.copy2(root/"scripts"/name,args.output/name)
if (root/"docs/installer-and-acceptance.md").exists():shutil.copy2(root/"docs/installer-and-acceptance.md",args.output/"README-安装与验收.md")
print(json.dumps(manifest,indent=2))
