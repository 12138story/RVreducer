param(
  [Parameter(Mandatory=$true)][string]$CasesPath,
  [Parameter(Mandatory=$true)][string]$DllPath,
  [Parameter(Mandatory=$true)][string]$OutputPath,
  [switch]$WithStiffness
)
$ErrorActionPreference='Stop'
if (-not ('ZbzdNative' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class ZbzdNative {
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
  public static extern IntPtr LoadLibraryW(string path);
  [DllImport("kernel32.dll", CharSet=CharSet.Ansi, SetLastError=true)]
  public static extern IntPtr GetProcAddress(IntPtr h, string name);
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
  public static extern bool SetDllDirectoryW(string path);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
  public delegate void StressDel(int[] div, double[] inp, double[] outp);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
  public delegate void StiffDel(double[] outp);
  public static IntPtr Handle;
  public static void Load(string path) {
    Handle = LoadLibraryW(path);
    if (Handle == IntPtr.Zero) throw new Exception("LoadLibrary failed: " + Marshal.GetLastWin32Error());
  }
  public static StressDel GetStress(string name) {
    IntPtr p = GetProcAddress(Handle, name);
    if (p == IntPtr.Zero) throw new Exception("missing export " + name);
    return (StressDel)Marshal.GetDelegateForFunctionPointer(p, typeof(StressDel));
  }
  public static StiffDel GetStiff(string name) {
    IntPtr p = GetProcAddress(Handle, name);
    if (p == IntPtr.Zero) return null;
    return (StiffDel)Marshal.GetDelegateForFunctionPointer(p, typeof(StiffDel));
  }
}
'@
}
$depDirs = @(
  'D:\Workspace\iso6336_review\eq60_fix\after\bin',
  'D:\Workspace\softdevelop\RV\BasicCal\RVReducerBasic - OptimizationTest\RVReducerDesignApp\bin\Debug\net8.0-windows',
  'D:\Workspace\softdevelop\RV\BasicCal\RVReducerBasic - OptimizationTest\RVAutoTest\bin\Debug\net8.0-windows',
  'C:\Program Files (x86)\Intel\oneAPI\mkl\2026.1\bin',
  'D:\Workspace\softdevelop\RV\mysql-8.0.37-winx64\mysql-8.0.37-winx64\bin'
)
$env:PATH = ($depDirs -join ';') + ';' + $env:PATH
$null = [ZbzdNative]::SetDllDirectoryW((Split-Path -Parent $DllPath))
[ZbzdNative]::Load($DllPath)
$stress = [ZbzdNative]::GetStress('CalInvGearStress2')
$stiff = if ($WithStiffness) { [ZbzdNative]::GetStiff('ExistingObservedStiffness') } else { $null }
$cases = Get-Content -Raw -Encoding UTF8 $CasesPath | ConvertFrom-Json
$div = [int[]]$cases.divide
$results = [System.Collections.Generic.List[object]]::new()
function SafeVal([double]$x) {
  if ([double]::IsNaN($x) -or [double]::IsInfinity($x)) { return $null }
  return $x
}
foreach ($c in $cases.cases) {
  $inp = [double[]]($c.input | ForEach-Object { [double]$_ })
  $out = New-Object 'double[]' 284
  $stress.Invoke($div, $inp, $out)
  $outSafe = [object[]]::new(284)
  for ($i=0; $i -lt 284; $i++) { $outSafe[$i] = SafeVal $out[$i] }
  $stiffSafe = $null
  if ($null -ne $stiff) {
    $st = New-Object 'double[]' 25
    $stiff.Invoke($st)
    $stiffSafe = [object[]]::new(25)
    for ($i=0; $i -lt 25; $i++) { $stiffSafe[$i] = SafeVal $st[$i] }
  }
  $results.Add([pscustomobject]@{ id = $c.id; out = $outSafe; stiffness = $stiffSafe })
}
$payload = [pscustomobject]@{ dll = $DllPath; cases = $results }
$json = $payload | ConvertTo-Json -Depth 6 -Compress
[System.IO.File]::WriteAllText($OutputPath, $json, [System.Text.UTF8Encoding]::new($false))
Write-Output ("observed " + $results.Count + " cases from " + $DllPath)
