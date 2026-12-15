using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using IntegratedImageProcessingApp.Services;

namespace IntegratedImageProcessingApp.Forms
{
    public partial class MainForm
    {
        private readonly InspectionPersistenceQueue inspectionImageSaveQueue = new InspectionPersistenceQueue(2);
        private readonly InspectionPersistenceQueue inspectionHistorySaveQueue = new InspectionPersistenceQueue(128);
        private readonly ConcurrentDictionary<string, TaskCompletionSource<string>> pendingImageSaveResults =
            new ConcurrentDictionary<string, TaskCompletionSource<string>>(StringComparer.OrdinalIgnoreCase);
        private volatile bool isInspectionShutdownRequested;
        private bool inspectionShutdownCompleted;
        private InspectionHistoryExecutionSnapshot activeInspectionExecutionSnapshot;
        private int historyRecoveryQueued;
        private DateTime lastHistoryRecoveryAttemptUtc;
        private readonly ConcurrentDictionary<string, byte> reservedHistoryBatches = new ConcurrentDictionary<string, byte>();
        private System.Windows.Forms.Timer historyRecoveryTimer;

        private void StartHistoryRecovery()
        {
            if (historyRecoveryTimer != null) return;
            historyRecoveryTimer = new System.Windows.Forms.Timer { Interval = 30000 };
            historyRecoveryTimer.Tick += delegate { EnsureHistoryRecoveryQueued(inspectionHistoryStore, true); };
            historyRecoveryTimer.Start();
            EnsureHistoryRecoveryQueued(inspectionHistoryStore, true);
        }

        private void EnsureHistoryRecoveryQueued(InspectionHistoryStore store, bool scheduled = false)
        {
            if (isInspectionShutdownRequested || (!scheduled && (DateTime.UtcNow - lastHistoryRecoveryAttemptUtc).TotalSeconds < 30) ||
                Interlocked.CompareExchange(ref historyRecoveryQueued, 1, 0) != 0) return;
            if (!inspectionHistorySaveQueue.TryEnqueue(delegate
            {
                try
                {
                    var issues = new List<string>();
                    int recovered = store.RecoverPendingBatches(PostSavedInspectionHistoryBatch, reservedHistoryBatches.ContainsKey, issues.Add);
                    int remaining = store.PendingBatchCount;
                    if (recovered > 0 || remaining > 0 || issues.Count > 0)
                    {
                        string status = "歷史補寫：完成 " + recovered + " 筆；待重試 " + remaining + " 筆。";
                        if (issues.Count > 0)
                        {
                            status += " " + issues[0];
                            try
                            {
                                store.WriteRecoveryIssues(issues);
                                status += " 詳見 history/last-recovery-errors.txt。";
                            }
                            catch (Exception error) { status += " 補寫診斷檔無法保存：" + error.Message; }
                        }
                        SetCameraInspectionStatus(status);
                    }
                }
                catch (Exception error) { SetCameraInspectionStatus("歷史補寫暫停，稍後重試：" + error.Message); }
                finally { Interlocked.Exchange(ref historyRecoveryQueued, 0); }
            })) Interlocked.Exchange(ref historyRecoveryQueued, 0);
            else lastHistoryRecoveryAttemptUtc = DateTime.UtcNow;
        }

        private InspectionHistoryExecutionSnapshot CaptureInspectionExecutionSettings()
        {
            if (inspectionExecutionSettings.Value != null)
                return (InspectionHistoryExecutionSnapshot)CloneObjectDetectionResultReviewModel(inspectionExecutionSettings.Value.Device);
            return new InspectionHistoryExecutionSnapshot
            {
                XMillimetersPerPixel = GetCameraXMillimetersPerPixel(),
                YMillimetersPerPixel = GetCameraYMillimetersPerPixel(),
                MillimeterConversionEnabled = IsCameraMillimeterConversionEnabled(),
                SoftwareId = cameraDeviceSettings == null ? 0 : cameraDeviceSettings.SoftwareId,
                ProgramName = cameraDeviceSettings == null ? string.Empty : cameraDeviceSettings.ProgramName,
                ApplicationVersion = typeof(MainForm).Assembly.GetName().Version.ToString()
            };
        }

