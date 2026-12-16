using System.Text.Json;
using RvCalc;

var registry = RvInterfaceRegistry.Load(args[0]);
using var runner = new RvCalcRunner(registry, args[1]);
using var input = JsonDocument.Parse(File.ReadAllText(args[2]));
var records = new List<object>();
void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
bool Close(double x, double y) => double.IsFinite(x) && double.IsFinite(y) && Math.Abs(x-y) <= 1e-9 * Math.Max(1, Math.Abs(y));
var stressDesc = registry.Find("CalInvGearStress2")!;
var geometryDesc = registry.Find("CalGeometry")!;
Check(stressDesc.Outputs.Single(o => o.Slot=="out[9]").Unit=="mm", "m_x unit");
Check(stressDesc.Outputs.Single(o => o.Slot=="out[14]").Name.Contains("之和"), "sum of shifts label");
Check(geometryDesc.Outputs.Single(o => o.Slot=="out[0]").Unit=="rad", "geometry alphaWt unit");
Check(geometryDesc.Outputs.Single(o => o.Slot=="out[3]").Unit=="rad", "geometry alphaT unit");
foreach (var item in input.RootElement.GetProperty("cases").EnumerateArray()) {
    var data = item.GetProperty("input").EnumerateArray().Select(v=>v.GetDouble()).ToArray();
    var div = input.RootElement.GetProperty("divide").EnumerateArray().Select(v=>v.GetInt32()).ToArray();
    double an = item.GetProperty("alpha_deg").GetDouble(), beta=item.GetProperty("beta_deg").GetDouble();
    string Raw(double[] v) => JsonSerializer.Serialize(new {arrays=new Dictionary<string,object>{{"in",v},{"div",div}}});
    var direct = runner.RunJson("CalInvGearStress2", Raw(data));
    var semantic = runner.RunJson("CalInvGearStress2", JsonSerializer.Serialize(new {arrays=new Dictionary<string,object>{{"in",data},{"div",div}},pressureAngle=an,helixAngle=beta}));
    Check(direct.Errors.Count==0 && semantic.Errors.Count==0,"stress call errors");
    var a=direct.Arrays["out"]; var b=semantic.Arrays["out"];
    Check(a.All(double.IsFinite) && b.All(double.IsFinite),"nonfinite stress fixture");
    Check(a.Zip(b).All(v=>Close(v.First,v.Second)),"semantic degrees/raw radians mismatch");
    var geoInput=data.Take(71).ToArray();geoInput[63]=an;geoInput[64]=beta;
    var geo=runner.RunJson("CalGeometry",Raw(geoInput));
    Check(geo.Errors.Count==0,"geometry call errors");var c=geo.Arrays["out"];
    Check(c.All(double.IsFinite),"nonfinite geometry fixture");
    double radians=beta*Math.PI/180, alpha=an*Math.PI/180;
    double at=Math.Atan(Math.Tan(alpha)/Math.Cos(radians));
    double aw=item.GetProperty("reference_aw_angle").GetDouble();
    Check(Close(c[3],at) && Close(c[0],aw),"geometry raw angle formula");
    Check(Close(a[10],at*180/Math.PI) && Close(a[11],aw*180/Math.PI),"stress output degrees");
    Check(Close(a[9],data[62]/Math.Sin(radians)) && Close(a[151],a[9]),"axial module formula");
    Check(Close(a[14],data[4]+data[35]) && Close(a[156],a[14]),"out14 is sum of profile shifts");
    Check(semantic.Outputs.Single(o=>o.Slot=="out[9]").Name.Contains("轴向模数"),"result label");
    records.Add(new {an,beta,raw_stress_radians=new[]{data[63],data[64]},geometry_output_radians=new[]{c[0],c[3]},stress_output_degrees=new[]{a[10],a[11]},axial_module=a[9],shift_sum=a[14],all_finite=true,stress_outputs_compared=a.Length});
}
File.WriteAllText(args[3],JsonSerializer.Serialize(new {cases=records.Count,native_calls=records.Count*3,errors=Array.Empty<string>(),records},new JsonSerializerOptions{WriteIndented=true}));
Console.WriteLine($"PASS {records.Count} angle/index cases, {records.Count*3} actual Runner/native calls");
