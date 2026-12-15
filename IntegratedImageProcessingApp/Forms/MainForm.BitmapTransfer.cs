using System;
using System.Drawing;
using System.Threading;

namespace IntegratedImageProcessingApp.Forms
{
    public partial class MainForm
    {
        private int largeProcessedOverlayGeneration;

        private void BeginCurrentLargeProcessedOverlayCallback(int generation, Action callback)
        {
            BeginInspectionWorkerCallback(delegate
            {
                if (!IsDisposed && generation == Volatile.Read(ref largeProcessedOverlayGeneration)) callback();
            });
        }

        private sealed class InspectionBitmapTransfer : IDisposable
        {
            private Bitmap image;
            public InspectionBitmapTransfer(Bitmap image) { this.image = image; }
            public Bitmap Take() { return Interlocked.Exchange(ref image, null); }
            public void Dispose()
            {
                Bitmap remaining = Take();
                if (remaining != null) remaining.Dispose();
            }
        }

        private void QueueOwnedLargeProcessedOverlay(ref Bitmap workerImage, int generation,
            Action<InspectionBitmapTransfer> apply)
        {
            var transfer = new InspectionBitmapTransfer(workerImage);
            // Ownership leaves the worker before posting; the UI can run immediately.
            workerImage = null;
            try
            {
                BeginInspectionWorkerCallback(delegate
                {
                    using (transfer)
                    {
                        if (IsDisposed || generation != Volatile.Read(ref largeProcessedOverlayGeneration)) return;
                        apply(transfer);
                    }
                });
            }
            catch { transfer.Dispose(); throw; }
        }

        private void StoreOwnedLargeProcessedOverlay(string cacheKey, InspectionBitmapTransfer transfer)
        {
            TrimLargeProcessedOverlayCache();
            Bitmap previous;
            largeProcessedOverlayCache.TryGetValue(cacheKey, out previous);
            Bitmap replacement = transfer.Take();
            if (replacement == null) throw new InvalidOperationException("顯示影像已移交，不能重複使用。");
            try { largeProcessedOverlayCache[cacheKey] = replacement; }
            catch { replacement.Dispose(); throw; }
            if (previous != null) previous.Dispose();
        }
    }
}
