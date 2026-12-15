using System;
using System.Drawing;
using IntegratedImageProcessingApp.Controls;
using Cv = OpenCvSharp;

namespace IntegratedImageProcessingApp.Services
{
    internal sealed class LargeRoiGrayscaleCache
    {
        private readonly object syncRoot = new object();
        private LargeImageSource roiGraySource;
        private Rectangle roiGrayBounds;
        private byte[,] roiGray;
        private LargeImageSource fullGraySource;
        private Cv.Mat fullGray;

        internal byte[,] GetOrCreateRoiGray(
            LargeImageSource source,
            Rectangle roi,
            Func<LargeImageSource, Rectangle, byte[,]> create)
        {
            if (source == null)
            {
                throw new ArgumentNullException("source");
            }

            if (create == null)
            {
                throw new ArgumentNullException("create");
            }

            lock (syncRoot)
            {
                if (ReferenceEquals(roiGraySource, source) &&
                    roiGrayBounds.Equals(roi) &&
                    roiGray != null)
                {
                    return roiGray;
                }
            }

            byte[,] created = create(source, roi);
            lock (syncRoot)
            {
                roiGraySource = source;
                roiGrayBounds = roi;
                roiGray = created;
                return roiGray;
            }
        }

        internal Cv.Mat GetOrCreateOpenCvRoiView(
            LargeImageSource source,
            Rectangle roi,
            Func<Cv.Mat> createFullGray,
            Func<Cv.Mat, Rectangle, Cv.Mat> createRoiView)
        {
            if (source == null)
            {
                throw new ArgumentNullException("source");
            }

            if (createFullGray == null)
            {
                throw new ArgumentNullException("createFullGray");
            }

            if (createRoiView == null)
            {
                throw new ArgumentNullException("createRoiView");
            }

            lock (syncRoot)
            {
                if (ReferenceEquals(fullGraySource, source) && IsUsable(fullGray))
                {
                    return createRoiView(fullGray, roi);
                }
            }

            Cv.Mat created = null;
            try
            {
                created = createFullGray();
                if (!IsUsable(created))
                {
                    throw new InvalidOperationException("無法建立完整灰階影像快取。");
                }

                lock (syncRoot)
                {
                    if (ReferenceEquals(fullGraySource, source) && IsUsable(fullGray))
                    {
                        created.Dispose();
                        created = null;
                        return createRoiView(fullGray, roi);
                    }

                    if (fullGray != null)
                    {
                        fullGray.Dispose();
                    }

                    fullGray = created;
                    fullGraySource = source;
                    created = null;
                    return createRoiView(fullGray, roi);
                }
            }
            finally
            {
                if (created != null)
                {
                    created.Dispose();
                }
            }
        }

        internal Cv.Mat TakeFullGray(LargeImageSource source)
        {
            lock (syncRoot)
            {
                if (source == null || !ReferenceEquals(source, fullGraySource)) return null;
                Cv.Mat retained = fullGray;
                fullGray = null;
                fullGraySource = null;
                return retained;
            }
        }

        internal void Clear()
        {
            lock (syncRoot)
            {
                if (fullGray != null)
                {
                    fullGray.Dispose();
                    fullGray = null;
                }

                fullGraySource = null;
                roiGraySource = null;
                roiGrayBounds = Rectangle.Empty;
                roiGray = null;
            }
        }

        internal void InstallPreparedFullGray(LargeImageSource source, ref Cv.Mat prepared)
        {
            if (source == null || !IsUsable(prepared) || prepared.Type() != Cv.MatType.CV_8UC1 ||
                prepared.Width != source.Width || prepared.Height != source.Height)
                throw new ArgumentException("準備的灰階影像與來源尺寸不符。");
            lock (syncRoot)
            {
                if (fullGray != null) fullGray.Dispose();
                fullGray = prepared;
                prepared = null;
                fullGraySource = source;
                roiGraySource = null;
                roiGray = null;
                roiGrayBounds = Rectangle.Empty;
            }
        }

        private static bool IsUsable(Cv.Mat mat)
        {
            return mat != null && !mat.Empty();
        }
    }
}
