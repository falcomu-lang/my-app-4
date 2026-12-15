using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using VisionAuto.Sdk;

namespace IntegratedImageProcessingApp.Services
{
    [Serializable]
    internal sealed class VisionAutoOutcome
    {
        internal string Core, Grade, ErrorCode, Error;
        internal bool Pass;
        internal readonly List<KeyValuePair<string, Rectangle>> Defects = new List<KeyValuePair<string, Rectangle>>();
    }

    // Keep the caller's managed loader independent of all vendor types.
    internal interface IVisionAutoInspector : IDisposable
    {
        string Open(string recipe);
        VisionAutoOutcome Inspect(IntPtr pixels, int width, int height);
    }

    internal sealed class VisionAutoInspector : MarshalByRefObject, IVisionAutoInspector
    {
        private Inspector inspector;

        public override object InitializeLifetimeService() { return null; }

        public string Open(string recipe)
        {
            if (!VisionAutoSdk.IsInitialized)
                VisionAutoSdk.Initialize(new SdkOptions { Device = "Cpu", CpuThreads = 1 });
            inspector = new Inspector(recipe);
            var problems = inspector.RecipeProblems;
            if (problems != null && problems.Length > 0)
                throw new InvalidDataException(string.Join(Environment.NewLine, problems));
            return VisionAutoSdk.CoreVersion;
        }

        public VisionAutoOutcome Inspect(IntPtr pixels, int width, int height)
        {
            var result = inspector.InspectRaw(pixels, width, height, width, 1);
            var outcome = new VisionAutoOutcome
            {
                Core = VisionAutoSdk.CoreVersion, Grade = result.Grade, Pass = result.Pass,
                ErrorCode = result.ErrorCode, Error = result.Error
            };
            if (result.Defects != null)
                foreach (var defect in result.Defects)
                    outcome.Defects.Add(new KeyValuePair<string, Rectangle>(defect.Type ?? string.Empty,
                        new Rectangle(defect.X, defect.Y, defect.Width, defect.Height)));
            return outcome;
        }

        public void Dispose() { inspector?.Dispose(); inspector = null; }
    }

    internal sealed class VisionAutoSession : IDisposable
    {
        private AppDomain sdkDomain;
        private IVisionAutoInspector inspector;
        internal string Core { get; private set; }
        internal string RecipePath { get; private set; }
        internal string RecipeHash { get; private set; }
        internal string SdkDirectory { get; private set; }
        internal bool IsStub { get { return string.Equals(Core, "STUB", StringComparison.OrdinalIgnoreCase); } }

        internal static string ResolveSdkDirectory(string configuredDirectory)
        {
            if (!string.IsNullOrWhiteSpace(configuredDirectory))
                return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, configuredDirectory.Trim().Trim('"')));
            string folder = Environment.GetEnvironmentVariable("VISIONAUTO_SDK_DIR");
            return string.IsNullOrWhiteSpace(folder) ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VisionAuto")
                : Path.GetFullPath(folder);
        }

        internal static string Hash(Stream stream)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        internal VisionAutoSession(string path, string expectedHash, string sdkDirectory, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            SdkDirectory = sdkDirectory;
            string dll = Path.Combine(sdkDirectory, "VisionAuto.Sdk.dll");
            if (!File.Exists(dll)) throw new FileNotFoundException("找不到 VisionAuto SDK：" + dll, dll);
            // The main application and the SDK ship different assemblies with the same OpenCvSharp identity.
            sdkDomain = AppDomain.CreateDomain("VisionAuto SDK", null, new AppDomainSetup
            {
                ApplicationBase = sdkDirectory,
                ConfigurationFile = dll + ".config",
                LoaderOptimization = LoaderOptimization.SingleDomain
            });
            try { LoadRecipe(path, expectedHash, token); }
            catch { Dispose(); throw; }
        }

        internal void LoadRecipe(string path, string expectedHash, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string fullPath = Path.GetFullPath(path);
            using (var file = File.OpenRead(fullPath))
            {
                string hash = Hash(file);
                if (!string.IsNullOrEmpty(expectedHash) && hash != expectedHash)
                    throw new InvalidDataException("VisionAuto Recipe 內容已變更，請在設定分頁重新讀取並確認。");
                var contract = typeof(IVisionAutoInspector);
                var next = (IVisionAutoInspector)sdkDomain.CreateInstanceFromAndUnwrap(contract.Assembly.Location,
                    contract.Namespace + "." + nameof(VisionAutoInspector));
                try
                {
                    string core = CallSdk(() => next.Open(fullPath), token);
                    if (string.IsNullOrWhiteSpace(core)) throw new InvalidDataException("VisionAuto 未回報核心版本。");
                    inspector?.Dispose();
                    inspector = next;
                    next = null;
                    RecipePath = fullPath;
                    RecipeHash = hash;
                    Core = core;
                }
                finally { next?.Dispose(); }
            }
            try
            {
                string logs = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "visionauto");
                Directory.CreateDirectory(logs);
                File.AppendAllText(Path.Combine(logs, DateTime.Today.ToString("yyyyMMdd") + ".log"),
                    DateTime.Now.ToString("O") + " CoreVersion=" + Core + " RecipeSHA256=" + RecipeHash +
                    " SdkDirectory=" + SdkDirectory + Environment.NewLine);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Trace.WriteLine("VisionAuto 診斷檔寫入失敗：" + error.Message);
            }
        }

        private static T CallSdk<T>(Func<T> call, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            int seconds;
            if (!int.TryParse(Environment.GetEnvironmentVariable("VISIONAUTO_TIMEOUT_SECONDS"), out seconds) ||
                seconds < 1 || seconds > int.MaxValue / 1000) seconds = 300;
            var timer = Stopwatch.StartNew();
            T result = call();
            token.ThrowIfCancellationRequested();
            if (timer.Elapsed >= TimeSpan.FromSeconds(seconds))
                throw new IOException("VisionAuto 呼叫耗時超過 " + seconds + " 秒，本次結果已捨棄。");
            return result;
        }

        internal VisionAutoOutcome Inspect(byte[] mono8, int width, int height, CancellationToken token)
        {
            if (mono8 == null || width < 1 || height < 1 || mono8.Length != checked(width * height))
                throw new ArgumentException("Mono8 長度與 ROI 不符。");
            // The synchronous SDK call borrows these pixels, including while cancellation is pending.
            var pixels = GCHandle.Alloc(mono8, GCHandleType.Pinned);
            try { return CallSdk(() => inspector.Inspect(pixels.AddrOfPinnedObject(), width, height), token); }
            finally { pixels.Free(); }
        }

        public void Dispose()
        {
            try { inspector?.Dispose(); }
            finally
            {
                inspector = null;
                if (sdkDomain != null) AppDomain.Unload(sdkDomain);
                sdkDomain = null;
            }
        }
    }
}
