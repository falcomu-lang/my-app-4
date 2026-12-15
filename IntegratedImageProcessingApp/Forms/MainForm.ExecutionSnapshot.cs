using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using IntegratedImageProcessingApp.Services;

namespace IntegratedImageProcessingApp.Forms
{
    public partial class MainForm
    {
        // AsyncLocal follows this run's awaits, Task.Run work and dispatched callbacks.
        // Independent UI events continue to read the editable model.
        private readonly AsyncLocal<InspectionExecutionSettings> inspectionExecutionSettings =
            new AsyncLocal<InspectionExecutionSettings>();
        private SystemParameterSettings editableSystemParameters;
        private InspectionExecutionSettings runningInspectionSettings;
        private readonly object deferredSettingsLock = new object();
        private readonly Dictionary<string, Action> deferredSettingsInvalidations = new Dictionary<string, Action>();

        private bool DeferInspectionSettingsInvalidation(string key, Action invalidate)
        {
            lock (deferredSettingsLock)
            {
                if (runningInspectionSettings == null || inspectionExecutionSettings.Value != null ||
                    runningInspectionSettings.RecipeGeneration != Interlocked.CompareExchange(ref detectionRecipeGeneration, 0, 0)) return false;
                deferredSettingsInvalidations[key] = invalidate;
                return true;
            }
        }

        private bool IsIndependentProcessingDuringInspection()
        {
            lock (deferredSettingsLock)
            {
                return (isDetectionRecipeTransitionInProgress || runningInspectionSettings != null) &&
                    inspectionExecutionSettings.Value == null;
            }
        }

        private sealed class InspectionExecutionSettings
        {
            public SystemParameterSettings Original { get; private set; }
            public SystemParameterSettings Working { get; private set; }
            public InspectionHistoryExecutionSnapshot Device { get; private set; }
            public string ParameterId { get; private set; }
            public string VisionAutoSdkDirectory { get; private set; }
            public string RecipeName { get; private set; }
            public InspectionImageFile InputFile { get; private set; }
            public int RecipeGeneration { get; set; }

            public InspectionExecutionSettings(SystemParameterSettings source, string parameterId,
                InspectionHistoryExecutionSnapshot device, InspectionImageFile inputFile, string visionAutoSdkDirectory)
            {
                Original = (SystemParameterSettings)CloneObjectDetectionResultReviewModel(source);
                Working = (SystemParameterSettings)CloneObjectDetectionResultReviewModel(Original);
                ParameterId = parameterId;
                VisionAutoSdkDirectory = visionAutoSdkDirectory ?? string.Empty;
                Device = device;
                Device.RunId = Guid.NewGuid().ToString("N");
                RecipeName = Original.ObjectDetectionParameters.FirstOrDefault(item => item != null && item.Id == parameterId)?.DisplayName;
                try
                {
                    var entry = new DetectionRecipeCatalogService(AppDomain.CurrentDomain.BaseDirectory).LoadParameterList()
                        .FirstOrDefault(item => item.Id == Original.ActiveDetectionRecipeId);
                    if (entry != null && !string.IsNullOrWhiteSpace(entry.DisplayName)) RecipeName = entry.DisplayName;
                }
                catch (Exception error) { System.Diagnostics.Debug.WriteLine("Using captured parameter name for run: " + error); }
                if (Working.ObjectDetectionParameters.Count(item => item != null && item.Id == parameterId) != 1)
                    throw new InvalidOperationException("本次檢測參數 ID 不存在或重複，未開始檢測。");
                if (inputFile != null && string.Equals(inputFile.OriginalPath, Original.LastImagePath,
                    StringComparison.OrdinalIgnoreCase)) InputFile = inputFile.Retain();
            }
        }

        private SystemParameterSettings systemParameters
        {
            get
            {
                InspectionExecutionSettings run = inspectionExecutionSettings.Value;
                return run == null ? editableSystemParameters : run.Working;
            }
            set { editableSystemParameters = value; }
        }

