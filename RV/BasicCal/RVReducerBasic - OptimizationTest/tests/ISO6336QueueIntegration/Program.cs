using System.IO;
using System.Text.Json;
using System.Reflection;
using RvCalc;
using RVReducerDesignApp.Services.Agent;
class Program {
static void Check(bool v,string s) { if(!v) throw new Exception(s); Console.WriteLine("PASS "+s); }
[STAThread] static void Main(string[] args) {
 var fixture=JsonDocument.Parse(File.ReadAllText(args[0])).RootElement;
 var input=fixture.GetProperty("cases").GetProperty("baseline").GetProperty("input").EnumerateArray().Select(v=>v.GetDouble()).ToArray();
 var div=fixture.GetProperty("divide").EnumerateArray().Select(v=>v.GetInt32()).ToArray();
 using var runner=new RvCalcRunner(RvInterfaceRegistry.Load(args[1]),args[2]);
 foreach(int gear in new[]{-1,0,1,2}) {
 var data=(double[])input.Clone(); if(gear==0||gear==2)data[154]=8; if(gear==1||gear==2)data[160]=8;
 var result=runner.RunJson("CalInvGearStress2",JsonSerializer.Serialize(new { arrays=new Dictionary<string,object>{{"in",data},{"div",div}} }));
 Check(result.Ok==(gear==-1),"Runner partial invalid gear="+gear);
 var output=result.Arrays["out"];
 var format=typeof(AgentCalcTools).GetMethod("FormatOutput",BindingFlags.NonPublic|BindingFlags.Static)!;
 var text=(string)format.Invoke(null,new object[]{output})!;
 Check(text.Contains("不可用于验算")== (gear!=-1),"Agent invalid notice gear="+gear);
 }
 var valid=Enumerable.Repeat(1.0,284).ToArray(); valid[9]=double.PositiveInfinity;
 Check(GearStrengthResultStatus.InvalidReason(valid)==null,"noncritical infinity allowed");
 for(int g=0;g<2;g++) for(int j=0;j<6;j++) foreach(var bad in new[]{double.NaN,double.PositiveInfinity,double.NegativeInfinity}) {var a=(double[])valid.Clone();a[g*142+j]=bad;Check(GearStrengthResultStatus.InvalidReason(a)!=null,"critical "+g+"/"+j+"/"+bad);}
 Check(GearStrengthResultStatus.InvalidReason(new double[283])!=null,"short output rejected");
 var padded=new double[300];Array.Copy(valid,0,padded,16,284);Check(GearStrengthResultStatus.InvalidReason(padded,16)==null,"WPF storage offset");
 Console.WriteLine("Q04 integration complete");
} }
