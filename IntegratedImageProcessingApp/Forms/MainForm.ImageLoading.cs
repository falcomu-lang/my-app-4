using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using IntegratedImageProcessingApp.Controls;
using IntegratedImageProcessingApp.Services;
using Cv = OpenCvSharp;

namespace IntegratedImageProcessingApp.Forms
{
    public partial class MainForm
    {
        private InspectionImageFile activeInspectionFile;

        private sealed class PreparedOriginalImage : IDisposable
        {
            internal string FilePath;
            internal Size Size;
            internal FileStream FileLease;
            internal InspectionImageFile File;
            internal LargeImageSource LargeSource;
            internal Cv.Mat FullGray;
            internal readonly ImageDisplayControl.ImageSourceSlot[] Slots =
                new ImageDisplayControl.ImageSourceSlot[8];
            internal bool Committed;
            internal string PostCommitWarning;

            public void Dispose()
            {
                foreach (var slot in Slots) { if (slot != null) slot.Dispose(); }
                if (FullGray != null) { FullGray.Dispose(); FullGray = null; }
                if (LargeSource != null) { LargeSource.ReleaseReference(); LargeSource = null; }
                if (FileLease != null) { FileLease.Dispose(); FileLease = null; }
                if (File != null) { File.Release(); File = null; }
            }
        }

        private Task<PreparedOriginalImage> PrepareOriginalImageAsync(string filePath, CancellationToken token)
        {
            return RunInspectionWorker(() => PrepareOriginalImage(filePath, token), token);
        }

        private PreparedOriginalImage PrepareOriginalImage(string filePath, CancellationToken token)
        {
            var prepared = new PreparedOriginalImage { FilePath = filePath };
            try
            {
                token.ThrowIfCancellationRequested();
                // Keep the selected file readable and unchanged through preparation/commit.
                prepared.FileLease = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                prepared.File = InspectionImageFile.Capture(filePath, prepared.FileLease, token);
                prepared.Size = LargeImageSource.ReadImageSize(prepared.File.WorkingPath);
                if (prepared.Size.Width <= 0 || prepared.Size.Height <= 0)
                    throw new InvalidDataException("圖片尺寸無效。");
                for (int index = 0; index < prepared.Slots.Length; index++)
                    prepared.Slots[index] = new ImageDisplayControl.ImageSourceSlot();

                if ((long)prepared.Size.Width * prepared.Size.Height > 50000000L)
                {
                    prepared.LargeSource = new LargeImageSource(prepared.File);
                    // Decode before touching the active cache, then transfer this buffer
                    // to that cache at commit. There is no second full-image warm-up.
                    prepared.FullGray = LargeImageGrayscaleDecoder.Decode(prepared.LargeSource);
                    if (prepared.FullGray == null || prepared.FullGray.Empty() ||
                        prepared.FullGray.Type() != Cv.MatType.CV_8UC1 ||
                        prepared.FullGray.Width != prepared.Size.Width || prepared.FullGray.Height != prepared.Size.Height)
                        throw new InvalidDataException("大圖灰階來源解碼失敗或尺寸不符。");
                    for (int index = 0; index < prepared.Slots.Length; index++)
                        prepared.Slots[index].LargeSource = prepared.LargeSource.AddReference();
                }
                else
                {
                    using (var stream = File.OpenRead(prepared.File.WorkingPath))
                    using (var image = Image.FromStream(stream, false, true))
                        prepared.Slots[0].Bitmap = new ImageDisplayControl.SharedDisplayBitmap(new Bitmap(image));
                    for (int index = 1; index < prepared.Slots.Length; index++)
                    {
                        token.ThrowIfCancellationRequested();
                        prepared.Slots[index].Bitmap = prepared.Slots[0].Bitmap.AddReference();
                    }
                }
                token.ThrowIfCancellationRequested();
                return prepared;
            }
            catch { prepared.Dispose(); throw; }
        }

        private ImageDisplayControl[] GetOriginalImageLoadTargets()
        {
            return new[] { leftOriginalDisplayControl, rightOriginalDisplayControl,
                leftPreprocessedDisplayControl, rightPreprocessedDisplayControl,
                leftBlockProcessingDisplayControl, rightBlockProcessingDisplayControl,
                leftObjectsDisplayControl, rightObjectsDisplayControl };
        }

