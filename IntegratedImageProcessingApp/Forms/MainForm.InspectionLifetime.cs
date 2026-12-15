using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace IntegratedImageProcessingApp.Forms
{
    public partial class MainForm
    {
        private readonly object inspectionWorkLock = new object();
        private int activeInspectionWork;
        private TaskCompletionSource<bool> inspectionWorkIdle = CreateCompletedInspectionWork();
        private volatile bool isDetectionRecipeTransitionInProgress;

        private static TaskCompletionSource<bool> CreateCompletedInspectionWork()
        {
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            completion.SetResult(true);
            return completion;
        }

        private sealed class InspectionWorkLease : IDisposable
        {
            private Action release;
            public InspectionWorkLease(Action release) { this.release = release; }
            public void Dispose()
            {
                Action action = Interlocked.Exchange(ref release, null);
                if (action != null) action();
            }
        }

        private IDisposable BeginInspectionWork()
        {
            lock (inspectionWorkLock)
            {
                if (activeInspectionWork++ == 0)
                    inspectionWorkIdle = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            return new InspectionWorkLease(delegate
            {
                lock (inspectionWorkLock)
                {
                    if (--activeInspectionWork == 0) inspectionWorkIdle.TrySetResult(true);
                }
            });
        }

        private async Task RunTrackedInspectionOperationAsync(Func<Task> operation)
        {
            using (BeginInspectionWork()) { await operation(); }
        }

        // Count the actual task, including cancellation before its delegate starts.
        private async Task RunInspectionWorker(Action operation, CancellationToken token = default(CancellationToken))
        {
            using (BeginInspectionWork()) { await Task.Run(operation, token).ConfigureAwait(false); }
        }

        private async Task<T> RunInspectionWorker<T>(Func<T> operation,
            CancellationToken token = default(CancellationToken))
        {
            using (BeginInspectionWork()) { return await Task.Run(operation, token).ConfigureAwait(false); }
        }

        private async Task RunLongRunningInspectionWorker(Action operation, CancellationToken token,
            TaskCreationOptions options, TaskScheduler scheduler)
        {
            using (BeginInspectionWork())
            {
                await Task.Factory.StartNew(operation, token, options, scheduler).ConfigureAwait(false);
            }
        }

        // Worker completion posted to WinForms owns its own lease. A finished CPU task
        // alone is insufficient: its UI callback may still transfer/dispose native results.
        private IAsyncResult BeginInspectionWorkerCallback(Action callback)
        {
            IDisposable lease = BeginInspectionWork();
            try
            {
                return BeginInvoke(new Action(delegate
                {
                    using (lease) { callback(); }
                }));
            }
            catch { lease.Dispose(); throw; }
        }

        private IAsyncResult BeginInspectionWorkerAsyncCallback(Func<Task> callback)
        {
            IDisposable lease = BeginInspectionWork();
            try
            {
                return BeginInvoke(new Action(async delegate
                {
                    using (lease) { await callback(); }
                }));
            }
            catch { lease.Dispose(); throw; }
        }

        private bool IsInspectionParameterCurrent(string parameterId)
        {
            InspectionExecutionSettings run = inspectionExecutionSettings.Value;
            return string.Equals(run == null ? activeObjectDetectionParameterId : run.ParameterId,
                parameterId, StringComparison.Ordinal);
        }

        private sealed class InspectionTransitionProgress : Form
        {
            private readonly Label progressText;
            private readonly Button cancelButton;
            public bool CancellationRequested { get; private set; }

            public InspectionTransitionProgress(string operationName)
            {
                Text = operationName;
                ClientSize = new Size(540, 210);
                AutoScaleMode = AutoScaleMode.Font;
                StartPosition = FormStartPosition.CenterParent;
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false;
                MinimizeBox = false;
                ShowInTaskbar = false;
                var layout = new TableLayoutPanel
                {
                    Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 3
                };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
                progressText = new Label { Dock = DockStyle.Fill, Padding = new Padding(4) };
                cancelButton = new Button { Dock = DockStyle.Fill, Text = "取消本次切換（等待舊工作安全結束）" };
                cancelButton.Click += delegate { RequestCancellation(); };
                layout.Controls.Add(progressText, 0, 0);
                layout.Controls.Add(new ProgressBar { Dock = DockStyle.Fill, Style = ProgressBarStyle.Marquee }, 0, 1);
                layout.Controls.Add(cancelButton, 0, 2);
                Controls.Add(layout);
            }

            private void RequestCancellation()
            {
                CancellationRequested = true;
                cancelButton.Enabled = false;
                cancelButton.Text = "已取消切換，等待舊工作安全結束...";
            }

            public void UpdateProgress(TimeSpan elapsed, int outstanding, bool timedOut)
            {
                if (timedOut) RequestCancellation();
                progressText.Text = (CancellationRequested ? "不會套用本次變更；正在等待舊工作退出。" : "正在取消舊運算，完成收尾後才套用變更。") +
                    "\r\n已等待：" + ((int)elapsed.TotalSeconds).ToString() + " 秒" +
                    "\r\n追蹤中的工作／收尾：" + outstanding.ToString() +
                    (timedOut ? "\r\n等待已超過 30 分鐘，仍不會強制釋放使用中的影像。" : "\r\n原生影像運算可能需完成目前步驟才能停止。");
            }

            protected override void OnFormClosing(FormClosingEventArgs e)
            {
                e.Cancel = true;
                RequestCancellation();
                base.OnFormClosing(e);
            }
        }

        private async Task<IDisposable> EnterDetectionRecipeTransitionAsync(string operationName = "切換檢測參數")
        {
            if (isDetectionRecipeTransitionInProgress)
                throw new InvalidOperationException("正在切換檢測參數，請等待目前切換完成。");
            // Must be entered by an independent UI action, never by the work being drained.
            if (inspectionExecutionSettings.Value != null)
                throw new InvalidOperationException("無法從執行中的檢測工作切換參數。");

            bool wasEnabled = Enabled;
            isDetectionRecipeTransitionInProgress = true;
            InspectionTransitionProgress progress = null;
            try
            {
                CancelDetectionRecipeBoundOperations();
                SetCameraInspectionStatus("正在取消舊檢測並等待影像／MASK 工作完成，完成後才套用參數...");
                Stopwatch elapsed = Stopwatch.StartNew();
                bool timedOut = false;
                while (true)
                {
                    Task idle;
                    int outstanding;
                    lock (inspectionWorkLock)
                    {
                        if (activeInspectionWork == 0) break;
                        outstanding = activeInspectionWork;
                        idle = inspectionWorkIdle.Task;
                    }
                    if (progress == null)
                    {
                        progress = new InspectionTransitionProgress(operationName);
                        progress.Show(this);
                        Enabled = false;
                    }
                    timedOut = elapsed.Elapsed >= TimeSpan.FromMinutes(30);
                    progress.UpdateProgress(elapsed.Elapsed, outstanding, timedOut);
                    await Task.WhenAny(idle, Task.Delay(200));
                }
                DrainDeferredInspectionSettingsInvalidations();
                if (timedOut) throw new TimeoutException("等待超過 30 分鐘，本次變更未套用；舊工作已安全退出。");
                if (progress != null && progress.CancellationRequested)
                    throw new OperationCanceledException("已取消本次切換，舊工作已安全退出。");
                Enabled = false;
                return new InspectionWorkLease(delegate
                {
                    isDetectionRecipeTransitionInProgress = false;
                    if (!IsDisposed && !isInspectionShutdownRequested) Enabled = wasEnabled;
                });
            }
            catch
            {
                // A timeout must not reopen admission while native work still owns caches.
                // Keep the form paused and restore it once that work actually leaves.
                _ = ResumeAfterFailedRecipeTransitionAsync(wasEnabled);
                throw;
            }
            finally { if (progress != null) progress.Dispose(); }
        }

        private async Task ResumeAfterFailedRecipeTransitionAsync(bool wasEnabled)
        {
            while (!IsDisposed)
            {
                Task idle;
                lock (inspectionWorkLock)
                {
                    if (activeInspectionWork == 0) break;
                    idle = inspectionWorkIdle.Task;
                }
                await idle;
            }
            if (!IsDisposed) DrainDeferredInspectionSettingsInvalidations();
            isDetectionRecipeTransitionInProgress = false;
            if (!IsDisposed && !isInspectionShutdownRequested) Enabled = wasEnabled;
        }
    }
}
