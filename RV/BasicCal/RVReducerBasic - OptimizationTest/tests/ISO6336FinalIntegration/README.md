# Q06 existing-code integration

Windows x64 / STA. Build outside the original application directory:

```powershell
dotnet build tests/ISO6336FinalIntegration/ISO6336FinalIntegration.csproj -o D:/Workspace/iso6336_review/q06_dec14/harness
```

Run with: fixture JSON, original installed application directory, evidence output directory, and optionally an existing saved project JSON for a fresh-process reopen. Set the normal MKL/MySQL/native dependency PATH. The native resolver explicitly loads the installed DLL. For installation acceptance, copy the installed RVReducerDesignApp.dll/PDB and RvCalc.dll/PDB into the harness after building and verify SHA256 equality.

The harness creates one real MainWindow offscreen, dispatches the actual Calculate button event, verifies inputs, independent stress fixture values, rounded UI fields, neighbouring-region sentinels, save/reload/recalculation, invalid-result notice and recovery. It renders actual WPF content to PNG. It uses actual theme resources without App.InitializeComponent/StartupUri, which would otherwise launch a second window during dispatcher pumping and duplicate the page registry.

Evidence uses external temporary projects only. Valid/rejected numerical paths are counted separately. This does not certify all manual dialogs, DPI/keyboard/accessibility combinations, or ISO applicability outside the bounded cases. The auxiliary CurrentMachineCalc path is recorded as unregistered, not certified as an active calculation route.