        private void CommitPreparedOriginalImage(PreparedOriginalImage prepared, CancellationToken token,
            PreparedOriginalImage displaced = null, Action applySettings = null)
        {
            if (prepared == null || prepared.Committed) throw new InvalidOperationException("圖片來源無法重複套用。");
            token.ThrowIfCancellationRequested();
            ImageDisplayControl[] targets = GetOriginalImageLoadTargets();
            foreach (ImageDisplayControl target in targets)
                if (target == null || target.IsDisposed || target.Disposing)
                    throw new InvalidOperationException("圖片顯示控制項尚未就緒。");

            LargeImageSource nextLargeSource = prepared.Slots[1].LargeSource;
            int exchanged = 0;
            bool previousSync = isSyncingImageView;
            isSyncingImageView = true;
            try
            {
                try
                {
                    for (; exchanged < targets.Length; exchanged++)
                        targets[exchanged].ExchangePreparedImageSource(prepared.Slots[exchanged]);
                }
                catch
                {
                    for (int index = exchanged - 1; index >= 0; index--)
                        targets[index].ExchangePreparedImageSource(prepared.Slots[index]);
                    throw;
                }

                // All source pixels and display slots are ready. Invalidation starts
                // only after every target has exchanged its source successfully.
                prepared.Committed = true;
                InspectionImageFile oldFile = activeInspectionFile;
                activeInspectionFile = prepared.File;
                prepared.File = null;
                if (displaced != null)
                {
                    displaced.File = oldFile;
                    displaced.FullGray = largeRoiGrayscaleCache.TakeFullGray(prepared.Slots[1].LargeSource);
                    for (int index = 0; index < targets.Length; index++)
                    {
                        displaced.Slots[index] = prepared.Slots[index];
                        prepared.Slots[index] = null;
                    }
                }
                else if (oldFile != null) oldFile.Release();
                if (applySettings != null) applySettings();
                systemParameters.LastImagePath = prepared.FilePath;
                Interlocked.Increment(ref imageSourceGeneration);
                Interlocked.Increment(ref imageContentGeneration);
                FinishImageCommitStep(prepared, "結果失效", () => ClearObjectDetectionResultReviewResults());
                FinishImageCommitStep(prepared, "前處理快取", () => MarkPreprocessedImageDirty(false));
                FinishImageCommitStep(prepared, "缺陷快取", ClearObjectDetectionDefectCoreResults);
                FinishImageCommitStep(prepared, "平場 MASK", ClearObjectDetectionFlatFieldMaskOverlays);
                FinishImageCommitStep(prepared, "平場預覽", ClearObjectDetectionFlatFieldCorrectionPreview);
                FinishImageCommitStep(prepared, "灰階快取", ClearLargeRoiGrayCache);
                if (prepared.FullGray != null)
                    FinishImageCommitStep(prepared, "灰階來源套用", () =>
                        largeRoiGrayscaleCache.InstallPreparedFullGray(nextLargeSource, ref prepared.FullGray));
            }
            finally { isSyncingImageView = previousSync; }

            // Presentation failures are not read failures: all controls/path already
            // refer to the prepared source. Do not partially roll back the data model.
            foreach (ImageDisplayControl target in targets)
            {
                FinishImageCommitStep(prepared, "圖片顯示", target.FinishPreparedImageSourceChange);
            }
            FinishImageCommitStep(prepared, "平場顯示", RefreshObjectDetectionFlatFieldDisplay);
            FinishImageCommitStep(prepared, "前處理更新", RequestPreprocessedImageUpdate);
            if (!string.IsNullOrEmpty(prepared.PostCommitWarning))
                SetCameraInspectionStatus("圖片已載入，但部分後續處理未完成：" + prepared.PostCommitWarning);
        }

        private void FinishImageCommitStep(PreparedOriginalImage prepared, string step, Action action)
        {
            try { action(); }
            catch (Exception error)
            {
                prepared.PostCommitWarning = string.IsNullOrEmpty(prepared.PostCommitWarning)
                    ? step + "：" + error.Message : prepared.PostCommitWarning + "；" + step + "：" + error.Message;
                Debug.WriteLine("Image commit follow-up failed: " + error);
            }
        }

        private async Task LoadImageIntoOriginalDisplaysAsync(string filePath, CancellationToken token)
        {
            using (BeginInspectionWork())
            using (PreparedOriginalImage prepared = await PrepareOriginalImageAsync(filePath, token))
            {
                CommitPreparedOriginalImage(prepared, token);
            }
        }
    }
}
