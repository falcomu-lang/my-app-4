using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace IntegratedImageProcessingApp.Controls
{
    public partial class ImageDisplayControl : UserControl
    {
        [System.Flags]
        private enum RoiResizeEdges
        {
            None = 0,
            Left = 1,
            Top = 2,
            Right = 4,
            Bottom = 8
        }

        // The processing pipeline may continue to build cached images and
        // masks while the main form temporarily suppresses all view work.
        public static bool SuppressViewUpdates { get; set; }

        private const int TileSourceSize = 1024;
        private const float TileRenderZoomThreshold = 0.04f;
        private const float TilePreviewHandoffRatio = 0.95f;
        private const float CachedTilePanZoomThreshold = 0.04f;
        private const int MaxCachedTilesWhilePanning = 64;
        private const int TileRefreshIntervalMs = 33;
        private const int PanInvalidateIntervalMs = 16;
        private const int PanOverlaySettleIntervalMs = 250;
        private const int StatusUpdateIntervalMs = 60;
        private const int ZoomSettleIntervalMs = 180;
        private const long MaxDisplayPixels = 50000000L;
        private readonly object _imageLock = new object();
        private readonly System.Windows.Forms.Timer _tileRefreshTimer;
        private readonly System.Windows.Forms.Timer _viewportPrefetchTimer;
        private SharedDisplayBitmap _sourceBitmap;
        private LargeImageSource _largeImageSource;
        private int _imageVersion;
        private float _zoom = 1f;
        private PointF _imageOffset = PointF.Empty;
        private bool _isPanning;
        private bool _panMovedSinceMouseDown;
        private bool _isSynchronizedPanning;
        private Point _lastMousePoint;
        private bool _suppressViewChanged;
        private bool _isUpdatingImageSource;
        private bool _isSelectingRoi;
        private bool _isDrawingRoi;
        private bool _isEditingRoi;
        private bool _isResizingRoi;
        private Point _roiStartPoint;
        private Point _roiCurrentPoint;
        private Rectangle _roiEditBounds;
        private RoiResizeEdges _roiResizeEdges;
        private Rectangle? _roiOverlay;
        private Rectangle[] _roiOverlays = new Rectangle[0];
        private bool _tileRefreshPending;
        private int _tileRefreshCallbackPending;
        private DateTime _lastPanInvalidateUtc = DateTime.MinValue;
        private DateTime _lastPanCompletedUtc = DateTime.MinValue;
        private DateTime _lastStatusUpdateUtc = DateTime.MinValue;
        private DateTime _lastZoomUtc = DateTime.MinValue;
        private const int ViewportPrefetchDelayMs = 120;

        public event EventHandler ViewChanged;
        public event EventHandler FitViewRequested;
        public event EventHandler<ImageOverlayPaintEventArgs> ImageOverlayPaint;
        public event EventHandler<LargeImageOverlayPaintEventArgs> LargeImageOverlayPaint;
        public event EventHandler<ImageMouseEventArgs> ImageMouseDown;
        public event EventHandler<ImageMouseEventArgs> ImageMouseMove;
        public event EventHandler<ImageMouseEventArgs> ImageMouseUp;
        public event EventHandler<RoiSelectedEventArgs> RoiSelected;
        public event EventHandler<RoiSelectedEventArgs> RoiEdited;
        public event EventHandler<ImagePointerMovedEventArgs> ImagePointerMoved;

        public bool IsPanning
        {
            get { return _isPanning || _isSynchronizedPanning || _isResizingRoi; }
        }

        public Size ImageSize
        {
            get
            {
                lock (_imageLock)
                {
                    int width;
                    int height;
                    return TryGetImageSizeUnsafe(out width, out height)
                        ? new Size(width, height)
                        : Size.Empty;
                }
            }
        }

        public bool IsViewInteractionInProgress
        {
            get { return IsPanning || IsZoomSettling(); }
        }

        public bool IsPanOverlaySettling
        {
            get
            {
                DateTime completedUtc = _lastPanCompletedUtc;
                return completedUtc != DateTime.MinValue &&
                    (DateTime.UtcNow - completedUtc).TotalMilliseconds < PanOverlaySettleIntervalMs;
            }
        }

        public ImageDisplayControl()
        {
            InitializeComponent();
            _tileRefreshTimer = new System.Windows.Forms.Timer();
            _tileRefreshTimer.Interval = TileRefreshIntervalMs;
            _tileRefreshTimer.Tick += TileRefreshTimer_Tick;
            _viewportPrefetchTimer = new System.Windows.Forms.Timer();
            _viewportPrefetchTimer.Interval = ViewportPrefetchDelayMs;
            _viewportPrefetchTimer.Tick += ViewportPrefetchTimer_Tick;
            if (components != null)
            {
                components.Add(_viewportPrefetchTimer);
            }
            StatusText = "尚未載入圖片";
            ResolutionText = string.Empty;
        }

        public string TitleText
        {
            get { return titleLabel.Text; }
            set { titleLabel.Text = value; }
        }

        public string ResolutionText
        {
            get { return resolutionLabel.Text; }
            private set { resolutionLabel.Text = value; }
        }

        public string StatusText
        {
            get { return statusLabel.Text; }
            private set { statusLabel.Text = value; }
        }

        public ImageViewState ViewState
        {
            get
            {
                lock (_imageLock)
                {
                    return new ImageViewState(_zoom, _imageOffset);
                }
            }
        }

        public bool HasImage
        {
            get
            {
                lock (_imageLock)
                {
                    return _sourceBitmap != null || _largeImageSource != null;
                }
            }
        }

        public bool IsLargeImageMode
        {
            get
            {
                lock (_imageLock)
                {
                    return _largeImageSource != null;
                }
            }
        }

        public bool IsUpdatingImageSource
        {
            get { return _isUpdatingImageSource; }
        }

        public void CaptureViewerPointer()
        {
            if (viewerPanel != null && !viewerPanel.IsDisposed)
            {
                viewerPanel.Capture = true;
            }
        }

        public void ReleaseViewerPointer()
        {
            if (viewerPanel != null && !viewerPanel.IsDisposed)
            {
                viewerPanel.Capture = false;
                viewerPanel.Cursor = Cursors.Default;
            }
        }

        public void SetViewerCursor(Cursor cursor)
        {
            if (viewerPanel != null && !viewerPanel.IsDisposed)
            {
                viewerPanel.Cursor = cursor ?? Cursors.Default;
            }
        }

        public LargeImageSource GetSharedLargeImageSource()
        {
            lock (_imageLock)
            {
                return _largeImageSource != null ? _largeImageSource.AddReference() : null;
            }
        }

        public Bitmap CloneImage()
        {
            lock (_imageLock)
            {
                if (_sourceBitmap != null)
                {
                    return _sourceBitmap.Copy();
                }

                if (_largeImageSource != null)
                {
                    return new Bitmap(_largeImageSource.CreateSnapshotBitmap());
                }

                return null;
            }
        }

        public void ApplyViewState(ImageViewState viewState)
        {
            ApplyViewState(viewState, false);
        }

        public void ApplyViewState(ImageViewState viewState, bool isPanning)
        {
            if (!HasImage)
            {
                return;
            }

            _suppressViewChanged = true;
            try
            {
                _isSynchronizedPanning = isPanning;
                lock (_imageLock)
                {
                    _zoom = ClampZoom(viewState.Zoom);
                    _imageOffset = viewState.Offset;
                }

                if (isPanning)
                {
                    // A synchronized target must join the source control's
                    // current frame. The source control already throttles its
                    // own mouse invalidation; applying that throttle again here
                    // can make the target visibly trail behind. Invalidate is
                    // still asynchronous, so WinForms can coalesce repeated
                    // requests without forcing a blocking paint.
                    viewerPanel.Invalidate();
                }
                else
                {
                    UpdateStatusLabel();
                    viewerPanel.Invalidate();
                    ScheduleViewportPrefetch();
                }
            }
            finally
            {
                _suppressViewChanged = false;
            }
        }

        public void FocusOnSourceRectangle(Rectangle sourceRectangle)
        {
            if (!HasImage || sourceRectangle.Width <= 0 || sourceRectangle.Height <= 0)
            {
                return;
            }

            _suppressViewChanged = true;
            try
            {
                lock (_imageLock)
                {
                    int imageWidth;
                    int imageHeight;
                    if (!TryGetImageSizeUnsafe(out imageWidth, out imageHeight))
                    {
                        return;
                    }

                    Rectangle imageBounds = new Rectangle(0, 0, imageWidth, imageHeight);
                    Rectangle target = Rectangle.Intersect(sourceRectangle, imageBounds);
                    if (target.Width <= 0 || target.Height <= 0)
                    {
                        return;
                    }

                    Rectangle viewBounds = viewerPanel.ClientRectangle;
                    viewBounds.Inflate(-8, -8);
                    if (viewBounds.Width <= 0 || viewBounds.Height <= 0)
                    {
                        return;
                    }

                    float paddedWidth = Math.Max(1f, target.Width * 1.2f);
                    float paddedHeight = Math.Max(1f, target.Height * 1.2f);
                    _zoom = ClampZoom(Math.Min(
                        viewBounds.Width / paddedWidth,
                        viewBounds.Height / paddedHeight));

                    float targetCenterX = target.Left + (target.Width / 2f);
                    float targetCenterY = target.Top + (target.Height / 2f);
                    float viewCenterX = viewBounds.Left + (viewBounds.Width / 2f);
                    float viewCenterY = viewBounds.Top + (viewBounds.Height / 2f);
                    _imageOffset = new PointF(
                        viewCenterX - (targetCenterX * _zoom),
                        viewCenterY - (targetCenterY * _zoom));
                }

                UpdateStatusLabel();
                viewerPanel.Invalidate();
                ScheduleViewportPrefetch();
            }
            finally
            {
                _suppressViewChanged = false;
            }

            OnViewChanged();
        }

        public void ResetViewToFit(bool notify)
        {
            if (!HasImage)
            {
                return;
            }

            bool previousSuppressViewChanged = _suppressViewChanged;
            _suppressViewChanged = !notify;
            try
            {
                FitImageToView();
                UpdateStatusLabel();
                MarkViewZoomChanged();
                viewerPanel.Invalidate();
                if (notify)
                {
                    OnViewChanged();
                }
            }
            finally
            {
                _suppressViewChanged = previousSuppressViewChanged;
            }
        }

        public bool BeginRoiSelection()
        {
            if (!HasImage)
            {
                StatusText = "請先載入圖片";
                return false;
            }

            _isSelectingRoi = true;
            _isDrawingRoi = false;
            _isEditingRoi = false;
            _isResizingRoi = false;
            _roiResizeEdges = RoiResizeEdges.None;
            viewerPanel.Cursor = Cursors.Cross;
            StatusText = "拖曳滑鼠指定 ROI";
            viewerPanel.Focus();
            viewerPanel.Invalidate();
            return true;
        }

        public bool BeginRoiEditSelection(Rectangle roi)
        {
            if (!HasImage)
            {
                StatusText = "請先載入圖片";
                return false;
            }

            Rectangle bounds = ClampRoiToImage(roi);
            if (bounds.Width < 3 || bounds.Height < 3)
            {
                StatusText = "ROI 範圍太小或不在圖片內";
                return false;
            }

            _isSelectingRoi = false;
            _isDrawingRoi = false;
            _isEditingRoi = true;
            _isResizingRoi = false;
            _roiEditBounds = bounds;
            _roiResizeEdges = RoiResizeEdges.None;
            viewerPanel.Cursor = Cursors.Default;
            StatusText = "Ctrl 拖曳邊線或角落調整；其他拖曳可平移，放開即保存";
            viewerPanel.Focus();
            viewerPanel.Invalidate();
            return true;
        }

        public void CancelRoiSelection()
        {
            _isSelectingRoi = false;
            _isDrawingRoi = false;
            _isEditingRoi = false;
            _isResizingRoi = false;
            _roiResizeEdges = RoiResizeEdges.None;
            viewerPanel.Capture = false;
            viewerPanel.Cursor = Cursors.Default;
            viewerPanel.Invalidate();
        }

        public void SetRoiOverlay(Rectangle roi)
        {
            if (SuppressViewUpdates)
            {
                return;
            }

            lock (_imageLock)
            {
                _roiOverlay = NormalizeImageRectangle(roi);
                _roiOverlays = new Rectangle[0];
            }

            viewerPanel.Invalidate();
        }

        public void SetRoiOverlays(IEnumerable<Rectangle> rois)
        {
            if (SuppressViewUpdates)
            {
                return;
            }

            if (rois == null)
            {
                ClearRoiOverlay();
                return;
            }

            var overlays = new List<Rectangle>();
            foreach (Rectangle roi in rois)
            {
                Rectangle normalized = NormalizeImageRectangle(roi);
                if (normalized.Width > 0 && normalized.Height > 0)
                {
                    overlays.Add(normalized);
                }
            }

            lock (_imageLock)
            {
                _roiOverlay = null;
                _roiOverlays = overlays.ToArray();
            }

            viewerPanel.Invalidate();
        }

        public void ClearRoiOverlay()
        {
            if (SuppressViewUpdates)
            {
                return;
            }

            lock (_imageLock)
            {
                _roiOverlay = null;
                _roiOverlays = new Rectangle[0];
            }

            viewerPanel.Invalidate();
        }

        public void InvalidateImageView()
        {
            if (SuppressViewUpdates)
            {
                return;
            }

            viewerPanel.Invalidate();
        }

        public void RefreshImageViewNow()
        {
            if (SuppressViewUpdates || IsDisposed || !IsHandleCreated)
            {
                return;
            }

            viewerPanel.Invalidate();
            viewerPanel.Update();
        }

        // Background tile work can finish faster than WinForms services paint
        // requests. Coalesce those notifications without forcing a synchronous
        // paint on the UI thread.
        public void ScheduleImageViewRefresh()
        {
            if (SuppressViewUpdates)
            {
                return;
            }

            ScheduleTileRefresh();
        }

        public void ResumeImageViewPreparation()
        {
            if (SuppressViewUpdates)
            {
                return;
            }

            LargeImageSource source = GetSharedLargeImageSource();
            if (source != null)
            {
                try
                {
                    source.QueuePreviewBuilds(ScheduleTileRefresh);
                }
                finally
                {
                    source.ReleaseReference();
                }
            }

            viewerPanel.Invalidate();
        }

        public async Task LoadImageFromFileAsync(string filePath, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentException("Image file path is required.", "filePath");
            }

            int version = Interlocked.Increment(ref _imageVersion);
            StatusText = "讀取圖片中...";

            Size imageSize = await Task.Run(() => LargeImageSource.ReadImageSize(filePath), cancellationToken);
            long sourcePixels = (long)imageSize.Width * imageSize.Height;
            if (sourcePixels > MaxDisplayPixels)
            {
                var largeImageSource = await Task.Run(() => new LargeImageSource(filePath), cancellationToken);
                if (cancellationToken.IsCancellationRequested || version != _imageVersion)
                {
                    largeImageSource.Dispose();
                    return;
                }

                SetLargeImageSource(largeImageSource);
                return;
            }

            Bitmap loadedBitmap;
            try
            {
                loadedBitmap = await Task.Run(
                    () =>
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (var image = Image.FromStream(stream, false, false))
                        {
                            return CreateDisplayBitmap(image);
                        }
                    },
                    cancellationToken);
            }
            catch (ArgumentException)
            {
                var largeImageSource = await Task.Run(() => new LargeImageSource(filePath), cancellationToken);
                if (cancellationToken.IsCancellationRequested || version != _imageVersion)
                {
                    largeImageSource.Dispose();
                    return;
                }

                SetLargeImageSource(largeImageSource);
                return;
            }
            catch (OutOfMemoryException)
            {
                var largeImageSource = await Task.Run(() => new LargeImageSource(filePath), cancellationToken);
                if (cancellationToken.IsCancellationRequested || version != _imageVersion)
                {
                    largeImageSource.Dispose();
                    return;
                }

                SetLargeImageSource(largeImageSource);
                return;
            }

            if (cancellationToken.IsCancellationRequested || version != _imageVersion)
            {
                if (loadedBitmap != null)
                {
                    loadedBitmap.Dispose();
                }
                return;
            }

            SetImage(loadedBitmap);
        }

        private void SetLargeImageSource(LargeImageSource largeImageSource)
        {
            SetLargeImageSource(largeImageSource, false);
        }

        private void SetLargeImageSource(LargeImageSource largeImageSource, bool preserveView)
        {
            if (largeImageSource == null)
            {
                throw new ArgumentNullException("largeImageSource");
            }

            bool canPreserveView;
            lock (_imageLock)
            {
                canPreserveView = preserveView &&
                    ((_largeImageSource != null &&
                        _largeImageSource.Width == largeImageSource.Width &&
                        _largeImageSource.Height == largeImageSource.Height) ||
                    (_sourceBitmap != null &&
                        _sourceBitmap.Width == largeImageSource.Width &&
                        _sourceBitmap.Height == largeImageSource.Height));
                DisposeCurrentImage();
                _largeImageSource = largeImageSource;
            }

            if (!canPreserveView && !SuppressViewUpdates)
            {
                FitImageToView();
            }

            if (SuppressViewUpdates)
            {
                return;
            }

            UpdateStatusLabel();
            viewerPanel.Invalidate();
            largeImageSource.QueuePreviewBuilds(ScheduleTileRefresh);
            OnImageSourceViewChanged();
        }

        public void SetSharedLargeImageSource(LargeImageSource largeImageSource)
        {
            SetSharedLargeImageSource(largeImageSource, false);
        }

        public void SetSharedLargeImageSource(LargeImageSource largeImageSource, bool preserveView)
        {
            if (largeImageSource == null)
            {
                throw new ArgumentNullException("largeImageSource");
            }

            if (preserveView)
            {
                lock (_imageLock)
                {
                    if (ReferenceEquals(_largeImageSource, largeImageSource))
                    {
                        // The source is already owned by this control.  Do
                        // not reattach it or queue the same preview work.
                        return;
                    }
                }
            }

            SetLargeImageSource(largeImageSource.AddReference(), preserveView);
        }

        public void SetImage(Bitmap bitmap)
        {
            Bitmap displayBitmap = EnsureGrayscaleBitmap(bitmap);
            if (!ReferenceEquals(displayBitmap, bitmap))
            {
                bitmap.Dispose();
            }

            lock (_imageLock)
            {
                DisposeCurrentImage();
                _sourceBitmap = new SharedDisplayBitmap(displayBitmap);
            }

            if (!SuppressViewUpdates)
            {
                FitImageToView();
            }
            if (SuppressViewUpdates)
            {
                return;
            }

            UpdateStatusLabel();
            MarkViewZoomChanged();
            viewerPanel.Invalidate();
            OnImageSourceViewChanged();
        }

        public void SetDisplayImage(Bitmap bitmap, bool preserveView)
        {
            if (bitmap == null)
            {
                throw new ArgumentNullException("bitmap");
            }

            bool canPreserveView;
            lock (_imageLock)
            {
                canPreserveView = preserveView &&
                    ((_sourceBitmap != null &&
                        _sourceBitmap.Width == bitmap.Width &&
                        _sourceBitmap.Height == bitmap.Height) ||
                    (_largeImageSource != null &&
                        _largeImageSource.Width == bitmap.Width &&
                        _largeImageSource.Height == bitmap.Height));
                DisposeCurrentImage();
                _sourceBitmap = new SharedDisplayBitmap(bitmap);
            }

            if (!canPreserveView && !SuppressViewUpdates)
            {
                FitImageToView();
            }

            if (SuppressViewUpdates)
            {
                return;
            }

            MarkViewZoomChanged();
            UpdateStatusLabel();
            viewerPanel.Invalidate();
            OnImageSourceViewChanged();
            ScheduleViewportPrefetch();
        }

        public void ClearImage()
        {
            Interlocked.Increment(ref _imageVersion);
            lock (_imageLock)
            {
                DisposeCurrentImage();
                _zoom = 1f;
                _imageOffset = PointF.Empty;
            }

            if (SuppressViewUpdates)
            {
                return;
            }

            ResolutionText = string.Empty;
            StatusText = "尚未載入圖片";
            viewerPanel.Invalidate();
        }

        private void viewerPanel_Paint(object sender, PaintEventArgs e)
        {
            if (SuppressViewUpdates)
            {
                return;
            }

            e.Graphics.Clear(Color.White);
            e.Graphics.InterpolationMode = IsPanning ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            e.Graphics.SmoothingMode = SmoothingMode.HighSpeed;

            SharedDisplayBitmap bitmap;
            LargeImageSource largeImageSource;
            float zoom;
            PointF offset;
            Rectangle? roiOverlay;
            Rectangle[] roiOverlays;
            lock (_imageLock)
            {
                bitmap = _sourceBitmap;
                largeImageSource = _largeImageSource;
                zoom = _zoom;
                offset = _imageOffset;
                roiOverlay = _roiOverlay;
                roiOverlays = _roiOverlays;
                if (bitmap != null && zoom > 0f)
                    bitmap.Draw(e.Graphics, offset, zoom);
            }

            if ((bitmap == null && largeImageSource == null) || zoom <= 0f)
            {
                return;
            }

            if (bitmap == null)
            {
                Rectangle visibleSourceRect;
                DrawLargeImage(e.Graphics, largeImageSource, zoom, offset, out visibleSourceRect);
                OnLargeImageOverlayPaint(e.Graphics, largeImageSource, visibleSourceRect, zoom, offset);
            }

            Rectangle overlaySourceRect = GetVisibleSourceRectangle(
                bitmap != null ? bitmap.Width : largeImageSource.Width,
                bitmap != null ? bitmap.Height : largeImageSource.Height,
                viewerPanel.ClientRectangle,
                zoom,
                offset);
            OnImageOverlayPaint(
                e.Graphics,
                overlaySourceRect,
                zoom,
                offset);

            DrawRoiOverlay(e.Graphics, roiOverlay, zoom, offset);
            DrawRoiOverlays(e.Graphics, roiOverlays, zoom, offset);
            DrawRoiEditOverlay(e.Graphics, zoom, offset);
            DrawActiveRoiSelection(e.Graphics);
        }

        private void viewerPanel_MouseWheel(object sender, MouseEventArgs e)
        {
            int width;
            int height;
            float oldZoom;
            PointF oldOffset;
            if (!TryGetSourceMetrics(out width, out height, out oldZoom, out oldOffset))
            {
                return;
            }

            float zoomFactor = e.Delta > 0 ? 1.25f : 0.8f;
            float newZoom = ClampZoom(oldZoom * zoomFactor);
            if (Math.Abs(newZoom - oldZoom) < 0.0001f)
            {
                return;
            }

            float imageX = (e.X - oldOffset.X) / oldZoom;
            float imageY = (e.Y - oldOffset.Y) / oldZoom;

            lock (_imageLock)
            {
                _zoom = newZoom;
                _imageOffset = new PointF(
                    e.X - (imageX * newZoom),
                    e.Y - (imageY * newZoom));
            }

            MarkViewZoomChanged();
            UpdateStatusLabel();
            viewerPanel.Invalidate();
            OnViewChanged();
            ScheduleViewportPrefetch();
        }

        private void ScheduleViewportPrefetch()
        {
            if (SuppressViewUpdates || _viewportPrefetchTimer == null || !IsHandleCreated || !IsEffectivelyVisible())
            {
                return;
            }

            _viewportPrefetchTimer.Stop();
            _viewportPrefetchTimer.Start();
        }

        private void ViewportPrefetchTimer_Tick(object sender, EventArgs e)
        {
            _viewportPrefetchTimer.Stop();
            if (SuppressViewUpdates || IsDisposed || !IsEffectivelyVisible())
            {
                return;
            }

            LargeImageSource source = GetSharedLargeImageSource();
            if (source == null)
            {
                return;
            }

            try
            {
                Rectangle visibleSourceRect;
                if (TryGetVisibleSourceRectangle(out visibleSourceRect))
                {
                    source.PrefetchViewportRing(visibleSourceRect, 4, ScheduleTileRefresh);
                }
            }
            finally
            {
                source.ReleaseReference();
            }
        }

        private bool IsEffectivelyVisible()
        {
            Control current = this;
            while (current != null)
            {
                if (!current.Visible)
                {
                    return false;
                }

                current = current.Parent;
            }

            return true;
        }

        private void viewerPanel_MouseDown(object sender, MouseEventArgs e)
        {
            ImageMouseEventArgs imageEvent = CreateImageMouseEventArgs(e);
            OnImageMouseDown(imageEvent);
            if (imageEvent.Handled)
            {
                return;
            }

            if (_isEditingRoi && e.Button == MouseButtons.Left &&
                (ModifierKeys & Keys.Control) != 0)
            {
                RoiResizeEdges edges = FindRoiResizeEdges(e.Location);
                if (edges != RoiResizeEdges.None)
                {
                    _roiResizeEdges = edges;
                    _isResizingRoi = true;
                    viewerPanel.Capture = true;
                    viewerPanel.Cursor = GetRoiResizeCursor(edges);
                    return;
                }
            }

            if (_isSelectingRoi && e.Button == MouseButtons.Left && HasImage)
            {
                _isDrawingRoi = true;
                _roiStartPoint = e.Location;
                _roiCurrentPoint = e.Location;
                viewerPanel.Capture = true;
                viewerPanel.Invalidate();
                return;
            }

            lock (_imageLock)
            {
                if (e.Button != MouseButtons.Left || (_sourceBitmap == null && _largeImageSource == null))
                {
                    return;
                }
            }

            _isPanning = true;
            _panMovedSinceMouseDown = false;
            _lastMousePoint = e.Location;
            _lastPanInvalidateUtc = DateTime.MinValue;
            viewerPanel.Cursor = Cursors.Hand;
        }

        private void viewerPanel_MouseMove(object sender, MouseEventArgs e)
        {
            OnImagePointerMoved(e.Location, true);

            ImageMouseEventArgs imageEvent = CreateImageMouseEventArgs(e);
            OnImageMouseMove(imageEvent);
            if (imageEvent.Handled)
            {
                return;
            }

            if (_isResizingRoi)
            {
                Rectangle previousBounds = _roiEditBounds;
                UpdateRoiEditBounds(imageEvent.ImageLocation);
                if (_roiEditBounds != previousBounds)
                {
                    InvalidateViewerWhilePanning();
                }

                return;
            }

            if (_isEditingRoi && !_isPanning)
            {
                viewerPanel.Cursor = (ModifierKeys & Keys.Control) != 0
                    ? GetRoiResizeCursor(FindRoiResizeEdges(e.Location))
                    : Cursors.Default;
                return;
            }

            if (_isDrawingRoi)
            {
                _roiCurrentPoint = e.Location;
                viewerPanel.Invalidate();
                return;
            }

            if (!_isPanning)
            {
                return;
            }

            int deltaX = e.X - _lastMousePoint.X;
            int deltaY = e.Y - _lastMousePoint.Y;
            _lastMousePoint = e.Location;
            if (deltaX == 0 && deltaY == 0)
            {
                return;
            }
            _panMovedSinceMouseDown = true;

            lock (_imageLock)
            {
                _imageOffset = new PointF(_imageOffset.X + deltaX, _imageOffset.Y + deltaY);
            }

            UpdateStatusLabelThrottled();
            InvalidateViewerWhilePanning();
            OnViewChanged();
        }

        private void viewerPanel_MouseUp(object sender, MouseEventArgs e)
        {
            ImageMouseEventArgs imageEvent = CreateImageMouseEventArgs(e);
            OnImageMouseUp(imageEvent);
            if (imageEvent.Handled)
            {
                return;
            }

            if (_isResizingRoi)
            {
                UpdateRoiEditBounds(imageEvent.ImageLocation);
                Rectangle editedBounds = _roiEditBounds;
                _isResizingRoi = false;
                _isEditingRoi = false;
                _roiResizeEdges = RoiResizeEdges.None;
                viewerPanel.Capture = false;
                viewerPanel.Cursor = Cursors.Default;
                viewerPanel.Invalidate();
                StatusText = "ROI 已更新";
                EventHandler<RoiSelectedEventArgs> editedHandler = RoiEdited;
                if (editedHandler != null)
                {
                    editedHandler(this, new RoiSelectedEventArgs(editedBounds));
                }

                return;
            }

            if (_isDrawingRoi)
            {
                _roiCurrentPoint = e.Location;
                _isDrawingRoi = false;
                _isSelectingRoi = false;
                viewerPanel.Capture = false;
                viewerPanel.Cursor = Cursors.Default;
                viewerPanel.Invalidate();
                FinishRoiSelection();
                return;
            }

            bool panMoved = _panMovedSinceMouseDown;
            _panMovedSinceMouseDown = false;
            _isPanning = false;
            if (panMoved)
            {
                _lastPanCompletedUtc = DateTime.UtcNow;
            }
            viewerPanel.Cursor = Cursors.Default;
            UpdateStatusLabel();
            viewerPanel.Invalidate();
            OnViewChanged();
            ScheduleViewportPrefetch();
            if (panMoved)
            {
                SchedulePanOverlayRefresh();
            }
            OnImagePointerMoved(e.Location, true);
        }

        private void SchedulePanOverlayRefresh()
        {
            Task.Delay(PanOverlaySettleIntervalMs).ContinueWith(delegate
            {
                if (IsDisposed || !IsHandleCreated)
                {
                    return;
                }

                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (!IsDisposed && !_isPanning && !IsPanOverlaySettling)
                        {
                            viewerPanel.Invalidate();
                        }
                    }));
                }
                catch (ObjectDisposedException)
                {
                }
                catch (InvalidOperationException)
                {
                }
            });
        }

        private void viewerPanel_MouseEnter(object sender, EventArgs e)
        {
            viewerPanel.Focus();
        }

        private void viewerPanel_MouseLeave(object sender, EventArgs e)
        {
            OnImagePointerMoved(Point.Empty, false);
        }

        private void OnImagePointerMoved(Point viewerPoint, bool isInsideViewer)
        {
            EventHandler<ImagePointerMovedEventArgs> handler = ImagePointerMoved;
            if (handler == null)
            {
                return;
            }

            int imageWidth;
            int imageHeight;
            float zoom;
            PointF offset;
            Point imagePoint = Point.Empty;
            bool isInsideImage = false;
            if (isInsideViewer && TryGetSourceMetrics(out imageWidth, out imageHeight, out zoom, out offset) && zoom > 0f)
            {
                int imageX = (int)Math.Floor((viewerPoint.X - offset.X) / zoom);
                int imageY = (int)Math.Floor((viewerPoint.Y - offset.Y) / zoom);
                imagePoint = new Point(imageX, imageY);
                isInsideImage = imageX >= 0 && imageX < imageWidth && imageY >= 0 && imageY < imageHeight;
            }

            Point controlPoint = Point.Empty;
            if (isInsideViewer && viewerPanel.IsHandleCreated)
            {
                controlPoint = PointToClient(viewerPanel.PointToScreen(viewerPoint));
            }

            handler(this, new ImagePointerMovedEventArgs(
                controlPoint,
                imagePoint,
                isInsideViewer,
                isInsideImage,
                _isPanning || _isSynchronizedPanning));
        }

        private ImageMouseEventArgs CreateImageMouseEventArgs(MouseEventArgs mouseEvent)
        {
            int imageWidth;
            int imageHeight;
            float zoom;
            PointF offset;
            Point imagePoint = Point.Empty;
            bool isInsideImage = false;
            if (TryGetSourceMetrics(out imageWidth, out imageHeight, out zoom, out offset) &&
                zoom > 0f)
            {
                int imageX = (int)Math.Floor((mouseEvent.X - offset.X) / zoom);
                int imageY = (int)Math.Floor((mouseEvent.Y - offset.Y) / zoom);
                imagePoint = new Point(imageX, imageY);
                isInsideImage = imageX >= 0 && imageX < imageWidth &&
                    imageY >= 0 && imageY < imageHeight;
            }

            return new ImageMouseEventArgs(
                mouseEvent.Button,
                mouseEvent.Location,
                imagePoint,
                isInsideImage,
                ModifierKeys);
        }

        private void OnImageMouseDown(ImageMouseEventArgs imageEvent)
        {
            EventHandler<ImageMouseEventArgs> handler = ImageMouseDown;
            if (handler != null)
            {
                handler(this, imageEvent);
            }
        }

        private void OnImageMouseMove(ImageMouseEventArgs imageEvent)
        {
            EventHandler<ImageMouseEventArgs> handler = ImageMouseMove;
            if (handler != null)
            {
                handler(this, imageEvent);
            }
        }

        private void OnImageMouseUp(ImageMouseEventArgs imageEvent)
        {
            EventHandler<ImageMouseEventArgs> handler = ImageMouseUp;
            if (handler != null)
            {
                handler(this, imageEvent);
            }
        }

        private void OnImageOverlayPaint(
            Graphics graphics,
            Rectangle visibleSourceRect,
            float zoom,
            PointF offset)
        {
            EventHandler<ImageOverlayPaintEventArgs> handler = ImageOverlayPaint;
            if (handler != null)
            {
                handler(this, new ImageOverlayPaintEventArgs(
                    graphics,
                    visibleSourceRect,
                    zoom,
                    offset));
            }
        }

        private void ImageDisplayControl_SizeChanged(object sender, EventArgs e)
        {
            viewerPanel.Invalidate();
        }

        private void buttonFitToWindow_Click(object sender, EventArgs e)
        {
            ResetViewToFit(true);
            EventHandler handler = FitViewRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void FitImageToView()
        {
            lock (_imageLock)
            {
                int imageWidth;
                int imageHeight;
                if (!TryGetImageSizeUnsafe(out imageWidth, out imageHeight))
                {
                    _zoom = 1f;
                    _imageOffset = PointF.Empty;
                    return;
                }

                Rectangle bounds = viewerPanel.ClientRectangle;
                bounds.Inflate(-8, -8);
                if (bounds.Width <= 0 || bounds.Height <= 0)
                {
                    _zoom = 1f;
                    _imageOffset = PointF.Empty;
                    return;
                }

                float scaleX = bounds.Width / (float)imageWidth;
                float scaleY = bounds.Height / (float)imageHeight;
                _zoom = Math.Min(scaleX, scaleY);

                float drawWidth = imageWidth * _zoom;
                float drawHeight = imageHeight * _zoom;
                _imageOffset = new PointF(
                    bounds.X + ((bounds.Width - drawWidth) / 2f),
                    bounds.Y + ((bounds.Height - drawHeight) / 2f));
            }
        }

        private void UpdateStatusLabel()
        {
            lock (_imageLock)
            {
                int imageWidth;
                int imageHeight;
                if (!TryGetImageSizeUnsafe(out imageWidth, out imageHeight))
                {
                    ResolutionText = string.Empty;
                    StatusText = "尚未載入圖片";
                    return;
                }

                ResolutionText = imageWidth + " x " + imageHeight;
                float imageX = (-_imageOffset.X) / _zoom;
                float imageY = (-_imageOffset.Y) / _zoom;
                StatusText = string.Format(
                    "Zoom {0:0.00}x | Offset {1:0},{2:0} | Image {3:0},{4:0}",
                    _zoom,
                    _imageOffset.X,
                    _imageOffset.Y,
                    imageX,
                    imageY);
            }
        }

        private void UpdateStatusLabelThrottled()
        {
            DateTime now = DateTime.UtcNow;
            if ((now - _lastStatusUpdateUtc).TotalMilliseconds < StatusUpdateIntervalMs)
            {
                return;
            }

            _lastStatusUpdateUtc = now;
            UpdateStatusLabel();
        }

        private bool TryGetSourceMetrics(out int width, out int height, out float zoom, out PointF offset)
        {
            lock (_imageLock)
            {
                width = 0;
                height = 0;
                TryGetImageSizeUnsafe(out width, out height);
                zoom = _zoom;
                offset = _imageOffset;
                return width > 0 && height > 0;
            }
        }

        public bool TryGetVisibleSourceRectangle(out Rectangle visibleSourceRect)
        {
            lock (_imageLock)
            {
                int imageWidth;
                int imageHeight;
                if (!TryGetImageSizeUnsafe(out imageWidth, out imageHeight))
                {
                    visibleSourceRect = Rectangle.Empty;
                    return false;
                }

                visibleSourceRect = GetVisibleSourceRectangle(
                    imageWidth,
                    imageHeight,
                    viewerPanel.ClientRectangle,
                    _zoom,
                    _imageOffset);
                return visibleSourceRect.Width > 0 && visibleSourceRect.Height > 0;
            }
        }

        private bool TryGetImageSizeUnsafe(out int width, out int height)
        {
            if (_sourceBitmap != null)
            {
                width = _sourceBitmap.Width;
                height = _sourceBitmap.Height;
                return true;
            }

            if (_largeImageSource != null)
            {
                width = _largeImageSource.Width;
                height = _largeImageSource.Height;
                return true;
            }

            width = 0;
            height = 0;
            return false;
        }

        private void DrawLargeImage(Graphics graphics, LargeImageSource source, float zoom, PointF offset, out Rectangle visibleSourceRect)
        {
            visibleSourceRect = Rectangle.Empty;
            if (source == null)
            {
                return;
            }

            visibleSourceRect = GetVisibleSourceRectangle(source.Width, source.Height, viewerPanel.ClientRectangle, zoom, offset);
            if (visibleSourceRect.Width <= 0 || visibleSourceRect.Height <= 0)
            {
                return;
            }

            using (var preview = source.GetBestPreview(zoom))
            {
                InterpolationMode previousInterpolation = graphics.InterpolationMode;
                graphics.InterpolationMode = IsPanning ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic;
                bool previewDrawn = DrawPreviewRegion(graphics, preview.Bitmap, preview.Scale, visibleSourceRect, zoom, offset);
                graphics.InterpolationMode = previousInterpolation;
                if (previewDrawn &&
                    (IsZoomSettling() ||
                    !ShouldRenderTiles(zoom, preview.Scale) ||
                    (IsPanning && !ShouldDrawCachedTilesWhilePanning(zoom, visibleSourceRect))))
                {
                    return;
                }
            }

            int startTileX = (visibleSourceRect.Left / TileSourceSize) * TileSourceSize;
            int endTileX = ((visibleSourceRect.Right + TileSourceSize - 1) / TileSourceSize) * TileSourceSize;
            int startTileY = (visibleSourceRect.Top / TileSourceSize) * TileSourceSize;
            int endTileY = ((visibleSourceRect.Bottom + TileSourceSize - 1) / TileSourceSize) * TileSourceSize;
            int visibleTileColumns = Math.Max(1, (endTileX - startTileX) / TileSourceSize);
            int visibleTileRows = Math.Max(1, (endTileY - startTileY) / TileSourceSize);
            bool prefetchNeighborhood = visibleTileColumns * visibleTileRows <= 48;

            for (int tileY = startTileY; tileY < endTileY; tileY += TileSourceSize)
            {
                for (int tileX = startTileX; tileX < endTileX; tileX += TileSourceSize)
                {
                    Rectangle tileRect = source.GetVisibleTileBounds(new Rectangle(tileX, tileY, TileSourceSize, TileSourceSize));
                    Bitmap tile;
                    bool drewCachedTile = false;
                    if (IsPanning)
                    {
                        drewCachedTile = source.TryDrawCachedTile(
                            tileRect,
                            cachedTile => DrawTile(graphics, cachedTile, tileRect, zoom, offset, true));
                    }

                    if (drewCachedTile)
                    {
                        continue;
                    }

                    if (!IsPanning && source.TryGetTile(tileRect, out tile))
                    {
                        using (tile)
                        {
                            DrawTile(graphics, tile, tileRect, zoom, offset, IsPanning);
                        }
                    }
                    else if (!IsPanning)
                    {
                        // Do not start disk/WIC tile decoding while the user is
                        // dragging. Missing tiles are requested after the pan
                        // ends, when the exact view is rendered again.
                        RequestTile(source, tileRect, prefetchNeighborhood);
                    }
                }
            }
        }

        private void OnLargeImageOverlayPaint(Graphics graphics, LargeImageSource source, Rectangle visibleSourceRect, float zoom, PointF offset)
        {
            if (LargeImageOverlayPaint == null || source == null || visibleSourceRect.Width <= 0 || visibleSourceRect.Height <= 0)
            {
                return;
            }

            LargeImageOverlayPaint(this, new LargeImageOverlayPaintEventArgs(graphics, source, visibleSourceRect, zoom, offset));
        }

        private static Rectangle GetVisibleSourceRectangle(int imageWidth, int imageHeight, Rectangle viewBounds, float zoom, PointF offset)
        {
            if (zoom <= 0f || viewBounds.Width <= 0 || viewBounds.Height <= 0)
            {
                return Rectangle.Empty;
            }

            int left = Math.Max(0, Math.Min(imageWidth, (int)Math.Floor((viewBounds.Left - offset.X) / zoom)));
            int top = Math.Max(0, Math.Min(imageHeight, (int)Math.Floor((viewBounds.Top - offset.Y) / zoom)));
            int right = Math.Max(0, Math.Min(imageWidth, (int)Math.Ceiling((viewBounds.Right - offset.X) / zoom)));
            int bottom = Math.Max(0, Math.Min(imageHeight, (int)Math.Ceiling((viewBounds.Bottom - offset.Y) / zoom)));
            if (right <= left || bottom <= top)
            {
                return Rectangle.Empty;
            }

            return Rectangle.FromLTRB(left, top, right, bottom);
        }

        private static bool DrawPreviewRegion(Graphics graphics, Bitmap previewBitmap, float previewScale, Rectangle visibleSourceRect, float zoom, PointF offset)
        {
            if (previewBitmap == null || previewScale <= 0f)
            {
                return false;
            }

            int sourceLeft = Math.Max(0, Math.Min(previewBitmap.Width - 1, (int)Math.Floor(visibleSourceRect.Left * previewScale)));
            int sourceTop = Math.Max(0, Math.Min(previewBitmap.Height - 1, (int)Math.Floor(visibleSourceRect.Top * previewScale)));
            int sourceRight = Math.Max(sourceLeft + 1, Math.Min(previewBitmap.Width, (int)Math.Ceiling(visibleSourceRect.Right * previewScale)));
            int sourceBottom = Math.Max(sourceTop + 1, Math.Min(previewBitmap.Height, (int)Math.Ceiling(visibleSourceRect.Bottom * previewScale)));
            var sourceRect = Rectangle.FromLTRB(sourceLeft, sourceTop, sourceRight, sourceBottom);
            var destinationRect = RectangleF.FromLTRB(
                offset.X + (visibleSourceRect.Left * zoom),
                offset.Y + (visibleSourceRect.Top * zoom),
                offset.X + (visibleSourceRect.Right * zoom),
                offset.Y + (visibleSourceRect.Bottom * zoom));

            try
            {
                graphics.DrawImage(previewBitmap, destinationRect, sourceRect, GraphicsUnit.Pixel);
                return true;
            }
            catch (OutOfMemoryException ex)
            {
                // GDI+ uses this exception for transient drawing-resource
                // failures too.  The original image and its tiles remain valid.
                Debug.WriteLine(ex);
                return false;
            }
            catch (ArgumentException ex)
            {
                Debug.WriteLine(ex);
                return false;
            }
        }

        private void RequestTile(LargeImageSource source, Rectangle tileRect, bool prefetchNeighborhood)
        {
            source.QueueTile(tileRect, ScheduleTileRefresh);
            if (prefetchNeighborhood)
            {
                source.PrefetchNeighborhood(tileRect, ScheduleTileRefresh);
            }
        }

        private static void DrawTile(Graphics graphics, Bitmap tile, Rectangle tileRect, float zoom, PointF offset, bool lightweight)
        {
            float left = offset.X + (tileRect.Left * zoom);
            float top = offset.Y + (tileRect.Top * zoom);
            float right = offset.X + (tileRect.Right * zoom);
            float bottom = offset.Y + (tileRect.Bottom * zoom);

            float drawLeft = (float)Math.Floor(left);
            float drawTop = (float)Math.Floor(top);
            float drawRight = (float)Math.Ceiling(right);
            float drawBottom = (float)Math.Ceiling(bottom);
            if (drawRight <= drawLeft)
            {
                drawRight = drawLeft + 1f;
            }

            if (drawBottom <= drawTop)
            {
                drawBottom = drawTop + 1f;
            }

            Rectangle drawRect = Rectangle.Round(RectangleF.FromLTRB(drawLeft, drawTop, drawRight, drawBottom));
            InterpolationMode previousInterpolation = graphics.InterpolationMode;
            PixelOffsetMode previousPixelOffset = graphics.PixelOffsetMode;
            // Keep the drag preview readable. Bilinear is considerably cheaper
            // than the settled high-quality path while avoiding the visibly
            // blocky result produced by InterpolationMode.Low.
            graphics.InterpolationMode = lightweight ? InterpolationMode.Bilinear : (zoom >= 1f ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear);
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            using (var attributes = new ImageAttributes())
            {
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                graphics.DrawImage(tile, drawRect, 0, 0, tile.Width, tile.Height, GraphicsUnit.Pixel, attributes);
            }

            graphics.PixelOffsetMode = previousPixelOffset;
            graphics.InterpolationMode = previousInterpolation;
        }

        private static bool ShouldRenderTiles(float zoom, float previewScale)
        {
            if (zoom < TileRenderZoomThreshold)
            {
                return false;
            }

            return zoom > (previewScale * TilePreviewHandoffRatio);
        }

        private bool IsZoomSettling()
        {
            return (DateTime.UtcNow - _lastZoomUtc).TotalMilliseconds < ZoomSettleIntervalMs;
        }

        private void MarkViewZoomChanged()
        {
            _lastZoomUtc = DateTime.UtcNow;
            Task.Delay(ZoomSettleIntervalMs).ContinueWith(
                delegate
                {
                    if (IsDisposed ||
                        (DateTime.UtcNow - _lastZoomUtc).TotalMilliseconds < ZoomSettleIntervalMs)
                    {
                        return;
                    }

                    try
                    {
                        BeginInvoke(new Action(delegate { viewerPanel.Invalidate(); }));
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                    catch (InvalidOperationException)
                    {
                    }
                });
        }

        private static bool ShouldDrawCachedTilesWhilePanning(float zoom, Rectangle visibleSourceRect)
        {
            if (zoom < CachedTilePanZoomThreshold)
            {
                return false;
            }

            int tileColumns = ((visibleSourceRect.Width + TileSourceSize - 1) / TileSourceSize) + 1;
            int tileRows = ((visibleSourceRect.Height + TileSourceSize - 1) / TileSourceSize) + 1;
            return tileColumns * tileRows <= MaxCachedTilesWhilePanning;
        }

        private void InvalidateViewerWhilePanning()
        {
            if (SuppressViewUpdates)
            {
                return;
            }

            DateTime now = DateTime.UtcNow;
            if ((now - _lastPanInvalidateUtc).TotalMilliseconds < PanInvalidateIntervalMs)
            {
                return;
            }

            _lastPanInvalidateUtc = now;
            viewerPanel.Invalidate();
        }

        private void ScheduleTileRefresh()
        {
            if (SuppressViewUpdates || IsDisposed || !IsHandleCreated)
            {
                return;
            }

            // Several background tile workers can finish together. Keep only
            // one UI callback pending; the timer already coalesces the redraw.
            if (Interlocked.Exchange(ref _tileRefreshCallbackPending, 1) != 0)
            {
                return;
            }

            try
            {
                BeginInvoke(
                    new Action(
                        delegate
                        {
                            Interlocked.Exchange(ref _tileRefreshCallbackPending, 0);
                            if (IsDisposed)
                            {
                                return;
                            }

                            _tileRefreshPending = true;
                            if (!_tileRefreshTimer.Enabled)
                            {
                                _tileRefreshTimer.Start();
                            }
                        }));
            }
            catch (ObjectDisposedException)
            {
                Interlocked.Exchange(ref _tileRefreshCallbackPending, 0);
            }
            catch (InvalidOperationException)
            {
                Interlocked.Exchange(ref _tileRefreshCallbackPending, 0);
            }
        }

        private void TileRefreshTimer_Tick(object sender, EventArgs e)
        {
            _tileRefreshTimer.Stop();
            if (SuppressViewUpdates || !_tileRefreshPending || IsDisposed)
            {
                return;
            }

            _tileRefreshPending = false;
            viewerPanel.Invalidate();
        }

        private void DrawRoiOverlay(Graphics graphics, Rectangle? roiOverlay, float zoom, PointF offset)
        {
            if (!roiOverlay.HasValue)
            {
                return;
            }

            RectangleF viewRectangle = ImageRectangleToViewRectangle(roiOverlay.Value, zoom, offset);
            using (var pen = new Pen(Color.LimeGreen, 2f))
            {
                graphics.DrawRectangle(
                    pen,
                    viewRectangle.X,
                    viewRectangle.Y,
                    viewRectangle.Width,
                    viewRectangle.Height);
            }
        }

        private static void DrawRoiOverlays(Graphics graphics, Rectangle[] roiOverlays, float zoom, PointF offset)
        {
            if (roiOverlays == null || roiOverlays.Length == 0)
            {
                return;
            }

            using (var pen = new Pen(Color.LimeGreen, 2f))
            {
                foreach (Rectangle roi in roiOverlays)
                {
                    RectangleF viewRectangle = ImageRectangleToViewRectangle(roi, zoom, offset);
                    graphics.DrawRectangle(pen, viewRectangle.X, viewRectangle.Y, viewRectangle.Width, viewRectangle.Height);
                }
            }
        }

        private void DrawActiveRoiSelection(Graphics graphics)
        {
            if (!_isDrawingRoi)
            {
                return;
            }

            Rectangle viewRectangle = NormalizeViewRectangle(_roiStartPoint, _roiCurrentPoint);
            if (viewRectangle.Width < 1 || viewRectangle.Height < 1)
            {
                return;
            }

            using (var pen = new Pen(Color.LimeGreen, 2f))
            {
                graphics.DrawRectangle(pen, viewRectangle);
            }
        }

        private void DrawRoiEditOverlay(Graphics graphics, float zoom, PointF offset)
        {
            if (!_isEditingRoi)
            {
                return;
            }

            RectangleF viewRectangle = ImageRectangleToViewRectangle(
                _roiEditBounds,
                zoom,
                offset);
            using (var outline = new Pen(Color.DarkOrange, 2f))
            using (var handleFill = new SolidBrush(Color.White))
            using (var handleOutline = new Pen(Color.DarkOrange, 1.5f))
            {
                graphics.DrawRectangle(
                    outline,
                    viewRectangle.X,
                    viewRectangle.Y,
                    viewRectangle.Width,
                    viewRectangle.Height);

                const float handleSize = 7f;
                PointF[] handleCenters =
                {
                    new PointF(viewRectangle.Left, viewRectangle.Top),
                    new PointF(viewRectangle.Left + (viewRectangle.Width / 2f), viewRectangle.Top),
                    new PointF(viewRectangle.Right, viewRectangle.Top),
                    new PointF(viewRectangle.Right, viewRectangle.Top + (viewRectangle.Height / 2f)),
                    new PointF(viewRectangle.Right, viewRectangle.Bottom),
                    new PointF(viewRectangle.Left + (viewRectangle.Width / 2f), viewRectangle.Bottom),
                    new PointF(viewRectangle.Left, viewRectangle.Bottom),
                    new PointF(viewRectangle.Left, viewRectangle.Top + (viewRectangle.Height / 2f))
                };
                foreach (PointF center in handleCenters)
                {
                    var handle = new RectangleF(
                        center.X - (handleSize / 2f),
                        center.Y - (handleSize / 2f),
                        handleSize,
                        handleSize);
                    graphics.FillRectangle(handleFill, handle);
                    graphics.DrawRectangle(handleOutline, handle.X, handle.Y, handle.Width, handle.Height);
                }
            }
        }

        private RoiResizeEdges FindRoiResizeEdges(Point viewPoint)
        {
            RectangleF viewRectangle = ImageRectangleToViewRectangle(
                _roiEditBounds,
                _zoom,
                _imageOffset);
            const float tolerance = 8f;
            bool withinVerticalEdge = viewPoint.Y >= viewRectangle.Top - tolerance &&
                viewPoint.Y <= viewRectangle.Bottom + tolerance;
            bool withinHorizontalEdge = viewPoint.X >= viewRectangle.Left - tolerance &&
                viewPoint.X <= viewRectangle.Right + tolerance;
            bool nearLeft = withinVerticalEdge && Math.Abs(viewPoint.X - viewRectangle.Left) <= tolerance;
            bool nearRight = withinVerticalEdge && Math.Abs(viewPoint.X - viewRectangle.Right) <= tolerance;
            bool nearTop = withinHorizontalEdge && Math.Abs(viewPoint.Y - viewRectangle.Top) <= tolerance;
            bool nearBottom = withinHorizontalEdge && Math.Abs(viewPoint.Y - viewRectangle.Bottom) <= tolerance;

            if (nearLeft && nearRight)
            {
                if (Math.Abs(viewPoint.X - viewRectangle.Left) <= Math.Abs(viewPoint.X - viewRectangle.Right))
                {
                    nearRight = false;
                }
                else
                {
                    nearLeft = false;
                }
            }

            if (nearTop && nearBottom)
            {
                if (Math.Abs(viewPoint.Y - viewRectangle.Top) <= Math.Abs(viewPoint.Y - viewRectangle.Bottom))
                {
                    nearBottom = false;
                }
                else
                {
                    nearTop = false;
                }
            }

            RoiResizeEdges edges = RoiResizeEdges.None;
            if (nearLeft)
            {
                edges |= RoiResizeEdges.Left;
            }

            if (nearTop)
            {
                edges |= RoiResizeEdges.Top;
            }

            if (nearRight)
            {
                edges |= RoiResizeEdges.Right;
            }

            if (nearBottom)
            {
                edges |= RoiResizeEdges.Bottom;
            }

            return edges;
        }

        private static Cursor GetRoiResizeCursor(RoiResizeEdges edges)
        {
            if (edges == RoiResizeEdges.None)
            {
                return Cursors.Default;
            }

            bool horizontal = (edges & (RoiResizeEdges.Left | RoiResizeEdges.Right)) != 0;
            bool vertical = (edges & (RoiResizeEdges.Top | RoiResizeEdges.Bottom)) != 0;
            if (horizontal && vertical)
            {
                bool sameDiagonal =
                    ((edges & RoiResizeEdges.Left) != 0) ==
                    ((edges & RoiResizeEdges.Top) != 0);
                return sameDiagonal ? Cursors.SizeNWSE : Cursors.SizeNESW;
            }

            return horizontal ? Cursors.SizeWE : Cursors.SizeNS;
        }

        private void UpdateRoiEditBounds(Point imagePoint)
        {
            lock (_imageLock)
            {
                int imageWidth;
                int imageHeight;
                if (!TryGetImageSizeUnsafe(out imageWidth, out imageHeight))
                {
                    return;
                }

                int left = _roiEditBounds.Left;
                int top = _roiEditBounds.Top;
                int right = _roiEditBounds.Right;
                int bottom = _roiEditBounds.Bottom;
                const int minimumSize = 3;
                int x = Math.Max(0, Math.Min(imageWidth, imagePoint.X));
                int y = Math.Max(0, Math.Min(imageHeight, imagePoint.Y));

                if ((_roiResizeEdges & RoiResizeEdges.Left) != 0)
                {
                    left = Math.Min(x, right - minimumSize);
                }
                else if ((_roiResizeEdges & RoiResizeEdges.Right) != 0)
                {
                    right = Math.Max(left + minimumSize, x);
                    right = Math.Min(imageWidth, right);
                }

                if ((_roiResizeEdges & RoiResizeEdges.Top) != 0)
                {
                    top = Math.Min(y, bottom - minimumSize);
                }
                else if ((_roiResizeEdges & RoiResizeEdges.Bottom) != 0)
                {
                    bottom = Math.Max(top + minimumSize, y);
                    bottom = Math.Min(imageHeight, bottom);
                }

                _roiEditBounds = Rectangle.FromLTRB(left, top, right, bottom);
            }
        }

        private Rectangle ClampRoiToImage(Rectangle roi)
        {
            lock (_imageLock)
            {
                int imageWidth;
                int imageHeight;
                if (!TryGetImageSizeUnsafe(out imageWidth, out imageHeight))
                {
                    return Rectangle.Empty;
                }

                int left = Math.Max(0, Math.Min(imageWidth, roi.Left));
                int top = Math.Max(0, Math.Min(imageHeight, roi.Top));
                int right = Math.Max(left, Math.Min(imageWidth, roi.Right));
                int bottom = Math.Max(top, Math.Min(imageHeight, roi.Bottom));
                return Rectangle.FromLTRB(left, top, right, bottom);
            }
        }

        private void FinishRoiSelection()
        {
            Rectangle viewRectangle = NormalizeViewRectangle(_roiStartPoint, _roiCurrentPoint);
            if (viewRectangle.Width < 3 || viewRectangle.Height < 3)
            {
                StatusText = "ROI 範圍太小";
                return;
            }

            Rectangle imageRectangle;
            if (!TryConvertViewRectangleToImageRectangle(viewRectangle, out imageRectangle))
            {
                StatusText = "ROI 未落在圖片範圍內";
                return;
            }

            EventHandler<RoiSelectedEventArgs> handler = RoiSelected;
            if (handler != null)
            {
                handler(this, new RoiSelectedEventArgs(imageRectangle));
            }
        }

        private bool TryConvertViewRectangleToImageRectangle(Rectangle viewRectangle, out Rectangle imageRectangle)
        {
            lock (_imageLock)
            {
                imageRectangle = Rectangle.Empty;
                int imageWidth;
                int imageHeight;
                if (!TryGetImageSizeUnsafe(out imageWidth, out imageHeight) || _zoom <= 0f)
                {
                    return false;
                }

                float left = (viewRectangle.Left - _imageOffset.X) / _zoom;
                float top = (viewRectangle.Top - _imageOffset.Y) / _zoom;
                float right = (viewRectangle.Right - _imageOffset.X) / _zoom;
                float bottom = (viewRectangle.Bottom - _imageOffset.Y) / _zoom;

                int imageLeft = Math.Max(0, Math.Min(imageWidth, (int)Math.Floor(left)));
                int imageTop = Math.Max(0, Math.Min(imageHeight, (int)Math.Floor(top)));
                int imageRight = Math.Max(0, Math.Min(imageWidth, (int)Math.Ceiling(right)));
                int imageBottom = Math.Max(0, Math.Min(imageHeight, (int)Math.Ceiling(bottom)));

                if (imageRight <= imageLeft || imageBottom <= imageTop)
                {
                    return false;
                }

                imageRectangle = Rectangle.FromLTRB(imageLeft, imageTop, imageRight, imageBottom);
                return true;
            }
        }

        private static Rectangle NormalizeViewRectangle(Point start, Point end)
        {
            int left = Math.Min(start.X, end.X);
            int top = Math.Min(start.Y, end.Y);
            int right = Math.Max(start.X, end.X);
            int bottom = Math.Max(start.Y, end.Y);
            return Rectangle.FromLTRB(left, top, right, bottom);
        }

        private static Rectangle NormalizeImageRectangle(Rectangle rectangle)
        {
            int left = Math.Min(rectangle.Left, rectangle.Right);
            int top = Math.Min(rectangle.Top, rectangle.Bottom);
            int right = Math.Max(rectangle.Left, rectangle.Right);
            int bottom = Math.Max(rectangle.Top, rectangle.Bottom);
            return Rectangle.FromLTRB(left, top, right, bottom);
        }

        private static RectangleF ImageRectangleToViewRectangle(Rectangle rectangle, float zoom, PointF offset)
        {
            return new RectangleF(
                offset.X + (rectangle.X * zoom),
                offset.Y + (rectangle.Y * zoom),
                rectangle.Width * zoom,
                rectangle.Height * zoom);
        }

        private static float ClampZoom(float zoom)
        {
            if (zoom < 0.02f)
            {
                return 0.02f;
            }

            if (zoom > 50f)
            {
                return 50f;
            }

            return zoom;
        }

        private static Bitmap CreateDisplayBitmap(Image source)
        {
            if (source == null)
            {
                throw new ArgumentNullException("source");
            }

            try
            {
                var bitmap = new Bitmap(source);
                Bitmap displayBitmap = EnsureGrayscaleBitmap(bitmap);
                if (!ReferenceEquals(displayBitmap, bitmap))
                {
                    bitmap.Dispose();
                }

                return displayBitmap;
            }
            catch (ArgumentException)
            {
                return CreateScaledDisplayBitmap(source);
            }
            catch (OutOfMemoryException)
            {
                return CreateScaledDisplayBitmap(source);
            }
        }

        private static Bitmap CreateScaledDisplayBitmap(Image source)
        {
            long sourcePixels = (long)source.Width * source.Height;
            double scale = sourcePixels > MaxDisplayPixels
                ? Math.Sqrt(MaxDisplayPixels / (double)sourcePixels)
                : 1.0;
            int displayWidth = Math.Max(1, (int)Math.Round(source.Width * scale));
            int displayHeight = Math.Max(1, (int)Math.Round(source.Height * scale));
            return CreateGrayscaleBitmap(source, displayWidth, displayHeight);
        }

        private static Bitmap EnsureGrayscaleBitmap(Bitmap bitmap)
        {
            if (bitmap == null)
            {
                throw new ArgumentNullException("bitmap");
            }

            if (IsGrayscaleBitmap(bitmap))
            {
                return bitmap;
            }

            Bitmap grayscaleBitmap = CreateGrayscaleBitmap(bitmap);
            return grayscaleBitmap;
        }

        private static Bitmap CreateGrayscaleBitmap(Image source)
        {
            return CreateGrayscaleBitmap(source, source.Width, source.Height);
        }

        private static Bitmap CreateGrayscaleBitmap(Image source, int width, int height)
        {
            if (source == null)
            {
                throw new ArgumentNullException("source");
            }

            var grayscaleBitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            grayscaleBitmap.SetResolution(source.HorizontalResolution, source.VerticalResolution);

            using (Graphics graphics = Graphics.FromImage(grayscaleBitmap))
            using (var attributes = new ImageAttributes())
            {
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.Half;
                var colorMatrix = new ColorMatrix(new[]
                {
                    new[] { 0.299f, 0.299f, 0.299f, 0f, 0f },
                    new[] { 0.587f, 0.587f, 0.587f, 0f, 0f },
                    new[] { 0.114f, 0.114f, 0.114f, 0f, 0f },
                    new[] { 0f, 0f, 0f, 1f, 0f },
                    new[] { 0f, 0f, 0f, 0f, 1f }
                });

                attributes.SetColorMatrix(colorMatrix);
                graphics.DrawImage(
                    source,
                    new Rectangle(0, 0, width, height),
                    0,
                    0,
                    source.Width,
                    source.Height,
                    GraphicsUnit.Pixel,
                    attributes);
            }

            return grayscaleBitmap;
        }

        private static bool IsGrayscaleBitmap(Bitmap bitmap)
        {
            if (bitmap == null)
            {
                return false;
            }

            if (bitmap.PixelFormat == PixelFormat.Format8bppIndexed && IsGrayscalePalette(bitmap.Palette))
            {
                return true;
            }

            PixelFormat pixelFormat = bitmap.PixelFormat;
            if (pixelFormat == PixelFormat.Format24bppRgb ||
                pixelFormat == PixelFormat.Format32bppRgb ||
                pixelFormat == PixelFormat.Format32bppArgb ||
                pixelFormat == PixelFormat.Format32bppPArgb)
            {
                return IsLockBitsGrayscale(bitmap, pixelFormat);
            }

            using (Bitmap readableBitmap = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format24bppRgb))
            {
                readableBitmap.SetResolution(bitmap.HorizontalResolution, bitmap.VerticalResolution);
                using (Graphics graphics = Graphics.FromImage(readableBitmap))
                {
                    graphics.DrawImage(bitmap, 0, 0, bitmap.Width, bitmap.Height);
                }

                return IsLockBitsGrayscale(readableBitmap, PixelFormat.Format24bppRgb);
            }
        }

        private static bool IsGrayscalePalette(ColorPalette palette)
        {
            foreach (Color color in palette.Entries)
            {
                if (color.R != color.G || color.G != color.B)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsLockBitsGrayscale(Bitmap bitmap, PixelFormat pixelFormat)
        {
            Rectangle bounds = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            BitmapData data = null;

            try
            {
                data = bitmap.LockBits(bounds, ImageLockMode.ReadOnly, pixelFormat);
                int bytesPerPixel = Image.GetPixelFormatSize(pixelFormat) / 8;
                int stride = data.Stride;
                int rowBytes = bitmap.Width * bytesPerPixel;

                byte[] pixels = new byte[Math.Abs(stride) * bitmap.Height];
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);

                for (int y = 0; y < bitmap.Height; y++)
                {
                    int rowStart = y * Math.Abs(stride);
                    for (int x = 0; x < rowBytes; x += bytesPerPixel)
                    {
                        byte blue = pixels[rowStart + x];
                        byte green = pixels[rowStart + x + 1];
                        byte red = pixels[rowStart + x + 2];
                        if (red != green || green != blue)
                        {
                            return false;
                        }
                    }
                }

                return true;
            }
            finally
            {
                if (data != null)
                {
                    bitmap.UnlockBits(data);
                }
            }
        }

        private void OnViewChanged()
        {
            if (_suppressViewChanged)
            {
                return;
            }

            EventHandler handler = ViewChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void OnImageSourceViewChanged()
        {
            _isUpdatingImageSource = true;
            try
            {
                OnViewChanged();
            }
            finally
            {
                _isUpdatingImageSource = false;
            }
        }

        private void DisposeCurrentImage()
        {
            if (_sourceBitmap != null)
            {
                _sourceBitmap.ReleaseReference();
                _sourceBitmap = null;
            }

            if (_largeImageSource != null)
            {
                _largeImageSource.ReleaseReference();
                _largeImageSource = null;
            }
        }
    }

    public struct ImageViewState
    {
        public ImageViewState(float zoom, PointF offset)
        {
            Zoom = zoom;
            Offset = offset;
        }

        public float Zoom { get; private set; }

        public PointF Offset { get; private set; }
    }

    public class RoiSelectedEventArgs : EventArgs
    {
        public RoiSelectedEventArgs(Rectangle roi)
        {
            Roi = roi;
        }

        public Rectangle Roi { get; private set; }
    }

    public class ImagePointerMovedEventArgs : EventArgs
    {
        public ImagePointerMovedEventArgs(
            Point controlLocation,
            Point imageLocation,
            bool isInsideViewer,
            bool isInsideImage,
            bool isPanning)
        {
            ControlLocation = controlLocation;
            ImageLocation = imageLocation;
            IsInsideViewer = isInsideViewer;
            IsInsideImage = isInsideImage;
            IsPanning = isPanning;
        }

        public Point ControlLocation { get; private set; }

        public Point ImageLocation { get; private set; }

        public bool IsInsideViewer { get; private set; }

        public bool IsInsideImage { get; private set; }

        public bool IsPanning { get; private set; }
    }

    public class ImageMouseEventArgs : EventArgs
    {
        public ImageMouseEventArgs(
            MouseButtons button,
            Point controlLocation,
            Point imageLocation,
            bool isInsideImage,
            Keys modifiers)
        {
            Button = button;
            ControlLocation = controlLocation;
            ImageLocation = imageLocation;
            IsInsideImage = isInsideImage;
            Modifiers = modifiers;
        }

        public MouseButtons Button { get; private set; }

        public Point ControlLocation { get; private set; }

        public Point ImageLocation { get; private set; }

        public bool IsInsideImage { get; private set; }

        public Keys Modifiers { get; private set; }

        public bool Handled { get; set; }
    }

    public class ImageOverlayPaintEventArgs : EventArgs
    {
        public ImageOverlayPaintEventArgs(
            Graphics graphics,
            Rectangle visibleSourceRect,
            float zoom,
            PointF offset)
        {
            Graphics = graphics;
            VisibleSourceRect = visibleSourceRect;
            Zoom = zoom;
            Offset = offset;
        }

        public Graphics Graphics { get; private set; }

        public Rectangle VisibleSourceRect { get; private set; }

        public float Zoom { get; private set; }

        public PointF Offset { get; private set; }
    }

    public class LargeImageOverlayPaintEventArgs : EventArgs
    {
        public LargeImageOverlayPaintEventArgs(Graphics graphics, LargeImageSource source, Rectangle visibleSourceRect, float zoom, PointF offset)
        {
            Graphics = graphics;
            Source = source;
            VisibleSourceRect = visibleSourceRect;
            Zoom = zoom;
            Offset = offset;
        }

        public Graphics Graphics { get; private set; }

        public LargeImageSource Source { get; private set; }

        public Rectangle VisibleSourceRect { get; private set; }

        public float Zoom { get; private set; }

        public PointF Offset { get; private set; }
    }
}
