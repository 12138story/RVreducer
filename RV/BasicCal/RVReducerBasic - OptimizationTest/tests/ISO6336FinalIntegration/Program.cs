using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RVReducerDesignApp;

class Program {
static readonly List<string> Failures=new();
static void Check(bool ok,string text) {Console.WriteLine((ok?"PASS ":"FAIL ")+text);if(!ok)Failures.Add(text);}
static void Pump() {var frame=new DispatcherFrame();Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));Dispatcher.PushFrame(frame);}
static void Put(CTANDict d,string key,double value) => d[key].SetCurrentValue(CTANDouble.ValueProperty,value);
static void Fill(CTANInvGearPair p,double[] x) {
 string[] geo={"齿数","旋向","设计齿宽","齿顶高系数","齿廓变位系数","顶隙系数","齿根圆角系数","挖根量","齿顶修形量","齿根修形量","是否使用滚动角","跨齿数","齿顶倒角量","轮幅外圆直径","齿轮齿顶高变化[k·mn]","齿厚的偏差上限[E_sns]","齿厚的偏差下限[E_sni]","齿顶圆容差上限","齿顶圆容差下限","最大机械加工余量[q_max]","最小机械加工余量[q_min]","Y圆直径[d_y]","刀具类型","齿条刀的齿顶高系数","齿条刀的齿顶圆半径系数","插齿刀齿数","插齿刀加工中心距","插齿刀具齿顶直径","插齿刀基圆直径","插齿刀齿顶形状直径","插齿刀具参数横向压力角[alpha_wt0]"};
 string[] mat={"弹性模量","泊松比","屈服强度","密度","试验齿轮接触疲劳极限应力","试验齿轮弯曲疲劳极限应力","屈服强度","抗拉强度"};
 string[] hard={"材料类型","加工质量","表面硬度(HRC)","芯部硬度(HRC)","表面是否喷丸","是否允许表面出现有限点蚀"};
 string[] app={"轮齿是否反向弯折","是否对接触区进行控制","螺旋线修形方式","齿廓修形是否能够补偿变形","齿坯类型","接触最小安全系数","弯曲最小安全系数"};
 string[] tol={"精度等级","端面节线偏差","齿廓偏差","螺旋线偏差","接触表面粗糙度(Ra)","齿根表面粗糙度(Ra)"};
 for(int g=0;g<2;g++) {var d=p.mGears[g].mDataStorageDict;for(int j=0;j<geo.Length;j++)Put(d,geo[j],x[31*g+j]);for(int j=0;j<8;j++)Put(d,mat[j],x[93+16*g+j]);for(int j=0;j<6;j++)Put(d,hard[j],x[101+16*g+j]-(j==0?1:0));for(int j=0;j<7;j++)Put(d,app[j],x[125+8*g+j]);for(int j=0;j<6;j++)Put(d,tol[j],x[149+6*g+j]);Put(d,"定位面距基准面距离",x[170+2*g]);Put(d,"定位面",x[171+2*g]);}
 var q=p.mGears[0].mDataStorageDict;
 string[] common={"法向模数","压力角","螺旋角","中心距","齿轮副类型","行星轮个数","驱动齿轮","触点间隙[j_bn]"};
 for(int j=0;j<8;j++)Put(q,common[j],x[62+j]/(j==1||j==2?CTANConstantValue.Degree:1));
 string[] pair={"使用系数","均载系数","轴承间距偏移量","润滑油粘度(v40)","修形方法","接触最小安全系数","弯曲最小安全系数"};for(int j=0;j<7;j++)Put(q,pair[j],x[141+j]);
 string[] load={"扭矩","转速","预期寿命"};for(int j=0;j<3;j++)Put(p.mTorque.mDataStorageDict,load[j],x[161+j]);
 string[] ass={"安装类型","是否为刚性轴","太阳轮轴直径","太阳轮齿宽中点至轴承跨距中点距离","轴承跨距"};for(int j=0;j<5;j++)Put(q,ass[j],x[164+j]);Pump();
}
static void Capture(FrameworkElement element,string path) {element.Measure(new Size(1280,860));element.Arrange(new Rect(0,0,1280,860));element.UpdateLayout();Pump();var image=new RenderTargetBitmap(1280,860,96,96,PixelFormats.Pbgra32);image.Render(element);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));using var stream=File.Create(path);png.Save(stream);}
[STAThread] static int Main(string[] args) {
try {
 string installed=Path.GetFullPath(args[1]), evidence=Path.GetFullPath(args[2]);Directory.CreateDirectory(evidence);
 NativeLibrary.SetDllImportResolver(typeof(CTANInvGearPair).Assembly,(name,assembly,path)=>name=="RVReducerBasic.dll"?NativeLibrary.Load(Path.Combine(installed,name)):IntPtr.Zero);
 // Load the actual theme resources without StartupUri launching a second window
 // during Dispatcher pumping; a second page registry would invalidate this test.
 var app=new App();
 app.Resources.MergedDictionaries.Add(new ResourceDictionary {Source=new Uri("pack://application:,,,/HandyControl;component/Themes/SkinDefault.xaml")});
 app.Resources.MergedDictionaries.Add(new ResourceDictionary {Source=new Uri("pack://application:,,,/HandyControl;component/Themes/Theme.xaml")});
 app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
 var window=new MainWindow();window.Width=1280;window.Height=860;
 window.ShowActivated=false;window.ShowInTaskbar=false;window.WindowStartupLocation=WindowStartupLocation.Manual;window.Left=-30000;window.Top=-30000;window.Show();Pump();
 var set=(CTANRVSet)typeof(MainWindow).GetField("mRVElementSet",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!;var pair=set.mInvGearPair;
 var restore=typeof(MainWindow).GetMethod("RestoreProjectData",BindingFlags.Instance|BindingFlags.NonPublic)!;
 using var doc=JsonDocument.Parse(File.ReadAllText(args[0]));var cases=doc.RootElement.GetProperty("cases");
 int start=set.mDivisionIndexList[1,2],next=set.mDivisionIndexList[2,2];
 Console.WriteLine($"LAYOUT gear={start} next={next} requiredEnd={start+284}");Check(next>=start+284,"gear/cycloid output regions do not overlap");
 pair.mTreeViewItem.IsSelected=true;Pump();var button=(Button)window.FindName("CalButton");
 Check(CTANInvGearPair.mDivisionIndexList[1]==2*CTANInvGear.mOutPutHeadName.Length/2,"reserved output count matches both UI rows");
 var snapshot=JsonDocument.Parse(RVReducerDesignApp.Services.WholeMachineSnapshot.CaptureJson(set,recompute:false));
 Check(snapshot.RootElement.GetProperty("arrays").GetProperty("div")[8].GetInt32()>=start+284,"whole-machine snapshot preserves nonoverlap");
 Check(RVReducerDesignApp.Services.WholeMachineSnapshot.CurrentSet==null && !RVReducerDesignApp.Services.CurrentMachineCalc.CalcPart("渐开线齿轮副").Ok,"unregistered auxiliary path reports unavailable, not successful strength");
 if(args.Length>3) {
  string path=Path.GetFullPath(args[3]);string name=Path.GetFileNameWithoutExtension(path);
  bool invalid=name.StartsWith("invalid-");var c=cases.GetProperty(invalid?"baseline":name);
  var expectedInput=c.GetProperty("input").EnumerateArray().Select(v=>v.GetDouble()).ToArray();
  if(invalid) expectedInput[154+6*int.Parse(name.Split('-')[1])]=8;
  restore.Invoke(window,new object[]{AppDataStorage.LoadAllDataFromPath(path)});Pump();button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  var input=set.mInputDoubleDataStorage.Skip(set.mDivisionIndexList[1,1]).Take(174).ToArray();
  Check(Enumerable.Range(0,174).All(i=>Math.Abs(input[i]-expectedInput[i])<=1e-10*Math.Max(1,Math.Abs(expectedInput[i]))),"cold reopen restores 174 inputs "+name);
  var output=set.mOutputDoubleDataStorage.Skip(start).Take(284).ToArray();
  var reason=RvCalc.GearStrengthResultStatus.InvalidReason(output);
  Check((reason!=null)==invalid,"cold reopen valid/rejected status "+name);
  if(!invalid) {
   Check(output.All(double.IsFinite),"cold valid 284 finite "+name);
   foreach(var e in c.GetProperty("expected").EnumerateObject())Check(Math.Abs(output[int.Parse(e.Name)]-e.Value.GetDouble())<1e-6,"cold independent stress "+e.Name);
  }
  File.WriteAllText(Path.Combine(evidence,"cold-result.json"),JsonSerializer.Serialize(new {failures=Failures,caseName=name,invalid,reason}));
  window.Close();app.Shutdown();return Failures.Count==0?0:1;
 }

 var outputs=new Dictionary<string,double[]>();
 foreach(var c in cases.EnumerateObject()) {
  var input=c.Value.GetProperty("input").EnumerateArray().Select(v=>v.GetDouble()).ToArray();Fill(pair,input);pair.UpdateDllInputDoubleList();
  var actual=set.mInputDoubleDataStorage.Skip(set.mDivisionIndexList[1,1]).Take(174).ToArray();
  var diff=Enumerable.Range(0,174).Where(i=>Math.Abs(actual[i]-input[i])>1e-10*Math.Max(1,Math.Abs(input[i]))).ToArray();Check(diff.Length==0,c.Name+" UI-to-native 174 inputs"+string.Join(",",diff));
  var sentinel=Enumerable.Repeat(-7654321.25,12).ToArray();Array.Copy(sentinel,0,set.mOutputDoubleDataStorage,next,12);
  button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(set.mOutputDoubleDataStorage.Skip(next).Take(12).SequenceEqual(sentinel),c.Name+" leaves following output region unchanged");
  var output=set.mOutputDoubleDataStorage.Skip(start).Take(284).ToArray();outputs[c.Name]=output;Check(output.All(double.IsFinite),c.Name+" all 284 outputs finite");
  foreach(var expected in c.Value.GetProperty("expected").EnumerateObject())Check(Math.Abs(output[int.Parse(expected.Name)]-expected.Value.GetDouble())<1e-6,c.Name+" independent stress baseline "+expected.Name);
  for(int g=0;g<2;g++)for(int j=0;j<6;j++)Check(pair.mGears[g].mDataStorageDict[CTANInvGear.mOutStressName[2*j]].OutValue==Math.Round(output[142*g+j],4,MidpointRounding.AwayFromZero),c.Name+" displayed stress "+g+"/"+j);
  var path=Path.Combine(evidence,c.Name+".json");AppDataStorage.SaveAllData(null,MainWindow.sPageIDDict.Values,path);
  Put(pair.mGears[0].mDataStorageDict,"设计齿宽",9);Put(pair.mTorque.mDataStorageDict,"扭矩",1);restore.Invoke(window,new object[]{AppDataStorage.LoadAllDataFromPath(path)});Pump();button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  var reloadInput=set.mInputDoubleDataStorage.Skip(set.mDivisionIndexList[1,1]).Take(174).ToArray();
  var reloadOutput=set.mOutputDoubleDataStorage.Skip(start).Take(284).ToArray();
  var reloadDiff=Enumerable.Range(0,174).Where(i=>actual[i]!=reloadInput[i]).Select(i=>new {index=i,before=actual[i],after=reloadInput[i]}).ToArray();
  File.WriteAllText(Path.Combine(evidence,c.Name+"-reload.json"),JsonSerializer.Serialize(new {inputDifferences=reloadDiff,outputDifferences=Enumerable.Range(0,284).Where(i=>output[i]!=reloadOutput[i]).Select(i=>new {index=i,before=output[i],after=reloadOutput[i]})},new JsonSerializerOptions {NumberHandling=System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals}));
  Check(output.SequenceEqual(reloadOutput),c.Name+" save/reload/recalculate 284 exact outputs");
 }
 var fixture=cases.GetProperty("baseline").GetProperty("input").EnumerateArray().Select(v=>v.GetDouble()).ToArray();Fill(pair,fixture);button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
 var notice=(TextBlock)typeof(CTANInvGearPair).GetField("mGeometryNotice",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(pair)!;
 Check(!notice.Text.Contains("关键强度结果无效"),"valid UI notice");
 var outputTab=(TabItem)window.FindName("mOutputTab");outputTab.IsSelected=true;Pump();Capture((FrameworkElement)window.Content,Path.Combine(evidence,"valid-ui.png"));
 var validOutput=set.mOutputDoubleDataStorage.Skip(start).Take(284).ToArray();
 foreach(int g in new[]{0,1}) {
  Fill(pair,fixture);Put(pair.mGears[g].mDataStorageDict,"齿根表面粗糙度(Ra)",8);button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
  Check(double.IsNaN(pair.mGears[g].mDataStorageDict["许用弯曲应力"].OutValue),"invalid root Ra visible as NaN gear="+g);
  Check(notice.Text.Contains("不可用于验算") && notice.Foreground.ToString()==Brushes.DarkRed.ToString(),"invalid UI red rejection gear="+g);
  File.WriteAllText(Path.Combine(evidence,"invalid-notice-"+g+".txt"),notice.Text);Capture((FrameworkElement)window.Content,Path.Combine(evidence,"invalid-ui-"+g+".png"));
  var path=Path.Combine(evidence,"invalid-"+g+".json");AppDataStorage.SaveAllData(null,MainWindow.sPageIDDict.Values,path);Fill(pair,fixture);restore.Invoke(window,new object[]{AppDataStorage.LoadAllDataFromPath(path)});Pump();button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();Check(notice.Text.Contains("不可用于验算"),"invalid save/reload retains rejection gear="+g);
 }
 // Reuse EC-11's existing z=100/200, mn=4, beta=15°, tiny rack radius rejection case.
 var ysInput=(double[])fixture.Clone();int z=100;double mn=4,beta=Math.PI/12;
 ysInput[0]=z;ysInput[31]=2*z;ysInput[62]=mn;ysInput[63]=Math.PI/9;ysInput[64]=beta;ysInput[65]=3*z*mn/(2*Math.Cos(beta));ysInput[161]=400;ysInput[162]=360;ysInput[163]=1e5/(60*360);
 for(int g=0;g<2;g++) {int off=31*g,teeth=g==0?z:2*z;var values=new Dictionary<int,double>{{2,40},{3,1},{4,0},{5,.25},{6,.001},{10,0},{13,0},{21,teeth*mn/Math.Cos(beta)},{22,0},{23,1.25},{24,.001}};foreach(var v in values)ysInput[off+v.Key]=v.Value;foreach(int j in new[]{7,12,14,15,16,17,18,19,20})ysInput[off+j]=0;}
 Fill(pair,ysInput);button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();
 Check(double.IsNaN(pair.mGears[1].mDataStorageDict["计算弯曲应力"].OutValue),"YS rejection reaches real UI output");
 var geometryStatus=new int[2];typeof(CTANInvGearPair).GetMethod("GetInvGearGeometryStatus",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,new object[]{geometryStatus});
 Check(geometryStatus.All(v=>v==0),"YS rejection independent of geometry failure flags");
 Check(notice.Text.Contains("不可用于验算") && notice.Foreground.ToString()==Brushes.DarkRed.ToString(),"YS rejection shown in red despite valid geometry flags");
 File.WriteAllText(Path.Combine(evidence,"ys-reject-notice.txt"),notice.Text);Capture((FrameworkElement)window.Content,Path.Combine(evidence,"ys-reject-ui.png"));
 Fill(pair,fixture);button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();Check(!notice.Text.Contains("关键强度结果无效") && validOutput.SequenceEqual(set.mOutputDoubleDataStorage.Skip(start).Take(284)),"valid recovery removes stale rejection and restores outputs");
 File.WriteAllText(Path.Combine(evidence,"result.json"),JsonSerializer.Serialize(new { failures=Failures, layout=new{start,next,requiredEnd=start+284}, outputs }));
 window.Close();app.Shutdown();return Failures.Count==0?0:1;
} catch(Exception ex) {Console.Error.WriteLine(ex);return 2;} }
}
