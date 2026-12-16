$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$probe = 'D:\Workspace\iso6336_review\eq60_fix\after\bin\Probe.dll'
$product = 'D:\Workspace\softdevelop\RV\BasicCal\RVReducerBasic - OptimizationTest\RVReducerDesignApp\bin\Debug\net8.0-windows\RVReducerBasic.dll'
$cases = Join-Path $here 'cases.json'
$obsProbe = Join-Path $here 'observations_probe.json'
$obsProduct = Join-Path $here 'observations_product.json'
node (Join-Path $here 'prepare_cases.mjs')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& (Join-Path $here 'observe.ps1') -CasesPath $cases -DllPath $probe -OutputPath $obsProbe -WithStiffness
if (-not (Test-Path -LiteralPath $obsProbe)) { exit 1 }
& (Join-Path $here 'observe.ps1') -CasesPath $cases -DllPath $product -OutputPath $obsProduct
if (-not (Test-Path -LiteralPath $obsProduct)) { exit 1 }
node (Join-Path $here 'recompute_and_verify.mjs')
$code = $LASTEXITCODE
Write-Output "verify exit code: $code"
exit $code
