using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using IntegratedImageProcessingApp.Services;
using Cv = OpenCvSharp;
using SW = System.Windows;
using SWM = System.Windows.Media;
using SWMI = System.Windows.Media.Imaging;

namespace IntegratedImageProcessingApp.Controls
{
    public sealed class LargeImageSource : IDisposable
    {
        private const int TileSourceSize = 1024;
        private const int MaxDisplayTileCacheCount = 384;
        private const int MaxViewportPrefetchTileCount = 256;
        private const int MaxPreviewDimension = 3072;
        private readonly object _sync = new object();
        private readonly string _filePath;
        private readonly FileStream _stream;
        private readonly InspectionImageFile _inspectionFile;
        private readonly SWMI.BitmapFrame _frame;
        private LargeImageSource _backingSource;
        private Func<Rectangle, Bitmap> _tileBitmapFactory;
        private Cv.Mat _memoryGray;
        private readonly Dictionary<string, Bitmap> _tileCache;
        private readonly LinkedList<string> _tileOrder;
        private readonly HashSet<string> _pendingTiles;
        private readonly List<PreviewLevel> _previewLevels;
        private GCHandle _memoryBufferHandle;
        private int _referenceCount = 1;
        private bool _previewBuildQueued;
        private bool _disposed;

        internal LargeImageSource(InspectionImageFile file) : this(file.WorkingPath)
        {
            _inspectionFile = file.Retain();
        }

        public LargeImageSource(string filePath)
        {
            _filePath = filePath;
            _stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            try
            {
                var decoder = SWMI.BitmapDecoder.Create(_stream, SWMI.BitmapCreateOptions.PreservePixelFormat, SWMI.BitmapCacheOption.OnDemand);
                _frame = decoder.Frames[0];
                _frame.Freeze();
                Width = _frame.PixelWidth;
                Height = _frame.PixelHeight;
                SourceIsGrayscale = IsGrayscalePixelFormat(_frame.Format);
                _tileCache = new Dictionary<string, Bitmap>(StringComparer.Ordinal);
                _tileOrder = new LinkedList<string>();
                _pendingTiles = new HashSet<string>(StringComparer.Ordinal);
                _previewLevels = new List<PreviewLevel>();
                InitializePreviewLevels();
                CreateFastPreview();
            }
            catch
            {
                if (_previewLevels != null)
                    foreach (PreviewLevel level in _previewLevels)
                        if (level.Bitmap != null) level.Bitmap.Dispose();
                _stream.Dispose();
                throw;
            }
        }

        // Owns a full-resolution 8-bit grayscale Mat. This keeps generated
        // OpenCV results tile-backed without writing a temporary image file.
        public LargeImageSource(Cv.Mat grayscale)
        {
            if (grayscale == null || grayscale.Empty() || grayscale.Type() != Cv.MatType.CV_8UC1)
            {
                throw new ArgumentException("記憶體影像必須是有效的 8-bit 灰階 Mat。", "grayscale");
            }

            _memoryGray = grayscale;
            Width = grayscale.Width;
            Height = grayscale.Height;
            SourceIsGrayscale = true;
            _tileCache = new Dictionary<string, Bitmap>(StringComparer.Ordinal);
            _tileOrder = new LinkedList<string>();
            _pendingTiles = new HashSet<string>(StringComparer.Ordinal);
            _previewLevels = new List<PreviewLevel>();
            InitializePreviewLevels();
            CreateFastPreview();
        }

        // Pins the camera-owned grayscale buffer and wraps it without copying
        // the full frame. The caller must not modify the buffer after passing
        // it in; this source keeps it alive until its final reference is released.
        public LargeImageSource(byte[] grayscaleBuffer, int width, int height, int stride)
        {
            if (grayscaleBuffer == null)
            {
                throw new ArgumentNullException("grayscaleBuffer");
            }
            if (width <= 0 || height <= 0 || stride < width ||
                grayscaleBuffer.LongLength < (long)stride * height)
            {
                throw new ArgumentOutOfRangeException("grayscaleBuffer", "記憶體灰階影像的尺寸或行距無效。");
            }

            _tileCache = new Dictionary<string, Bitmap>(StringComparer.Ordinal);
            _tileOrder = new LinkedList<string>();
            _pendingTiles = new HashSet<string>(StringComparer.Ordinal);
            _previewLevels = new List<PreviewLevel>();
            try
            {
                _memoryBufferHandle = GCHandle.Alloc(grayscaleBuffer, GCHandleType.Pinned);
                _memoryGray = Cv.Mat.FromPixelData(
                    height,
                    width,
                    Cv.MatType.CV_8UC1,
                    _memoryBufferHandle.AddrOfPinnedObject(),
                    stride);
                Width = width;
                Height = height;
                SourceIsGrayscale = true;
                InitializePreviewLevels();
                CreateFastPreview();
            }
            catch
            {
                if (_memoryGray != null)
                {
                    _memoryGray.Dispose();
                    _memoryGray = null;
                }
                if (_memoryBufferHandle.IsAllocated)
                {
                    _memoryBufferHandle.Free();
                }
                throw;
            }
        }

