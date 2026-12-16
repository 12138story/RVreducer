"""Generate an observation DLL project from the actual product project, outside the checkout."""
import argparse
from pathlib import Path
import xml.etree.ElementTree as ET

parser=argparse.ArgumentParser()
parser.add_argument('output',type=Path)
args=parser.parse_args()
here=Path(__file__).resolve().parent
source=here.parents[1]/'RVReducerBasic'
ns='http://schemas.microsoft.com/developer/msbuild/2003'
ET.register_namespace('',ns)
def tag(name): return '{'+ns+'}'+name
tree=ET.parse(source/'RVReducerBasic.vcxproj');root=tree.getroot()
for group in root.findall(tag('ItemGroup')):
 for item in list(group):
  value=item.get('Include')
  if item.tag in [tag('ClCompile'),tag('ClInclude'),tag('Text')] and value and '$(' not in value:
   item.set('Include',str((source/value).resolve()))
for item in root.findall(tag('Import')):
 if item.get('Project')=='Dependencies.props':item.set('Project',str(source/'Dependencies.props'))
for group in root.findall(tag('ItemDefinitionGroup')):
 cc=group.find(tag('ClCompile'))
 if cc is not None:
  ET.SubElement(cc,tag('AdditionalIncludeDirectories')).text=str(source)+';%(AdditionalIncludeDirectories)'
group=ET.SubElement(root,tag('ItemGroup'))
ET.SubElement(group,tag('ClCompile'),Include=str(here/'probe.cpp'))
ET.SubElement(group,tag('ClCompile'),Include=str(here/'bridge.cpp'))
args.output.mkdir(parents=True,exist_ok=True)
tree.write(args.output/'FavorableContactProbe.vcxproj',encoding='utf-8',xml_declaration=True)
print(args.output/'FavorableContactProbe.vcxproj')
