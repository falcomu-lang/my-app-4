using System;
using System.Drawing;
using System.Threading;

namespace IntegratedImageProcessingApp.Controls
{
    public partial class ImageDisplayControl
    {
        // An owner holds one reference. GDI+ operations on the shared native
        // bitmap are serialized even when two different controls request it.
        internal sealed class SharedDisplayBitmap
        {
            private readonly Bitmap pixels;
            private int references = 1;
            internal readonly int Width;
            internal readonly int Height;

            internal SharedDisplayBitmap(Bitmap ownedBitmap)
            {
                pixels = ownedBitmap;
                Width = pixels.Width;
                Height = pixels.Height;
            }

            internal SharedDisplayBitmap AddReference()
            {
                Interlocked.Increment(ref references);
                return this;
            }

            internal void ReleaseReference()
            {
                if (Interlocked.Decrement(ref references) == 0) pixels.Dispose();
            }

            internal Bitmap Copy()
            {
                lock (pixels) return new Bitmap(pixels);
            }

            internal Bitmap CopyRegion(Rectangle region)
            {
                lock (pixels) return pixels.Clone(region, pixels.PixelFormat);
            }

            internal void Draw(Graphics graphics, PointF offset, float zoom)
            {
                lock (pixels) graphics.DrawImage(pixels, offset.X, offset.Y, Width * zoom, Height * zoom);
            }
        }

        // A slot owns exactly one source. Exchange retains the old source in the
        // slot so a group of controls can roll back without cloning old images.
        internal sealed class ImageSourceSlot : IDisposable
        {
            internal SharedDisplayBitmap Bitmap;
            internal LargeImageSource LargeSource;
            internal ImageViewState View = new ImageViewState(1f, PointF.Empty);

            public void Dispose()
            {
                if (Bitmap != null) { Bitmap.ReleaseReference(); Bitmap = null; }
                if (LargeSource != null) { LargeSource.ReleaseReference(); LargeSource = null; }
            }
        }

        internal void ExchangePreparedImageSource(ImageSourceSlot slot)
        {
            lock (_imageLock)
            {
                SharedDisplayBitmap previousBitmap = _sourceBitmap;
                LargeImageSource previousLarge = _largeImageSource;
                ImageViewState previousView = new ImageViewState(_zoom, _imageOffset);
                _sourceBitmap = slot.Bitmap;
                _largeImageSource = slot.LargeSource;
                _zoom = slot.View.Zoom;
                _imageOffset = slot.View.Offset;
                slot.Bitmap = previousBitmap;
                slot.LargeSource = previousLarge;
                slot.View = previousView;
                Interlocked.Increment(ref _imageVersion);
            }
        }

        internal ImageSourceSlot RetainOriginalPixels()
        {
            lock (_imageLock)
                return new ImageSourceSlot { Bitmap = _sourceBitmap?.AddReference(), LargeSource = _largeImageSource?.AddReference() };
        }

        internal void FinishPreparedImageSourceChange()
        {
            if (SuppressViewUpdates) return;
            FitImageToView();
            MarkViewZoomChanged();
            UpdateStatusLabel();
            viewerPanel.Invalidate();
            LargeImageSource source = GetSharedLargeImageSource();
            if (source != null)
            {
                try { source.QueuePreviewBuilds(ScheduleTileRefresh); }
                finally { source.ReleaseReference(); }
            }
            OnImageSourceViewChanged();
            ScheduleViewportPrefetch();
        }
    }
}