        public LargeImageSource(
            LargeImageSource backingSource,
            Func<Rectangle, Bitmap> tileBitmapFactory,
            Bitmap overview,
            float overviewScale)
        {
            if (backingSource == null)
            {
                throw new ArgumentNullException("backingSource");
            }
            if (tileBitmapFactory == null)
            {
                throw new ArgumentNullException("tileBitmapFactory");
            }
            if (overview == null || overview.Width <= 0 || overview.Height <= 0)
            {
                throw new ArgumentException("虛擬影像需要有效的全覽預覽。", "overview");
            }

            _backingSource = backingSource.AddReference();
            _tileBitmapFactory = tileBitmapFactory;
            Width = backingSource.Width;
            Height = backingSource.Height;
            SourceIsGrayscale = backingSource.SourceIsGrayscale;
            _tileCache = new Dictionary<string, Bitmap>(StringComparer.Ordinal);
            _tileOrder = new LinkedList<string>();
            _pendingTiles = new HashSet<string>(StringComparer.Ordinal);
            _previewLevels = new List<PreviewLevel>();
            InitializePreviewLevels();

            PreviewLevel closest = null;
            float scaleDifference = float.MaxValue;
            foreach (PreviewLevel level in _previewLevels)
            {
                float difference = Math.Abs(level.Scale - overviewScale);
                if (difference < scaleDifference)
                {
                    closest = level;
                    scaleDifference = difference;
                }
            }

            if (closest == null)
            {
                LargeImageSource source = _backingSource;
                _backingSource = null;
                source.ReleaseReference();
                throw new InvalidOperationException("找不到可用的全覽預覽層級。");
            }

            try
            {
                closest.Bitmap = new Bitmap(overview);
            }
            catch
            {
                LargeImageSource source = _backingSource;
                _backingSource = null;
                source.ReleaseReference();
                throw;
            }
        }

        public int Width { get; private set; }

        public int Height { get; private set; }

        public bool SourceIsGrayscale { get; private set; }

        // The display path remains WIC/tile based.  Consumers that need a
        // native processing buffer can use this path to build their own cache.
        public string FilePath
        {
            get { return _filePath; }
        }

        public bool IsMemoryBacked
        {
            get { return _memoryGray != null; }
        }

        public Cv.Mat CreateGrayscaleMatView(Rectangle sourceRect)
        {
            lock (_sync)
            {
                ThrowIfDisposed();
                if (_memoryGray == null)
                {
                    throw new InvalidOperationException("此影像來源不是記憶體灰階影像。");
                }

                Rectangle normalized = NormalizeRect(sourceRect);
                return new Cv.Mat(_memoryGray, new Cv.Rect(
                    normalized.X,
                    normalized.Y,
                    normalized.Width,
                    normalized.Height));
            }
        }

        public void PreloadAllTiles(CancellationToken cancellationToken)
        {
            for (int y = 0; y < Height; y += TileSourceSize)
            {
                for (int x = 0; x < Width; x += TileSourceSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Rectangle tileRect = new Rectangle(
                        x,
                        y,
                        Math.Min(TileSourceSize, Width - x),
                        Math.Min(TileSourceSize, Height - y));
                    string key = CreateTileKey(tileRect);
                    lock (_sync)
                    {
                        ThrowIfDisposed();
                        if (_tileCache.ContainsKey(key))
                        {
                            TouchKey(key);
                            continue;
                        }

                        AddTileToCacheUnsafe(key, CreateTileBitmap(tileRect));
                    }
                }
            }
        }

        public LargeImageSource AddReference()
        {
            lock (_sync)
            {
                ThrowIfDisposed();
                _referenceCount++;
                return this;
            }
        }

        public void ReleaseReference()
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                _referenceCount--;
                if (_referenceCount > 0)
                {
                    return;
                }
            }

