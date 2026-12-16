$ErrorActionPreference='Stop'
$taskRoot='D:/Workspace/iso6336_review/kiss_table4_dec16'
$taskBase='D:/Workspace/softdevelop/RV/BasicCal/RVReducerBasic - OptimizationTest/tests/ISO6336ExistingCodeAudit/dsh_kiss_table4_dec16/table4_case_base.Z12'
$taskRows=@()
$taskCases=@(); $taskCases+=,@('Eh',3,4,850)
foreach($s in @(300,325,350,375,400)){$taskCases+=,@('St',1,0,$s)}
foreach($s in @(500,525,550,575,600)){$taskCases+=,@('V',2,1,$s)}
$taskKs=$null
try {
 $taskKs=New-Object -ComObject KISSsoftCOM2022.KISSsoft
 $taskKs.GetModule('Z012',$false)
 foreach($c in $taskCases){
  $taskKs.LoadFile($taskBase)
  foreach($g in @(0,1)){
   if($c[0] -ne 'Eh'){$taskKs.SetVar("ZR[$g].mat.DBID",'19999');$taskKs.SetVar("ZR[$g].mat.bez",('Table4 audit '+$c[0]))}
   $taskKs.SetVar("ZR[$g].mat.typ",[string]$c[1])
   $taskKs.SetVar("ZR[$g].mat.behandlung",[string]$c[2])
   $taskKs.SetVar("ZR[$g].mat.Rp",[string]$c[3])
   $taskKs.SetVar("ZR[$g].mat.Rm",'1200')
  }
  if($c.Count -ne 4){throw 'Invalid case tuple'}
  $beforeCalc=[ordered]@{}; foreach($g in @(0,1)){ foreach($key in @("ZR[$g].mat.typ","ZR[$g].mat.behandlung","ZR[$g].mat.Rp")){$beforeCalc[$key]=$taskKs.GetVar($key)} }; [IO.File]::WriteAllText("$taskRoot/before-calc-$($c[0])-$($c[3]).json",(ConvertTo-Json $beforeCalc))
  $taskOk=$taskKs.CalculateRetVal()
  $row=[ordered]@{group=$c[0];typ=$c[1];behandlung=$c[2];strength=$c[3];calculation_ok=$taskOk;vars=[ordered]@{}}
  foreach($key in @('RechSt.RechenMethID','RechSt.Ydrelflag','RechSt.conditionedMaterialProperties','ZS.Geo.mn','ZS.Geo.alfn','ZS.Geo.beta','ZS.Yst')){$row.vars[$key]=$taskKs.GetVar($key)}
  foreach($g in @(0,1)){
   foreach($key in @("ZR[$g].mat.typ","ZR[$g].mat.behandlung","ZR[$g].mat.Rp","ZR[$g].mat.Rm","ZR[$g].mat.DBID","ZR[$g].mat.limf","ZR[$g].mat.limh","ZR[$g].mat.bez","ZR[$g].z","ZR[$g].b","ZPP[$g].Fuss.Ydrel","ZPP[$g].Fuss.sFn","ZPP[$g].Fuss.roF","ZPP[$g].Fuss.YF","ZPP[$g].Fuss.YS","ZPP[$g].Fuss.sigF","ZPP[$g].Fuss.SFnorm")){$row.vars[$key]=$taskKs.GetVar($key)}
  }
  [IO.File]::WriteAllText("$taskRoot/after-calc-$($c[0])-$($c[3]).json",(ConvertTo-Json $row -Depth 8))
  if(-not $taskOk){throw 'Calculation failed'}
  foreach($g in @(0,1)){
   if([double]$row.vars["ZR[$g].mat.typ"] -ne $c[1] -or [double]$row.vars["ZR[$g].mat.behandlung"] -ne $c[2] -or [double]$row.vars["ZR[$g].mat.Rp"] -ne $c[3]){throw 'Input readback mismatch'}
  }
  $taskRows+=,$row
  [IO.File]::WriteAllText("$taskRoot/actual-com-measurements.json",(ConvertTo-Json -InputObject $taskRows -Depth 8),[Text.Encoding]::UTF8)
 }
} catch {
 [IO.File]::WriteAllText("$taskRoot/measurement-error.txt",$_.Exception.ToString())
 exit 1
} finally {
 if($null -ne $taskKs){$taskKs.ReleaseModule();[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($taskKs)}
}
