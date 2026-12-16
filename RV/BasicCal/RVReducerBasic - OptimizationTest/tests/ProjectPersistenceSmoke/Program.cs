using System.Reflection;
using System.IO;
using System.Windows;
using RVReducerDesignApp;

internal static class Program
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        Console.WriteLine("PASS: " + message);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            var app = new App();
            app.InitializeComponent();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var window = new MainWindow();
            var restore = typeof(MainWindow).GetMethod("RestoreProjectData", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var set = (CTANRVSet)typeof(MainWindow).GetField("mRVElementSet", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            var page = set.mCrankShaftSystem.mCrankShaft.mShaftDesignPage;
            var gear = set.mInvGearPair.mGears[0];
            var folder = Path.Combine(AppContext.BaseDirectory, "verification", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "project.json");
            gear.mDataStorageDict["法向模数"].Value = 8.125;
            AppDataStorage.SaveAllData(null, MainWindow.sPageIDDict.Values, path);
            var saved = AppDataStorage.LoadAllDataFromPath(path);
            Check(saved.ShaftData == null, "save/reopen a project with no shaft");
            gear.mDataStorageDict["法向模数"].Value = 1;
            restore.Invoke(window, new object[] { saved });
            Check(gear.mDataStorageDict["法向模数"].Value == 8.125, "restore gear parameters with no shaft");
            Check(page.currentShaft == null, "fresh project does not fabricate a shaft");
            var existing = new Shaft(42);
            page.currentShaft = existing;
            restore.Invoke(window, new object[] { saved });
            Check(ReferenceEquals(page.currentShaft, existing), "parameter-only import preserves the current shaft");

            AppDataStorage.SaveAllData(existing, MainWindow.sPageIDDict.Values, path);
            saved = AppDataStorage.LoadAllDataFromPath(path);
            restore.Invoke(window, new object[] { saved });
            Check(page.currentShaft.ShaftId == 42 && !ReferenceEquals(page.currentShaft, existing), "restore a project containing a shaft");
            File.WriteAllText(path, "{\"ShaftData\":null}");
            restore.Invoke(window, new object[] { AppDataStorage.LoadAllDataFromPath(path) });
            Check(page.currentShaft.ShaftId == 42, "legacy project without page dictionary loads safely");

            AppDataStorage.SaveAllData(null, MainWindow.sPageIDDict.Values, path);
            var previous = File.ReadAllBytes(path);
            var key = gear.mDataStorageDict.Keys.First();
            var original = gear.mDataStorageDict[key];
            gear.mDataStorageDict[key] = null!;
            bool rejected = false;
            try { AppDataStorage.SaveAllData(null, MainWindow.sPageIDDict.Values, path); }
            catch (InvalidOperationException) { rejected = true; }
            finally { gear.mDataStorageDict[key] = original; }
            Check(rejected && previous.SequenceEqual(File.ReadAllBytes(path)), "failed save preserves the previous project bytes");

            bool lockedSaveRejected = false;
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                try { AppDataStorage.SaveAllData(null, MainWindow.sPageIDDict.Values, path); }
                catch (IOException) { lockedSaveRejected = true; }
            }
            Check(lockedSaveRejected && previous.SequenceEqual(File.ReadAllBytes(path)), "replacement failure preserves the previous project bytes");
            Check(!Directory.EnumerateFiles(folder, "*.tmp").Any(), "failed replacement cleans up the temporary file");

            File.WriteAllText(path, "{\"PageDictData\":{}}");
            restore.Invoke(window, new object[] { AppDataStorage.LoadAllDataFromPath(path) });
            Check(page.currentShaft.ShaftId == 42, "project with omitted ShaftData loads safely");

            foreach (var input in args)
            {
                restore.Invoke(window, new object[] { AppDataStorage.LoadAllDataFromPath(input) });
                Check(true, "load supplied JSON: " + Path.GetFileName(input));
            }
            window.Close();
            app.Shutdown();
            Console.WriteLine("Verification files: " + folder);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}