            Dispose();
        }

        public static Size ReadImageSize(string filePath)
        {
            using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var decoder = SWMI.BitmapDecoder.Create(stream, SWMI.BitmapCreateOptions.PreservePixelFormat, SWMI.BitmapCacheOption.OnDemand);
                SWMI.BitmapFrame frame = decoder.Frames[0];
                return new Size(frame.PixelWidth, frame.PixelHeight);
            }
        }

        public Rectangle GetVisibleTileBounds(Rectangle sourceRect)
        {
            var normalized = NormalizeRect(sourceRect);
            var tileX = (normalized.X / TileSourceSize) * TileSourceSize;
            var tileY = (normalized.Y / TileSourceSize) * TileSourceSize;
            var width = Math.Min(TileSourceSize, Width - tileX);
            var height = Math.Min(TileSourceSize, Height - tileY);
            return new Rectangle(tileX, tileY, width, height);
        }

        public Bitmap CreateRegionBitmap(Rectangle sourceRect)
        {
            Rectangle normalized;
            lock (_sync)
            {
                ThrowIfDisposed();
                normalized = NormalizeRect(sourceRect);
            }

            return CreateTileBitmap(normalized);
        }

        // Build a region from the 1024px source tiles so adjacent processing
        // chunks reuse decoded pixels instead of decoding overlapping regions.
        public Bitmap CreateRegionBitmapFromTiles(Rectangle sourceRect)
        {
            Rectangle normalized;
            lock (_sync)
            {
                ThrowIfDisposed();
                normalized = NormalizeRect(sourceRect);
            }

            var result = new Bitmap(normalized.Width, normalized.Height, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(result))
            {
                graphics.Clear(Color.Black);
                lock (_sync)
                {
                    ThrowIfDisposed();
                    int firstTileX = (normalized.Left / TileSourceSize) * TileSourceSize;
                    int firstTileY = (normalized.Top / TileSourceSize) * TileSourceSize;
                    int lastTileX = ((normalized.Right - 1) / TileSourceSize) * TileSourceSize;
                    int lastTileY = ((normalized.Bottom - 1) / TileSourceSize) * TileSourceSize;

                    for (int tileY = firstTileY; tileY <= lastTileY; tileY += TileSourceSize)
                    {
                        for (int tileX = firstTileX; tileX <= lastTileX; tileX += TileSourceSize)
                        {
                            Rectangle tileRect = new Rectangle(
                                tileX,
                                tileY,
                                Math.Min(TileSourceSize, Width - tileX),
                                Math.Min(TileSourceSize, Height - tileY));
                            string key = CreateTileKey(tileRect);
                            Bitmap tile;
                            if (!_tileCache.TryGetValue(key, out tile))
                            {
                                tile = CreateTileBitmap(tileRect);
                                AddTileToCacheUnsafe(key, tile);
                                tile = _tileCache[key];
                            }
                            else
                            {
                                TouchKey(key);
                            }

                            Rectangle copyRect = Rectangle.Intersect(normalized, tileRect);
                            if (copyRect.Width <= 0 || copyRect.Height <= 0)
                            {
                                continue;
                            }

                            Rectangle sourcePart = new Rectangle(
                                copyRect.X - tileRect.X,
                                copyRect.Y - tileRect.Y,
                                copyRect.Width,
                                copyRect.Height);
                            Rectangle destination = new Rectangle(
                                copyRect.X - normalized.X,
                                copyRect.Y - normalized.Y,
                                copyRect.Width,
                                copyRect.Height);
                            graphics.DrawImage(tile, destination, sourcePart.X, sourcePart.Y,
                                sourcePart.Width, sourcePart.Height, GraphicsUnit.Pixel);
                        }
                    }
                }
            }

            return result;
        }

        public byte[,] CreateGrayRegionFromTiles(Rectangle sourceRect)
        {
            Rectangle normalized;
            lock (_sync)
            {
                ThrowIfDisposed();
                normalized = NormalizeRect(sourceRect);
            }

            var result = new byte[normalized.Width, normalized.Height];
            int firstTileX = (normalized.Left / TileSourceSize) * TileSourceSize;
            int firstTileY = (normalized.Top / TileSourceSize) * TileSourceSize;
            int lastTileX = ((normalized.Right - 1) / TileSourceSize) * TileSourceSize;
            int lastTileY = ((normalized.Bottom - 1) / TileSourceSize) * TileSourceSize;
            for (int tileY = firstTileY; tileY <= lastTileY; tileY += TileSourceSize)
            {
                for (int tileX = firstTileX; tileX <= lastTileX; tileX += TileSourceSize)
                {
                    Rectangle tileRect = new Rectangle(
                        tileX,
                        tileY,
                        Math.Min(TileSourceSize, Width - tileX),
                        Math.Min(TileSourceSize, Height - tileY));
                    string key = CreateTileKey(tileRect);
                    Bitmap tileSnapshot = null;
                    lock (_sync)
                    {
                        ThrowIfDisposed();
                        Bitmap tile;
                        if (_tileCache.TryGetValue(key, out tile))
                        {
                            TouchKey(key);
                            tileSnapshot = (Bitmap)tile.Clone();
                        }
                    }

                    if (tileSnapshot == null)
                    {
                        // WIC decoding is deliberately outside _sync. The UI
                        // may request its own display tile while this runs.
                        Bitmap decodedTile = CreateTileBitmap(tileRect);
                        try
                        {
                            lock (_sync)
                            {
                                ThrowIfDisposed();
                                Bitmap cachedTile;
                                if (!_tileCache.TryGetValue(key, out cachedTile))
                                {
                                    AddTileToCacheUnsafe(key, decodedTile);
                                    decodedTile = null;
                                    cachedTile = _tileCache[key];
                                }
                                else
                                {
                                    TouchKey(key);
                                }

                                tileSnapshot = (Bitmap)cachedTile.Clone();
                            }
                        }
                        finally
                        {
                            if (decodedTile != null)
                            {
                                decodedTile.Dispose();
                            }
                        }
                    }

                    try
                    {
                        Rectangle copyRect = Rectangle.Intersect(normalized, tileRect);
                        BitmapData data = tileSnapshot.LockBits(
                            new Rectangle(0, 0, tileSnapshot.Width, tileSnapshot.Height),
                            ImageLockMode.ReadOnly,
                            tileSnapshot.PixelFormat);
                        try
                        {
                            int bytesPerPixel = Math.Max(1, Image.GetPixelFormatSize(tileSnapshot.PixelFormat) / 8);
                            int sourceStride = Math.Abs(data.Stride);
                            byte[] sourceRow = new byte[sourceStride];
                            for (int y = copyRect.Top; y < copyRect.Bottom; y++)
                            {
                                int sourceY = y - tileRect.Top;
                                int targetY = y - normalized.Top;
                                Marshal.Copy(data.Scan0 + (sourceY * data.Stride), sourceRow, 0, sourceStride);
                                for (int x = copyRect.Left; x < copyRect.Right; x++)
                                {
                                    int sourceX = x - tileRect.Left;
                                    int offset = sourceX * bytesPerPixel;
                                    byte b = sourceRow[offset];
                                    byte g = bytesPerPixel > 1 ? sourceRow[offset + 1] : b;
                                    byte r = bytesPerPixel > 2 ? sourceRow[offset + 2] : b;
                                    result[x - normalized.Left, targetY] = (byte)((r + g + b) / 3);
                                }
                            }
                        }
                        finally
                        {
                            tileSnapshot.UnlockBits(data);
                        }
                    }
                    finally
                    {
                        tileSnapshot.Dispose();
                    }
                }
            }

            return result;
        }

        public bool TryCreateRegionBitmapFromCachedTile(Rectangle sourceRect, out Bitmap region)
        {
            region = null;
            lock (_sync)
            {
                ThrowIfDisposed();
                Rectangle normalized = NormalizeRect(sourceRect);
                Rectangle tileRect = GetVisibleTileBounds(normalized);
                string key = CreateTileKey(tileRect);
                Bitmap cachedTile;
                if (!_tileCache.TryGetValue(key, out cachedTile))
                {
                    return false;
                }

                Rectangle localRect = new Rectangle(
                    normalized.X - tileRect.X,
                    normalized.Y - tileRect.Y,
                    normalized.Width,
                    normalized.Height);
                region = cachedTile.Clone(localRect, PixelFormat.Format32bppArgb);
                TouchKey(key);
                return true;
            }
        }

        public PreviewBitmap GetBestPreview(float zoom)
        {
            lock (_sync)
            {
                ThrowIfDisposed();
                PreviewLevel selected = null;
                for (var i = 0; i < _previewLevels.Count; i++)
                {
                    if (_previewLevels[i].Bitmap != null && _previewLevels[i].Scale >= zoom)
                    {
                        selected = _previewLevels[i];
                        break;
                    }
                }

                if (selected == null)
                {
                    for (var i = _previewLevels.Count - 1; i >= 0; i--)
                    {
                        if (_previewLevels[i].Bitmap != null)
                        {
                            selected = _previewLevels[i];
                            break;
                        }
                    }
                }

                if (selected == null)
                {
                    // This method is called by the UI paint path.  A missing
                    // preview must be built by QueuePreviewBuilds, never by
                    // synchronously decoding all source tiles here.
                    PreviewLevel fallback = _previewLevels[_previewLevels.Count - 1];
                    return new PreviewBitmap(null, fallback.Scale, false);
                }

                return new PreviewBitmap(selected.Bitmap, selected.Scale, false);
            }
        }

        public void QueuePreviewBuilds(Action onReady)
        {
            lock (_sync)
            {
                if (_disposed || _previewBuildQueued)
                {
                    return;
                }

                _previewBuildQueued = true;
                _referenceCount++;
            }

            Task.Run(
                () =>
                {
                    try
                    {
                        for (var i = _previewLevels.Count - 1; i >= 0; i--)
                        {
                            PreviewLevel level;
                            lock (_sync)
                            {
                                if (_disposed)
                                {
                                    return;
                                }

                                level = _previewLevels[i];
                                if (level.Bitmap != null)
                                {
                                    continue;
                                }
                            }

                            Bitmap bitmap = null;
                            try
                            {
                                bitmap = _backingSource == null
                                    ? CreateScaledBitmap(level.DecodeWidth, level.DecodeHeight)
                                    : CreateScaledBitmapFromAvailablePreview(level);
                                lock (_sync)
                                {
                                    if (_disposed)
                                    {
                                        return;
                                    }

                                    if (level.Bitmap == null)
                                    {
                                        level.Bitmap = bitmap;
                                        bitmap = null;
                                    }
                                }

                                if (onReady != null)
                                {
                                    onReady();
                                }
                            }
                            finally
                            {
                                if (bitmap != null)
                                {
                                    bitmap.Dispose();
                                }
                            }
                        }
                    }
                    finally
                    {
                        lock (_sync)
                        {
                            _previewBuildQueued = false;
                        }

                        ReleaseReference();
                    }
                });
        }

        public bool TryGetTile(Rectangle sourceRect, out Bitmap tile)
        {
            var normalized = NormalizeRect(sourceRect);
            var key = CreateTileKey(normalized);

            lock (_sync)
            {
                ThrowIfDisposed();
                Bitmap cached;
                if (_tileCache.TryGetValue(key, out cached))
                {
                    TouchKey(key);
                    // Cache ownership stays inside LargeImageSource. Returning
                    // the cached Bitmap directly lets a paint operation race
                    // with preview generation or cache eviction in GDI+.
                    tile = (Bitmap)cached.Clone();
                    return true;
                }
            }

            tile = null;
            return false;
        }

        // Panning repaints can happen many times per second. Drawing the
        // immutable cached tile while holding the cache lock avoids cloning a
        // 1024x1024 bitmap for every frame. The callback must only draw/read
        // the supplied bitmap and must not call back into this source.
        public bool TryDrawCachedTile(Rectangle sourceRect, Action<Bitmap> draw)
        {
            if (draw == null)
            {
                throw new ArgumentNullException("draw");
            }

            var normalized = NormalizeRect(sourceRect);
            var key = CreateTileKey(normalized);
            lock (_sync)
            {
                ThrowIfDisposed();
                Bitmap cached;
                if (!_tileCache.TryGetValue(key, out cached))
                {
                    return false;
                }

                TouchKey(key);
                draw(cached);
                return true;
            }
        }

        public void QueueTile(Rectangle sourceRect, Action onReady)
        {
            var normalized = NormalizeRect(sourceRect);
            var key = CreateTileKey(normalized);

            lock (_sync)
            {
                if (_disposed || _tileCache.ContainsKey(key) || _pendingTiles.Contains(key))
                {
                    return;
                }

                _pendingTiles.Add(key);
                _referenceCount++;
            }

            Task.Run(
                () =>
                {
                    Bitmap tile = null;
                    try
                    {
                        tile = CreateTileBitmap(normalized);
                        lock (_sync)
                        {
                            if (_disposed)
                            {
                                return;
                            }

                            AddTileToCacheUnsafe(key, tile);
                            tile = null;
                        }

                        if (onReady != null)
                        {
                            onReady();
                        }
                    }
                    catch (ObjectDisposedException)
                    {
                        // A superseded viewer may finish releasing while its
                        // queued paint request is being cancelled.
                    }
                    finally
                    {
                        if (tile != null)
                        {
                            tile.Dispose();
                        }

                        lock (_sync)
                        {
                            _pendingTiles.Remove(key);
                        }

                        ReleaseReference();
                    }
                });
        }

        public void PrefetchNeighborhood(Rectangle centerRect, Action onReady)
        {
            var center = GetVisibleTileBounds(centerRect);
            for (var offsetY = -1; offsetY <= 1; offsetY++)
            {
                for (var offsetX = -1; offsetX <= 1; offsetX++)
                {
                    if (offsetX == 0 && offsetY == 0)
                    {
                        continue;
                    }

                    var neighbor = new Rectangle(
                        center.X + (offsetX * TileSourceSize),
                        center.Y + (offsetY * TileSourceSize),
                        TileSourceSize,
                        TileSourceSize);

                    if (neighbor.Right <= 0 || neighbor.Bottom <= 0 || neighbor.X >= Width || neighbor.Y >= Height)
                    {
                        continue;
                    }

                    QueueTile(neighbor, onReady);
                }
            }
        }

        // Prepare only the outer ring around the current viewport. Visible
        // tiles are requested by the normal paint path first, so this remains
        // a low-priority look-ahead rather than a second full viewport load.
        public void PrefetchViewportRing(Rectangle visibleSourceRect, int marginTiles, Action onReady)
        {
            if (marginTiles < 1)
            {
                return;
            }

            Rectangle normalized = NormalizeRect(visibleSourceRect);
            int visibleFirstTileX = normalized.Left / TileSourceSize;
            int visibleFirstTileY = normalized.Top / TileSourceSize;
            int visibleLastTileX = (normalized.Right - 1) / TileSourceSize;
            int visibleLastTileY = (normalized.Bottom - 1) / TileSourceSize;
            int firstTileX = Math.Max(0, visibleFirstTileX - marginTiles);
            int firstTileY = Math.Max(0, visibleFirstTileY - marginTiles);
            int lastTileX = Math.Min((Width - 1) / TileSourceSize, visibleLastTileX + marginTiles);
            int lastTileY = Math.Min((Height - 1) / TileSourceSize, visibleLastTileY + marginTiles);

            int queued = 0;
            for (int tileY = firstTileY; tileY <= lastTileY; tileY++)
            {
                for (int tileX = firstTileX; tileX <= lastTileX; tileX++)
                {
                    if (tileX >= visibleFirstTileX && tileX <= visibleLastTileX &&
                        tileY >= visibleFirstTileY && tileY <= visibleLastTileY)
                    {
                        continue;
                    }

                    if (queued >= MaxViewportPrefetchTileCount)
                    {
                        return;
                    }

                    Rectangle tileRect = new Rectangle(
                        tileX * TileSourceSize,
                        tileY * TileSourceSize,
                        Math.Min(TileSourceSize, Width - (tileX * TileSourceSize)),
                        Math.Min(TileSourceSize, Height - (tileY * TileSourceSize)));
                    QueueTile(tileRect, onReady);
                    queued++;
                }
            }
        }

        public void Dispose()
        {
            LargeImageSource backingSource;
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                foreach (var level in _previewLevels)
                {
                    if (level.Bitmap != null)
                    {
                        level.Bitmap.Dispose();
                        level.Bitmap = null;
                    }
                }

                foreach (var pair in _tileCache)
                {
                    pair.Value.Dispose();
                }

                _tileCache.Clear();
                _tileOrder.Clear();
                _pendingTiles.Clear();
                if (_memoryGray != null)
                {
                    _memoryGray.Dispose();
                    _memoryGray = null;
                }
                if (_memoryBufferHandle.IsAllocated)
                {
                    _memoryBufferHandle.Free();
                }

                if (_stream != null)
                {
                    _stream.Dispose();
                    if (_inspectionFile != null) _inspectionFile.Release();
                }

                backingSource = _backingSource;
                _backingSource = null;
                _tileBitmapFactory = null;
            }

            if (backingSource != null)
            {
                backingSource.ReleaseReference();
            }
        }

        public Bitmap CreateSnapshotBitmap()
        {
            lock (_sync)
            {
                ThrowIfDisposed();
                return GetBestPreview(0f).Bitmap;
            }
        }

        public int GetGrayAt(int x, int y)
        {
            lock (_sync)
            {
                ThrowIfDisposed();
                if (x < 0 || y < 0 || x >= Width || y >= Height)
                {
                    return 0;
                }

                var tileX = (x / TileSourceSize) * TileSourceSize;
                var tileY = (y / TileSourceSize) * TileSourceSize;
                var tileRect = new Rectangle(tileX, tileY, Math.Min(TileSourceSize, Width - tileX), Math.Min(TileSourceSize, Height - tileY));
                var key = CreateTileKey(tileRect);
                Bitmap tile;
                if (!_tileCache.TryGetValue(key, out tile))
                {
                    tile = CreateTileBitmap(tileRect);
                    AddTileToCacheUnsafe(key, tile);
                }
                else
                {
                    TouchKey(key);
                }

                var localX = x - tileRect.X;
                var localY = y - tileRect.Y;
                return ReadGrayFromBitmap(tile, localX, localY);
            }
        }

        public void GetGrayValues(Point[] points, int[] destination)
        {
            if (points == null || destination == null)
            {
                return;
            }

            GetGrayValues(points, destination, Math.Min(points.Length, destination.Length));
        }

        public void GetGrayValues(Point[] points, int[] destination, int requestedCount)
        {
            if (points == null || destination == null)
            {
                return;
            }

            lock (_sync)
            {
                ThrowIfDisposed();
                var count = Math.Min(
                    Math.Max(0, requestedCount),
                    Math.Min(points.Length, destination.Length));
                var groups = new Dictionary<string, TileSampleGroup>(StringComparer.Ordinal);
                for (var i = 0; i < count; i++)
                {
                    var point = points[i];
                    if (point.X < 0 || point.Y < 0 || point.X >= Width || point.Y >= Height)
                    {
                        destination[i] = 0;
                        continue;
                    }

                    var tileX = (point.X / TileSourceSize) * TileSourceSize;
                    var tileY = (point.Y / TileSourceSize) * TileSourceSize;
                    var tileRect = new Rectangle(tileX, tileY, Math.Min(TileSourceSize, Width - tileX), Math.Min(TileSourceSize, Height - tileY));
                    var key = CreateTileKey(tileRect);
                    TileSampleGroup group;
                    if (!groups.TryGetValue(key, out group))
                    {
                        group = new TileSampleGroup(tileRect);
                        groups.Add(key, group);
                    }

                    group.SampleIndexes.Add(i);
                }

                foreach (var pair in groups)
                {
                    Bitmap tile;
                    if (!_tileCache.TryGetValue(pair.Key, out tile))
                    {
                        tile = CreateTileBitmap(pair.Value.TileRect);
                        AddTileToCacheUnsafe(pair.Key, tile);
                    }
                    else
                    {
                        TouchKey(pair.Key);
                    }

                    ReadGrayValuesFromBitmap(tile, pair.Value.TileRect, points, pair.Value.SampleIndexes, destination);
                }
            }
        }

        private void InitializePreviewLevels()
        {
            AddPreviewLevel(512);
            AddPreviewLevel(1024);
            AddPreviewLevel(2048);
            AddPreviewLevel(3072);
            _previewLevels.Sort((a, b) => b.Scale.CompareTo(a.Scale));
        }

        private void CreateFastPreview()
        {
            if (_previewLevels.Count == 0)
            {
                return;
            }

            var fastestLevel = _previewLevels[_previewLevels.Count - 1];
            if (_memoryGray != null)
            {
                int previewWidth = Math.Max(1, Math.Min(MaxPreviewDimension, fastestLevel.DecodeWidth));
                int previewHeight = Math.Max(1, Math.Min(MaxPreviewDimension, fastestLevel.DecodeHeight));
                using (var preview = new Cv.Mat())
                {
                    Cv.Cv2.Resize(
                        _memoryGray,
                        preview,
                        new Cv.Size(previewWidth, previewHeight),
                        0,
                        0,
                        // This bitmap is display-only. Linear sampling avoids
                        // the full-image area integration cost while the
                        // native Mat and all full-resolution processing remain
                        // unchanged.
                        Cv.InterpolationFlags.Linear);
                    fastestLevel.Bitmap = ConvertOpenCvGrayToBitmap(preview);
                }
                return;
            }

            fastestLevel.Bitmap = CreateScaledBitmap(fastestLevel.DecodeWidth, fastestLevel.DecodeHeight);
        }

        private void AddPreviewLevel(int maxDimension)
        {
            var scale = Math.Min((double)maxDimension / Width, (double)maxDimension / Height);
            scale = Math.Min(scale, 1d);
            if (scale <= 0d)
            {
                scale = 1d;
            }

            var decodeWidth = Math.Max(1, (int)Math.Round(Width * scale));
            var decodeHeight = Math.Max(1, (int)Math.Round(Height * scale));
            _previewLevels.Add(new PreviewLevel((float)scale, decodeWidth, decodeHeight));
        }

        private Rectangle NormalizeRect(Rectangle sourceRect)
        {
            var x = Math.Max(0, Math.Min(sourceRect.X, Width - 1));
            var y = Math.Max(0, Math.Min(sourceRect.Y, Height - 1));
            var width = Math.Max(1, Math.Min(sourceRect.Width, Width - x));
            var height = Math.Max(1, Math.Min(sourceRect.Height, Height - y));
            return new Rectangle(x, y, width, height);
        }

        private void TouchKey(string key)
        {
            var node = _tileOrder.Find(key);
            if (node == null)
            {
                return;
            }

            _tileOrder.Remove(node);
            _tileOrder.AddFirst(node);
        }

        private void TrimCache()
        {
            while (_tileOrder.Count > MaxDisplayTileCacheCount)
            {
                var last = _tileOrder.Last;
                if (last == null)
                {
                    break;
                }

                Bitmap bitmap;
                if (_tileCache.TryGetValue(last.Value, out bitmap))
                {
                    bitmap.Dispose();
                    _tileCache.Remove(last.Value);
                }

                _tileOrder.RemoveLast();
            }
        }

        private void AddTileToCacheUnsafe(string key, Bitmap tile)
        {
            Bitmap existing;
            if (_tileCache.TryGetValue(key, out existing))
            {
                TouchKey(key);
                if (!ReferenceEquals(existing, tile))
                {
                    tile.Dispose();
                }

                return;
            }

            _tileCache[key] = tile;
            _tileOrder.AddFirst(key);
            TrimCache();
        }

        private Bitmap CreateTileBitmap(Rectangle sourceRect)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("LargeImageSource");
            }

            if (sourceRect.Width > TileSourceSize || sourceRect.Height > TileSourceSize)
            {
                throw new ArgumentOutOfRangeException("sourceRect", "單次 WIC 轉換只能處理一個原圖 tile。");
            }

            if (_tileBitmapFactory != null)
            {
                Bitmap tile = _tileBitmapFactory(sourceRect);
                if (tile == null || tile.Width != sourceRect.Width || tile.Height != sourceRect.Height)
                {
                    if (tile != null)
                    {
                        tile.Dispose();
                    }
                    throw new InvalidOperationException("虛擬影像產生的 tile 尺寸不正確。");
                }
                return tile;
            }

            if (_memoryGray != null)
            {
                return CreateMemoryTileBitmap(sourceRect);
            }

            if (_frame == null)
            {
                throw new ObjectDisposedException("LargeImageSource");
            }

            var cropped = new SWMI.CroppedBitmap();
            cropped.BeginInit();
            cropped.Source = _frame;
            cropped.SourceRect = new SW.Int32Rect(sourceRect.X, sourceRect.Y, sourceRect.Width, sourceRect.Height);
            cropped.EndInit();
            return ConvertToBitmap(cropped);
        }

        private Bitmap CreateMemoryTileBitmap(Rectangle sourceRect)
        {
            using (Cv.Mat view = new Cv.Mat(_memoryGray, new Cv.Rect(
                sourceRect.X,
                sourceRect.Y,
                sourceRect.Width,
                sourceRect.Height)))
            {
                var result = new Bitmap(sourceRect.Width, sourceRect.Height, PixelFormat.Format24bppRgb);
                BitmapData data = result.LockBits(
                    new Rectangle(0, 0, result.Width, result.Height),
                    ImageLockMode.WriteOnly,
                    result.PixelFormat);
                try
                {
                    byte[] sourceRow = new byte[sourceRect.Width];
                    byte[] destinationRow = new byte[sourceRect.Width * 3];
                    long sourceStride = view.Step();
                    for (int y = 0; y < sourceRect.Height; y++)
                    {
                        Marshal.Copy(view.Data + checked((int)(y * sourceStride)), sourceRow, 0, sourceRow.Length);
                        for (int x = 0; x < sourceRow.Length; x++)
                        {
                            int destinationOffset = x * 3;
                            destinationRow[destinationOffset] = sourceRow[x];
                            destinationRow[destinationOffset + 1] = sourceRow[x];
                            destinationRow[destinationOffset + 2] = sourceRow[x];
                        }

                        IntPtr destination = data.Stride >= 0
                            ? data.Scan0 + (y * data.Stride)
                            : data.Scan0 + ((sourceRect.Height - 1 - y) * Math.Abs(data.Stride));
                        Marshal.Copy(destinationRow, 0, destination, destinationRow.Length);
                    }
                }
                finally
                {
                    result.UnlockBits(data);
                }

                return result;
            }
        }

        private Bitmap CreateScaledBitmap(int decodeWidth, int decodeHeight)
        {
            decodeWidth = Math.Max(1, Math.Min(65535, decodeWidth));
            decodeHeight = Math.Max(1, Math.Min(65535, decodeHeight));
            double scale = Math.Min((double)decodeWidth / Width, (double)decodeHeight / Height);
            scale = Math.Max(double.Epsilon, Math.Min(1d, scale));
            // Build previews from the cached source tiles for every image size.
            // This keeps preview creation away from the GDI+ conversion path,
            // which is not reliable for very large WIC frames.
            return CreateScaledBitmapFromTiles(scale, decodeWidth, decodeHeight);
        }

        private Bitmap CreateScaledBitmapFromAvailablePreview(PreviewLevel targetLevel)
        {
            Bitmap sourcePreview = null;
            lock (_sync)
            {
                ThrowIfDisposed();
                PreviewLevel closest = null;
                float scaleDifference = float.MaxValue;
                foreach (PreviewLevel level in _previewLevels)
                {
                    if (level.Bitmap == null)
                    {
                        continue;
                    }

                    float difference = Math.Abs(level.Scale - targetLevel.Scale);
                    if (difference < scaleDifference)
                    {
                        closest = level;
                        scaleDifference = difference;
                    }
                }

                if (closest == null)
                {
                    throw new InvalidOperationException("虛擬影像缺少全覽預覽來源。");
                }

                sourcePreview = (Bitmap)closest.Bitmap.Clone();
            }

            try
            {
                var result = new Bitmap(
                    targetLevel.DecodeWidth,
                    targetLevel.DecodeHeight,
                    PixelFormat.Format32bppArgb);
                using (Graphics graphics = Graphics.FromImage(result))
                {
                    graphics.Clear(Color.Black);
                    graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    graphics.DrawImage(
                        sourcePreview,
                        new Rectangle(0, 0, result.Width, result.Height),
                        new Rectangle(0, 0, sourcePreview.Width, sourcePreview.Height),
                        GraphicsUnit.Pixel);
                }
                return result;
            }
            finally
            {
                sourcePreview.Dispose();
            }
        }

        private Bitmap CreateScaledBitmapFromTiles(double scale, int decodeWidth, int decodeHeight)
        {
            int outputWidth = Math.Max(1, Math.Min(MaxPreviewDimension, (int)Math.Round(Width * scale)));
            int outputHeight = Math.Max(1, Math.Min(MaxPreviewDimension, (int)Math.Round(Height * scale)));
            var result = new Bitmap(outputWidth, outputHeight, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(result))
            {
                graphics.Clear(Color.Black);
                for (int y = 0; y < Height; y += TileSourceSize)
                {
                    for (int x = 0; x < Width; x += TileSourceSize)
                    {
                        Rectangle tileRect = new Rectangle(
                            x,
                            y,
                            Math.Min(TileSourceSize, Width - x),
                            Math.Min(TileSourceSize, Height - y));
                        string key = CreateTileKey(tileRect);
                        Rectangle destination = Rectangle.FromLTRB(
                            Math.Max(0, (int)Math.Floor(tileRect.Left * scale)),
                            Math.Max(0, (int)Math.Floor(tileRect.Top * scale)),
                            Math.Min(outputWidth, Math.Max(1, (int)Math.Ceiling(tileRect.Right * scale))),
                            Math.Min(outputHeight, Math.Max(1, (int)Math.Ceiling(tileRect.Bottom * scale))));
                        Bitmap tileSnapshot = null;
                        lock (_sync)
                        {
                            Bitmap tile;
                            if (!_tileCache.TryGetValue(key, out tile))
                            {
                                tile = CreateTileBitmap(tileRect);
                                AddTileToCacheUnsafe(key, tile);
                                tile = _tileCache[key];
                            }
                            else
                            {
                                TouchKey(key);
                            }
                            tileSnapshot = (Bitmap)tile.Clone();
                        }

                        try
                        {
                            using (var attributes = new ImageAttributes())
                            {
                                attributes.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
                                graphics.DrawImage(
                                    tileSnapshot,
                                    destination,
                                    0,
                                    0,
                                    tileSnapshot.Width,
                                    tileSnapshot.Height,
                                    GraphicsUnit.Pixel,
                                    attributes);
                            }
                        }
                        finally
                        {
                            if (tileSnapshot != null)
                            {
                                tileSnapshot.Dispose();
                            }
                        }
                    }
                }
            }

            return result;
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("LargeImageSource");
            }
        }

        private static string CreateTileKey(Rectangle rect)
        {
            return rect.X + ":" + rect.Y + ":" + rect.Width + ":" + rect.Height;
        }

        private static Bitmap ConvertToBitmap(SWMI.BitmapSource source)
        {
            // Gray sources remain one channel; color sources are explicitly
            // converted to Gray8 here before either display or OpenCV sees them.
            var formatted = new SWMI.FormatConvertedBitmap(source, SWM.PixelFormats.Gray8, null, 0);
            if (formatted.PixelWidth <= 0 || formatted.PixelHeight <= 0 ||
                formatted.PixelWidth > 65535 || formatted.PixelHeight > 65535)
            {
                throw new ArgumentException("WIC 預覽影像尺寸無效。", "source");
            }

            if (formatted.PixelWidth > TileSourceSize || formatted.PixelHeight > TileSourceSize)
            {
                throw new InvalidOperationException(
                    "WIC 未依要求回傳單一 tile，已拒絕建立超大型 Bitmap：" +
                    formatted.PixelWidth + "x" + formatted.PixelHeight);
            }

            var bitmap = new Bitmap(formatted.PixelWidth, formatted.PixelHeight, PixelFormat.Format8bppIndexed);
            ColorPalette palette = bitmap.Palette;
            for (int index = 0; index < palette.Entries.Length; index++)
            {
                palette.Entries[index] = Color.FromArgb(index, index, index);
            }

            bitmap.Palette = palette;
            var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.WriteOnly, bitmap.PixelFormat);
            try
            {
                formatted.CopyPixels(
                    new SW.Int32Rect(0, 0, formatted.PixelWidth, formatted.PixelHeight),
                    data.Scan0,
                    Math.Abs(data.Stride) * data.Height,
                    data.Stride);
            }
            finally
            {
                bitmap.UnlockBits(data);
            }

            return bitmap;
        }

        private static Bitmap ConvertOpenCvGrayToBitmap(Cv.Mat source)
        {
            if (source == null || source.Empty() || source.Type() != Cv.MatType.CV_8UC1)
            {
                throw new ArgumentException("OpenCV 預覽必須是有效的 8-bit 灰階影像。", "source");
            }

            var bitmap = new Bitmap(source.Width, source.Height, PixelFormat.Format8bppIndexed);
            ColorPalette palette = bitmap.Palette;
            for (int index = 0; index < palette.Entries.Length; index++)
            {
                palette.Entries[index] = Color.FromArgb(index, index, index);
            }
            bitmap.Palette = palette;

            BitmapData data = bitmap.LockBits(
                new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                ImageLockMode.WriteOnly,
                bitmap.PixelFormat);
            try
            {
                byte[] row = new byte[source.Width];
                long sourceStep = source.Step();
                for (int y = 0; y < source.Height; y++)
                {
                    Marshal.Copy(
                        source.Data + checked((int)(y * sourceStep)),
                        row,
                        0,
                        row.Length);
                    IntPtr destination = data.Stride >= 0
                        ? data.Scan0 + (y * data.Stride)
                        : data.Scan0 + ((source.Height - 1 - y) * Math.Abs(data.Stride));
                    Marshal.Copy(row, 0, destination, row.Length);
                }
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
            finally
            {
                bitmap.UnlockBits(data);
            }

            return bitmap;
        }

        private static bool IsGrayscalePixelFormat(SWM.PixelFormat format)
        {
            return format == SWM.PixelFormats.BlackWhite ||
                format == SWM.PixelFormats.Gray2 ||
                format == SWM.PixelFormats.Gray4 ||
                format == SWM.PixelFormats.Gray8 ||
                format == SWM.PixelFormats.Gray16 ||
                format == SWM.PixelFormats.Gray32Float;
        }

        private static int ReadGrayFromBitmap(Bitmap bitmap, int x, int y)
        {
            if (bitmap == null)
            {
                return 0;
            }

            x = Math.Max(0, Math.Min(bitmap.Width - 1, x));
            y = Math.Max(0, Math.Min(bitmap.Height - 1, y));

            if (bitmap.PixelFormat == PixelFormat.Format8bppIndexed)
            {
                var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, bitmap.PixelFormat);
                try
                {
                    var value = Marshal.ReadByte(data.Scan0, y * data.Stride + x);
                    return value;
                }
                finally
                {
                    bitmap.UnlockBits(data);
                }
            }

            var pixel = bitmap.GetPixel(x, y);
            return (pixel.R + pixel.G + pixel.B) / 3;
        }

        private static void ReadGrayValuesFromBitmap(Bitmap bitmap, Rectangle tileRect, Point[] points, List<int> sampleIndexes, int[] destination)
        {
            if (bitmap == null || sampleIndexes == null)
            {
                return;
            }

            var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, bitmap.PixelFormat);
            try
            {
                var bitsPerPixel = Image.GetPixelFormatSize(bitmap.PixelFormat);
                var bytesPerPixel = Math.Max(1, bitsPerPixel / 8);
                foreach (var sampleIndex in sampleIndexes)
                {
                    var point = points[sampleIndex];
                    var localX = Math.Max(0, Math.Min(bitmap.Width - 1, point.X - tileRect.X));
                    var localY = Math.Max(0, Math.Min(bitmap.Height - 1, point.Y - tileRect.Y));
                    var row = data.Scan0 + (localY * data.Stride);
                    var offset = localX * bytesPerPixel;
                    if (bitmap.PixelFormat == PixelFormat.Format8bppIndexed)
                    {
                        destination[sampleIndex] = Marshal.ReadByte(row, offset);
                        continue;
                    }

                    if (bytesPerPixel >= 3)
                    {
                        var b = Marshal.ReadByte(row, offset);
                        var g = Marshal.ReadByte(row, offset + 1);
                        var r = Marshal.ReadByte(row, offset + 2);
                        destination[sampleIndex] = (r + g + b) / 3;
                        continue;
                    }

                    destination[sampleIndex] = Marshal.ReadByte(row, offset);
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }

        private sealed class TileSampleGroup
        {
            public TileSampleGroup(Rectangle tileRect)
            {
                TileRect = tileRect;
                SampleIndexes = new List<int>();
            }

            public Rectangle TileRect { get; private set; }

            public List<int> SampleIndexes { get; private set; }
        }

        public sealed class PreviewBitmap : IDisposable
        {
            private readonly bool _ownsBitmap;

            public PreviewBitmap(Bitmap bitmap, float scale, bool ownsBitmap)
            {
                Bitmap = bitmap;
                Scale = scale;
                _ownsBitmap = ownsBitmap;
            }

            public Bitmap Bitmap { get; private set; }

            public float Scale { get; private set; }

            public void Dispose()
            {
                if (_ownsBitmap && Bitmap != null)
                {
                    Bitmap.Dispose();
                }

                Bitmap = null;
            }
        }

        private sealed class PreviewLevel
        {
            public PreviewLevel(float scale, int decodeWidth, int decodeHeight)
            {
                Scale = scale;
                DecodeWidth = decodeWidth;
                DecodeHeight = decodeHeight;
            }

            public float Scale { get; private set; }

            public int DecodeWidth { get; private set; }

            public int DecodeHeight { get; private set; }

            public Bitmap Bitmap { get; set; }
        }
    }
}