        private ObjectDetectionParameterSettings ResolveInspectionExecutionParameter(
            ObjectDetectionParameterSettings selected)
        {
            InspectionExecutionSettings run = inspectionExecutionSettings.Value;
            return run == null ? selected : run.Working.ObjectDetectionParameters
                .Single(item => item != null && item.Id == run.ParameterId);
        }

        private enum InspectionRunSource { Manual, Camera, HistoryRerun }

        private async Task RunObjectDetectionResultReviewAsync(
            InspectionRunSource source = InspectionRunSource.Manual,
            bool preserveCurrentSnapshot = false, bool recordHistory = false)
        {
            if (isDetectionRecipeTransitionInProgress || isObjectDetectionResultReviewRunning) return;
            lock (deferredSettingsLock) { if (runningInspectionSettings != null) return; }
            var choice = objectDetectionResultReviewParameterComboBox == null ? null :
                objectDetectionResultReviewParameterComboBox.SelectedItem as ResultReviewParameterChoice;
            if (choice == null || choice.Parameter == null)
            {
                SetObjectDetectionResultReviewStatus("請先選擇檢測參數。");
                return;
            }

            InspectionExecutionSettings captured;
            try
            {
                captured = new InspectionExecutionSettings(editableSystemParameters, choice.Parameter.Id,
                    CaptureInspectionExecutionSettings(), activeInspectionFile, cameraDeviceSettings?.VisionAutoSdkDirectory);
            }
            catch (Exception error)
            {
                SetObjectDetectionResultReviewStatus("無法固定本次檢測設定：" + error.Message);
                return;
            }

            InspectionExecutionSettings previous = inspectionExecutionSettings.Value;
            captured.RecipeGeneration = Interlocked.CompareExchange(ref detectionRecipeGeneration, 0, 0);
            lock (deferredSettingsLock) { runningInspectionSettings = captured; }
            inspectionExecutionSettings.Value = captured;
            using (BeginInspectionWork())
            try
            {
                await RunObjectDetectionResultReviewCoreAsync(
                    isInspectionHistoryRerunActive ? InspectionRunSource.HistoryRerun : source,
                    preserveCurrentSnapshot, recordHistory);
            }
            finally
            {
                if (captured.InputFile != null) captured.InputFile.Release();
                inspectionExecutionSettings.Value = previous;
                Action[] pending;
                lock (deferredSettingsLock)
                {
                    runningInspectionSettings = null;
                    pending = isDetectionRecipeTransitionInProgress ? new Action[0] :
                        deferredSettingsInvalidations.Values.ToArray();
                    if (!isDetectionRecipeTransitionInProgress) deferredSettingsInvalidations.Clear();
                }
                // A Recipe transition will invalidate all caches after every old worker exits.
                // Do not let edit cleanup race workers still unwinding cancellation.
                foreach (Action invalidate in pending)
                {
                    try { invalidate(); }
                    catch (Exception error) { SetCameraInspectionStatus("下一次檢測的快取失效處理失敗：" + error.Message); }
                }
                // Invalidating editable caches may clear shared display controls. The completed
                // review owns its own sources/results and must remain visible after that cleanup.
                if (!isDetectionRecipeTransitionInProgress && pending.Length > 0 && captured.RecipeGeneration ==
                    Interlocked.CompareExchange(ref detectionRecipeGeneration, 0, 0))
                {
                    RestoreObjectDetectionResultReviewSnapshotDisplays();
                }
            }
        }

        private void DrainDeferredInspectionSettingsInvalidations()
        {
            Action[] pending;
            lock (deferredSettingsLock)
            {
                pending = deferredSettingsInvalidations.Values.ToArray();
                deferredSettingsInvalidations.Clear();
            }
            foreach (Action invalidate in pending)
            {
                try { invalidate(); }
                catch (Exception error) { SetCameraInspectionStatus("快取失效處理失敗：" + error.Message); }
            }
        }
    }
}
