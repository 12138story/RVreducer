"""Read-only definition inventory. Not a reachability/branch-coverage proof."""
import argparse,hashlib,json,re,subprocess
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('--output',type=Path,required=True);a=p.parse_args();root=Path(__file__).resolve().parents[2]
groups={
'InvoluteSingleGearGeometry.cpp':('G','单齿轮几何','部分验证；普通旧入口另查','ISO21771-helical-root-record.md'),
'InvoluteGearPairGeometryZJ.cpp':('G','ZJ齿轮副几何','部分验证；内齿分支待核','ISO6336-contact-factor-change-record.md'),
'InvoluteGearPairGeometry.cpp':('L','普通旧齿轮副几何','待核验；不得套用ZJ结论','ISO6336-existing-code-verification-workflow.md'),
'InvoluteSingleGearProperties.cpp':('I','材料/公差输入及力','径向力等已修复；枚举/接口待核','ISO6336-MethodB-change-record.md'),
'InvoluteLoadFactors.cpp':('K','动载及载荷分布','部分分支验证；共振边界/偏差配对待核','ISO6336-load-distribution-change-record.md'),
'InvoluteContactFactors.cpp':('H','接触强度因子','ZB/ZD和接触比部分验证；润滑/硬化等待核','ISO6336-contact-factor-change-record.md'),
'InvoluteSingleGearStrength.cpp':('F','弯曲/寿命/许用因子','YF求根/例1已验证；其他现有分支待核','ISO6336-existing-code-verification-workflow.md'),
'InvoluteGeometryRecommendation.cpp':('A','推荐/优化关联算法','关联范围；单列待核','ISO6336-existing-code-verification-workflow.md'),
'TANInvoluteGear.cpp':('C','齿轮计算组合链','部分验证；许用值/安全系数全链待核','ISO6336-existing-code-verification-workflow.md')}
entries=[]
for name,(prefix,module,status,evidence) in groups.items():
 path=root/'RVReducerBasic'/name;text=path.read_text(encoding='utf-8-sig',errors='replace')
 matches=re.finditer(r'^(?:void|double|int|bool)\s+(CInvoluteGearTAN::[^\n(]+)\(',text,re.M)
 for m in matches:
  fn=m.group(1);state=status
  if fn.endswith('Get_YF'):state='部分验证：求根/最小加工变位和例1；其他几何待核'
  if fn.endswith('CalForce'):state='已修复并验证：已记录径向力及载荷向量范围'
  if any(fn.endswith(s) for s in ['Get_Z_NT','Get_YNT','Get_YS','Get_Ybeta','Get_YB','Get_YDT','Get_YdeltarefT','Get_YRrefT','Get_YX','CalSafetyCoef']):state='已有实现；现有分支待系统核验（例1不是全域通过）'
  if fn.endswith('Get_YB'):state='合法外/内齿轮缘公式部分验证；内齿乘数已修；禁止薄轮缘范围未验收'
  if fn.endswith('Get_Ybeta'):state='现有公式/分段边界已验证；beta>25需经验支持，非全工程验收'
  if fn.endswith('Get_YDT'):state='单轮分段代数验证；两轮较差精度及修形适用条件仍有待处理问题EC-03'
  entries.append(dict(id=f'{prefix}{len(entries)+1:03}',module=module,file=str(path.relative_to(root)).replace('\\','/'),line=text.count('\n',0,m.start())+1,function=fn,implementation='existing_definition',status=state,evidence=evidence))
path=root/'RVReducerBasic/InterfaceForCSharp.cpp';text=path.read_text(encoding='utf-8-sig')
for fn in ['CalInvGearStress2','CalGeometry','ConvertInputDataToInvObj','GetInvGearGeometryStatus','CalInvGearManufacturingCorners']:
 m=re.search(r'^void '+fn+r'\(',text,re.M);assert m
 entries.append(dict(id=f'I{len(entries)+1:03}',module='公开接口及映射',file='RVReducerBasic/InterfaceForCSharp.cpp',line=text.count('\n',0,m.start())+1,function=fn,implementation='added_during_audit' if fn in ['GetInvGearGeometryStatus','CalInvGearManufacturingCorners'] else 'existing_definition',status='追加实现单列复核' if fn in ['GetInvGearGeometryStatus','CalInvGearManufacturingCorners'] else '部分输入/输出已验证；剩余映射待核',evidence='ISO21771-helical-root-record.md'))
# Explicitly distinguish changes made during the audit from original algorithms.
extra=[dict(item='齿条刀真实根切求交',file='RVReducerBasic/InvoluteSingleGearGeometry.cpp',function='RackUndercutRootDiameter',status='追加实现；有独立几何证据；停止扩展',evidence='ISO21771-helical-root-record.md')]
binaries=[]
for name in ['RVReducerBasic.dll','RVReducerDesignApp.dll']:
 path=root/'RVReducerDesignApp/bin/Debug/net8.0-windows'/name;binaries.append(dict(path=str(path),sha256=hashlib.sha256(path.read_bytes()).hexdigest()))
result=dict(source_head=subprocess.check_output(['git','rev-parse','HEAD'],cwd=root,text=True).strip(),scope='Definition inventory only; not all branches or reachable calls verified',entries=entries,added_helpers=extra,binaries=binaries)
a.output.write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding='utf-8');print('Definitions inventoried:',len(entries),'; includes separately labeled added interfaces:',sum(x['implementation']=='added_during_audit' for x in entries))
