using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RVReducerDesignApp
{
    internal static class MainBearingIsolatedNative
    {
        private const int InputLength = 12;
        private const int OutputLength = 30;
        private const string SharedLibraryName = "RVReducerBasic.dll";
        private const string EntryPointName = "RecommondMainBearing";

        private static readonly object SyncRoot = new object();

        [DllImport("kernel32.dll", EntryPoint = "GetModuleFileNameW", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        private static extern uint GetModuleFileNameW(IntPtr hModule, StringBuilder lpFilename, uint nSize);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RecommondMainBearingDelegate(ref double indata, ref double outdata);

        internal static void Recommend(double[] input, double[] output)
        {
            if (input == null)
                throw new ArgumentException("主轴承推荐输入数组不能为空。", nameof(input));
            if (input.Length != InputLength)
                throw new ArgumentException("主轴承推荐输入数组长度必须为 12。", nameof(input));
            if (output == null)
                throw new ArgumentException("主轴承推荐输出数组不能为空。", nameof(output));
            if (output.Length != OutputLength)
                throw new ArgumentException("主轴承推荐输出数组长度必须为 30。", nameof(output));

            string sharedLibraryPath = ResolveLoadedSharedLibraryPath();

            string? isolatedDirectory = null;
            string? isolatedDllPath = null;
            bool directoryCreated = false;
            bool fileCreated = false;
            IntPtr isolatedModuleHandle = IntPtr.Zero;

            try
            {
                try
                {
                    DirectoryInfo tempDirectory =
                        Directory.CreateTempSubdirectory("RVReducerMainBearing_");
                    isolatedDirectory = tempDirectory.FullName;
                    directoryCreated = true;
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(
                        "无法创建主轴承推荐隔离临时目录：" + ex.Message, ex);
                }

                isolatedDllPath = Path.Combine(
                    isolatedDirectory,
                    "RVReducerBasic_" + Guid.NewGuid().ToString("N") + ".dll");
                try
                {
                    using (FileStream source = new FileStream(
                        sharedLibraryPath,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete))
                    using (FileStream destination = new FileStream(
                        isolatedDllPath,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None))
                    {
                        fileCreated = true;
                        source.CopyTo(destination);
                    }
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(
                        "无法复制当前进程的 RVReducerBasic.dll 到隔离目录：" + ex.Message, ex);
                }

                lock (SyncRoot)
                {
                    try
                    {
                        isolatedModuleHandle = NativeLibrary.Load(isolatedDllPath);
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException(
                            "无法加载主轴承推荐隔离原生库：" + ex.Message, ex);
                    }
                    if (isolatedModuleHandle == IntPtr.Zero)
                    {
                        throw new InvalidOperationException("无法加载主轴承推荐隔离原生库。");
                    }

                    if (!NativeLibrary.TryGetExport(
                            isolatedModuleHandle,
                            EntryPointName,
                            out IntPtr functionPointer)
                        || functionPointer == IntPtr.Zero)
                    {
                        throw new InvalidOperationException(
                            "主轴承推荐隔离原生库缺少导出函数 RecommondMainBearing。");
                    }

                    RecommondMainBearingDelegate recommend;
                    try
                    {
                        recommend = Marshal.GetDelegateForFunctionPointer<RecommondMainBearingDelegate>(
                            functionPointer);
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException(
                            "无法创建主轴承推荐原生函数委托：" + ex.Message, ex);
                    }

                    try
                    {
                        recommend(ref input[0], ref output[0]);
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException(
                            "主轴承推荐隔离原生调用失败：" + ex.Message, ex);
                    }
                }
            }
            finally
            {
                if (isolatedModuleHandle != IntPtr.Zero)
                {
                    try
                    {
                        NativeLibrary.Free(isolatedModuleHandle);
                    }
                    catch
                    {
                    }
                }

                if (fileCreated && !string.IsNullOrEmpty(isolatedDllPath))
                {
                    try
                    {
                        if (File.Exists(isolatedDllPath))
                            File.Delete(isolatedDllPath);
                    }
                    catch
                    {
                    }
                }

                if (directoryCreated && !string.IsNullOrEmpty(isolatedDirectory))
                {
                    try
                    {
                        if (Directory.Exists(isolatedDirectory)
                            && Directory.GetFileSystemEntries(isolatedDirectory).Length == 0)
                        {
                            Directory.Delete(isolatedDirectory, false);
                        }
                    }
                    catch
                    {
                    }
                }
            }
        }

        private static string ResolveLoadedSharedLibraryPath()
        {
            IntPtr moduleHandle = IntPtr.Zero;
            try
            {
                try
                {
                    moduleHandle = NativeLibrary.Load(
                        SharedLibraryName,
                        typeof(CTANMainBearing).Assembly,
                        null);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(
                        "无法加载当前进程的 RVReducerBasic.dll 以定位实际路径：" + ex.Message, ex);
                }

                if (moduleHandle == IntPtr.Zero)
                {
                    throw new InvalidOperationException(
                        "无法加载当前进程的 RVReducerBasic.dll 以定位实际路径。");
                }

                return GetModulePath(moduleHandle);
            }
            finally
            {
                if (moduleHandle != IntPtr.Zero)
                {
                    try
                    {
                        NativeLibrary.Free(moduleHandle);
                    }
                    catch
                    {
                    }
                }
            }
        }

        private static string GetModulePath(IntPtr moduleHandle)
        {
            for (int capacity = 260; capacity <= 32768; capacity *= 2)
            {
                StringBuilder buffer = new StringBuilder(capacity);
                int bufferCapacity = buffer.Capacity;
                uint length = GetModuleFileNameW(
                    moduleHandle,
                    buffer,
                    (uint)bufferCapacity);
                if (length == 0)
                {
                    int errorCode = Marshal.GetLastWin32Error();
                    throw new InvalidOperationException(
                        "无法获取当前进程 RVReducerBasic.dll 的完整路径（Win32 错误 " + errorCode + "）。");
                }
                if (length < (uint)bufferCapacity)
                {
                    string path = buffer.ToString(0, (int)length);
                    if (string.IsNullOrWhiteSpace(path))
                    {
                        throw new InvalidOperationException(
                            "当前进程 RVReducerBasic.dll 的完整路径为空。");
                    }
                    return path;
                }
            }

            throw new InvalidOperationException(
                "当前进程 RVReducerBasic.dll 的完整路径过长，无法获取。");
        }
    }
}