        private bool HasActiveInspectionWork()
        {
            lock (inspectionWorkLock)
            {
                if (activeInspectionWork != 0 || isDetectionRecipeTransitionInProgress) return true;
            }
            return Interlocked.CompareExchange(ref cameraInspectionFrameInFlight, 0, 0) != 0 ||
                isObjectDetectionResultReviewRunning ||
                Interlocked.CompareExchange(ref inspectionOverviewCameraImageUpdateInFlight, 0, 0) != 0;
        }

        private async Task WaitForPersistenceAsync(Task work, CancellationToken token, Label progress)
        {
            while (!work.IsCompleted)
            {
                token.ThrowIfCancellationRequested();
                progress.Text = "正在保存已接納資料...\r\n原圖工作：" + inspectionImageSaveQueue.OutstandingCount +
                    "；歷史工作：" + inspectionHistorySaveQueue.OutstandingCount + "\r\n可取消關閉，已接納的保存工作仍會繼續。";
                await Task.WhenAny(work, Task.Delay(250, token));
            }
            token.ThrowIfCancellationRequested();
            await work;
        }

        private void RestoreAfterCancelledShutdown()
        {
            inspectionImageSaveQueue.ResumeAccepting();
            inspectionHistorySaveQueue.ResumeAccepting();
            isInspectionShutdownRequested = false;
            Enabled = true;
            UpdateInspectionOverviewCameraButtons();
        }

        protected override async void OnFormClosing(FormClosingEventArgs e)
        {
            if (inspectionShutdownCompleted)
            {
                base.OnFormClosing(e);
                if (e.Cancel)
                {
                    inspectionShutdownCompleted = false;
                    RestoreAfterCancelledShutdown();
                }
                return;
            }
            base.OnFormClosing(e);
            if (e.Cancel) return;
            e.Cancel = true;
            if (isInspectionShutdownRequested) return;
            isInspectionShutdownRequested = true;
            var cancellation = new CancellationTokenSource();
            var progressWindow = new Form
            {
                Text = "等待檢測與保存完成", Width = 470, Height = 210,
                StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false
            };
            var progress = new Label { Dock = DockStyle.Fill, Padding = new Padding(16), Text = "正在停止取像，等待目前檢測完成..." };
            var cancelClose = new Button { Dock = DockStyle.Bottom, Height = 36, Text = "取消關閉（保存工作繼續）" };
            bool releasingProgressWindow = false;
            cancelClose.Click += delegate { cancellation.Cancel(); };
            progressWindow.FormClosing += delegate(object sender, FormClosingEventArgs args)
            {
                if (!releasingProgressWindow) { args.Cancel = true; cancellation.Cancel(); }
            };
            progressWindow.Controls.Add(progress);
            progressWindow.Controls.Add(cancelClose);
            progressWindow.Show(this);
            Enabled = false;
            try
            {
                isInspectionOverviewContinuousCaptureActive = false;
                isInspectionOverviewInspectionModeActive = false;
                remoteContinuousCaptureActive = false;
                remoteContinuousInspectionActive = false;
                Interlocked.Exchange(ref remoteInspectionRequested, 0);
                if (cameraCaptureHostControl != null) cameraCaptureHostControl.StopPreview();
                while (HasActiveInspectionWork()) await Task.Delay(100, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                await WaitForPersistenceAsync(Task.WhenAll(inspectionImageSaveQueue.CompleteAsync(),
                    inspectionHistorySaveQueue.CompleteAsync()), cancellation.Token, progress);
                if (cameraCaptureHostControl != null)
                {
                    progress.Text = "正在等待相機模組已排入的存圖完成...";
                    await cameraCaptureHostControl.WaitForPendingSavesAsync(cancellation.Token);
                }
                inspectionShutdownCompleted = true;
            }
            catch (OperationCanceledException)
            {
                statusLabel.Text = "已取消關閉；保存工作繼續，取像／檢測保持停止，可重新啟動。";
            }
            catch (Exception error)
            {
                MessageBox.Show(progressWindow, "關閉前保存尚未完成：" + error.Message,
                    "保存工作", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                releasingProgressWindow = true;
                progressWindow.Dispose();
                cancellation.Dispose();
                if (!inspectionShutdownCompleted)
                {
                    RestoreAfterCancelledShutdown();
                }
            }
            if (inspectionShutdownCompleted) Close();
        }
    }
}
