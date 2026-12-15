using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using IntegratedImageProcessingApp.Controls;
using IntegratedImageProcessingApp.Services;
using Cv = OpenCvSharp;

namespace IntegratedImageProcessingApp.Forms
{
    public partial class MainForm
    {
        private readonly object visionAutoLock = new object();
        private VisionAutoSession visionAutoSession;
        private Dictionary<int, VisionPart> visionAutoRunResults;
        private VisionTrial visionTrial;
        private int visionAutoSdkDirectoryGeneration;

        private sealed class VisionTrial
        {
            public ObjectDetectionParameterSettings Parameter;
            public string RecipePath, RecipeHash, RegionId, DefinitionId;
            public RectangleF? Region;
            public int ImageGeneration, ObjectGeneration, SdkDirectoryGeneration;
            public Dictionary<int, VisionPart> Results;

            internal static RectangleF? GetRegion(ObjectDetectionParameterSettings parameter)
            {
                var roi = parameter.DefectInspectionRegions?.FirstOrDefault(r => r != null &&
                    r.Id == parameter.VisionAutoRegionId && r.ObjectDefinitionId == parameter.ObjectDefinitionId);
                return roi == null ? (RectangleF?)null : RectangleF.FromLTRB((float)roi.Left,
                    (float)roi.Top, (float)roi.Right, (float)roi.Bottom);
            }
        }

        private Dictionary<int, VisionPart> GetCurrentVisionTrial(ObjectDetectionParameterSettings parameter)
        {
            var trial = visionTrial;
            return trial != null && ReferenceEquals(trial.Parameter, parameter) &&
                trial.SdkDirectoryGeneration == visionAutoSdkDirectoryGeneration &&
                trial.ImageGeneration == imageContentGeneration && trial.ObjectGeneration == objectDefinitionResultGeneration &&
                trial.RecipePath == parameter.VisionAutoRecipePath && trial.RecipeHash == parameter.VisionAutoRecipeHash &&
                trial.RegionId == parameter.VisionAutoRegionId && trial.DefinitionId == parameter.ObjectDefinitionId &&
                trial.Region == VisionTrial.GetRegion(parameter) ? trial.Results : null;
        }

        private Dictionary<int, VisionPart> GetVisionPartsForIntegration(ObjectDetectionParameterSettings parameter)
        {
            if (isObjectDetectionResultReviewRunning)
                return inspectionExecutionSettings.Value?.ParameterId == parameter.Id ? visionAutoRunResults : null;
            return GetCurrentVisionTrial(parameter);
        }

        private static string GetVisionDefectSourceLabel(string type)
        {
            return string.IsNullOrWhiteSpace(type) ? "外部 Recipe" : "外部 Recipe (" + type + ")";
        }

        private TabPage BuildVisionAutoTab(ObjectDetectionParameterSettings parameter)
        {
            var page = new TabPage("外部 Recipe") { Name = "visionAutoTab" };
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(6), ColumnCount = 1, RowCount = 7 };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in new[] { 30, 30, 22, 30, 30, 30 })
                panel.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var browse = new Button { Text = "讀取 VisionAuto Recipe…", Dock = DockStyle.Fill };
            var path = new TextBox { ReadOnly = true, Dock = DockStyle.Fill, Text = parameter.VisionAutoRecipePath };
            var selector = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
            var enable = new CheckBox { Text = "納入自動檢測與逐片判定", Dock = DockStyle.Fill, Checked = parameter.VisionAutoEnabled };
            var run = new Button { Text = "執行 ROI 試檢", Dock = DockStyle.Fill };
            var info = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Dock = DockStyle.Fill, Text = "請讀取外部 Recipe，並選擇已設定的缺陷 ROI。" };
            panel.Controls.Add(browse,0,0); panel.Controls.Add(path,0,1);
            panel.Controls.Add(new Label { Text = "逐片送檢的原圖 ROI", AutoSize = true },0,2);
            panel.Controls.Add(selector,0,3); panel.Controls.Add(enable,0,4); panel.Controls.Add(run,0,5);
            panel.Controls.Add(info,0,6); page.Controls.Add(panel);

            bool busy = false;
            Action reset = delegate { visionTrial = null; leftOriginalDisplayControl.InvalidateImageView(); };
            Action refreshChoices = delegate
            {
                selector.Items.Clear();
                foreach (var roi in parameter.DefectInspectionRegions ?? new List<ObjectDetectionInspectionRegionSettings>())
                {
                    if (roi == null || roi.ObjectDefinitionId != parameter.ObjectDefinitionId) continue;
                    var choice = new ObjectDetectionInspectionRegionChoice(roi.Id, roi.DisplayName);
                    selector.Items.Add(choice);
                    if (roi.Id == parameter.VisionAutoRegionId) selector.SelectedItem = choice;
                }
            };
            refreshChoices();
            selector.DropDown += delegate { refreshChoices(); };
            selector.SelectionChangeCommitted += delegate
            {
                var choice = selector.SelectedItem as ObjectDetectionInspectionRegionChoice;
                if (choice == null) return;
                parameter.VisionAutoRegionId = choice.RoiId;
                reset(); info.Text = "已選取 " + choice + "。"; SaveSystemParameters();
            };
            enable.CheckedChanged += delegate { parameter.VisionAutoEnabled = enable.Checked; SaveSystemParameters(); };
            EventHandler<ImageOverlayPaintEventArgs> paint = (sender, e) =>
            {
                var preview = GetCurrentVisionTrial(parameter);
                if (page.Visible && !isObjectDetectionResultReviewMode && preview != null) DrawVisionMarks(e, preview.Values);
            };
            leftOriginalDisplayControl.ImageOverlayPaint += paint;
            page.Disposed += delegate { leftOriginalDisplayControl.ImageOverlayPaint -= paint; };
            Action<bool> setBusy = value =>
            {
                busy = value;
                if (!page.IsDisposed) browse.Enabled = run.Enabled = selector.Enabled = enable.Enabled = !value;
            };
            browse.Click += async delegate
            {
                if (busy || isDetectionRecipeTransitionInProgress || isInspectionShutdownRequested) return;
                using (var dialog = new OpenFileDialog { Title = "讀取 VisionAuto Recipe", Filter = "VisionAuto Recipe (*.json)|*.json" })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    var file = dialog.FileName;
                    int directoryGeneration = visionAutoSdkDirectoryGeneration;
                    setBusy(true);
                    try
                    {
                        using (BeginInspectionWork())
                        {
                            var loaded = await Task.Run(() =>
                            {
                                lock (visionAutoLock)
                                {
                                    var s = LoadVisionAutoSession(file, null, true);
                                    return new { s.RecipeHash, s.Core, s.IsStub };
                                }
                            });
                            if (page.IsDisposed) return;
                            if (directoryGeneration != visionAutoSdkDirectoryGeneration)
                                throw new InvalidOperationException("SDK 資料夾已變更，請重新讀取 Recipe。");
                            parameter.VisionAutoRecipePath = file;
                            parameter.VisionAutoRecipeHash = loaded.RecipeHash;
                            path.Text = file;
                            reset(); SaveSystemParameters();
                            info.Text = (loaded.IsStub ? "模擬模式（STUB）" : "正式核心 " + loaded.Core) + "，Recipe 已載入。";
                        }
                    }
                    catch (Exception error) { if (!page.IsDisposed) info.Text = "讀取 Recipe 失敗：" + error.Message; }
                    finally { setBusy(false); }
                }
            };
            run.Click += async delegate
            {
                if (busy || isDetectionRecipeTransitionInProgress || isInspectionShutdownRequested) return;
                reset(); setBusy(true);
                try
                {
                    using (BeginInspectionWork())
                    using (var slot = leftOriginalDisplayControl.RetainOriginalPixels())
                    {
                        if (slot.Bitmap == null && slot.LargeSource == null) throw new InvalidOperationException("請先載入原圖。");
                        var objects = GetObjectDetectionObjectsForParameter(parameter);
                        if (objects.Count == 0) throw new InvalidOperationException("請先執行物件搜尋，再試檢各片 ROI。");
                        var settings = (ObjectDetectionParameterSettings)CloneObjectDetectionResultReviewModel(parameter);
                        var trial = new VisionTrial { Parameter = parameter, ImageGeneration = imageContentGeneration,
                            SdkDirectoryGeneration = visionAutoSdkDirectoryGeneration,
                            ObjectGeneration = objectDefinitionResultGeneration, Region = VisionTrial.GetRegion(settings),
                            RecipePath = settings.VisionAutoRecipePath, RecipeHash = settings.VisionAutoRecipeHash,
                            RegionId = settings.VisionAutoRegionId, DefinitionId = settings.ObjectDefinitionId };
                        var size = leftOriginalDisplayControl.ImageSize;
                        info.Text = "正在執行 ROI 試檢…";
                        var results = await Task.Run(() => InspectVisionParts(settings, objects, slot.LargeSource,
                            rect => slot.Bitmap.CopyRegion(rect), size, true, CancellationToken.None));
                        if (page.IsDisposed) return;
                        trial.Results = results;
                        visionTrial = trial;
                        if (GetCurrentVisionTrial(parameter) == null)
                            throw new InvalidOperationException("原圖、物件、ROI 或 SDK 資料夾已變更，請重新試檢。");
                        info.Text = string.Join(Environment.NewLine, results.Select(p => "物件 " + p.Key + "：" +
                            p.Value.Description + "，標示 " + p.Value.Marks.Count + " 處"));
                        if (page.Visible) leftImageTabControl.SelectedTab = leftOriginalTabPage;
                        RefreshObjectDetectionDefectIntegrationResults(parameter);
                        RefreshObjectDetectionDefectDisplay();
                        InvalidateObjectDetectionDefectIntegrationDisplay();
                        leftOriginalDisplayControl.InvalidateImageView();
                    }
                }
                catch (Exception error) { if (!page.IsDisposed) info.Text = "試檢未完成：" + error.Message; }
                finally { setBusy(false); }
            };
            return page;
        }

        private sealed class VisionMark
        {
            internal string Type;
            internal PointF[] Corners;
        }

        private sealed class VisionPart
        {
            internal ResultReviewDefectGrade Grade = ResultReviewDefectGrade.Pending;
            internal bool IsStub;
            internal string Description;
            internal readonly List<VisionMark> Marks = new List<VisionMark>();
        }

        private VisionAutoSession LoadVisionAutoSession(string path, string hash, bool reload, CancellationToken token = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("請讀取 VisionAuto Recipe。");
            if (!reload && string.IsNullOrEmpty(hash)) throw new InvalidDataException("請重新讀取 Recipe 以確認檔案版本。");
            string folder = VisionAutoSession.ResolveSdkDirectory(
                inspectionExecutionSettings.Value?.VisionAutoSdkDirectory ?? cameraDeviceSettings?.VisionAutoSdkDirectory);
            if (!reload && visionAutoSession != null && visionAutoSession.RecipeHash == hash &&
                string.Equals(visionAutoSession.SdkDirectory, folder, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(visionAutoSession.RecipePath, path, StringComparison.OrdinalIgnoreCase))
            {
                using (var file = File.OpenRead(path))
                    if (VisionAutoSession.Hash(file) != hash) throw new InvalidDataException("Recipe 已變更，請重新讀取。");
                return visionAutoSession;
            }
            if (visionAutoSession != null && string.Equals(visionAutoSession.SdkDirectory, folder, StringComparison.OrdinalIgnoreCase))
            {
                visionAutoSession.LoadRecipe(path, hash, token);
                return visionAutoSession;
            }
            var next = new VisionAutoSession(path, hash, folder, token);
            if (visionAutoSession != null) visionAutoSession.Dispose();
            visionAutoSession = next;
            return next;
        }

        private static ResultReviewDefectGrade GradeVisionOutcome(VisionAutoOutcome result)
        {
            if (result.ErrorCode == "RecipeProblem") return ResultReviewDefectGrade.Pending;
            if (result.ErrorCode != "None" || result.Grade == "NG") return ResultReviewDefectGrade.Ng;
            if (result.Grade == "OK" && result.Pass) return ResultReviewDefectGrade.A;
            return ResultReviewDefectGrade.Pending;
        }

        // The same affine map is used to sample untouched source pixels and to return SDK box corners.
        private sealed class VisionRegion
        {
            internal readonly int Width, Height;
            internal readonly Rectangle Crop;
            private readonly PointF origin, dx, dy;

            internal VisionRegion(PointF[] corners, Size image)
            {
                origin = corners[0];
                float xx = corners[1].X - origin.X, xy = corners[1].Y - origin.Y;
                float yx = corners[3].X - origin.X, yy = corners[3].Y - origin.Y;
                Width = checked((int)Math.Round(Math.Sqrt(xx * xx + xy * xy)));
                Height = checked((int)Math.Round(Math.Sqrt(yx * yx + yy * yy)));
                if (Width < 1 || Height < 1) throw new InvalidDataException("ROI 沒有有效像素。");
                dx = new PointF(xx / Width, xy / Width);
                dy = new PointF(yx / Height, yy / Height);
                Crop = Rectangle.FromLTRB((int)Math.Floor(corners.Min(p => p.X)), (int)Math.Floor(corners.Min(p => p.Y)),
                    (int)Math.Ceiling(corners.Max(p => p.X)), (int)Math.Ceiling(corners.Max(p => p.Y)));
                if (!new Rectangle(Point.Empty, image).Contains(Crop)) throw new InvalidDataException("ROI 超出原圖。");
            }

            internal PointF At(double x, double y)
            {
                return new PointF((float)(origin.X + x * dx.X + y * dy.X), (float)(origin.Y + x * dx.Y + y * dy.Y));
            }

            internal byte[] ReadPixels(LargeImageSource large, Func<Rectangle, Bitmap> copySmall)
            {
                byte[] crop = new byte[checked(Crop.Width * Crop.Height)];
                using (Bitmap bitmap = large == null ? copySmall(Crop) : large.IsMemoryBacked ? null : large.CreateRegionBitmap(Crop))
                using (Cv.Mat gray = bitmap != null ? CreateOpenCvGrayMat(bitmap) : large.CreateGrayscaleMatView(Crop))
                    for (int y = 0; y < Crop.Height; y++)
                        Marshal.Copy(gray.Ptr(y), crop, y * Crop.Width, Crop.Width);
                if (Width == Crop.Width && Height == Crop.Height && origin == new PointF(Crop.Left,Crop.Top) &&
                    dx == new PointF(1,0) && dy == new PointF(0,1)) return crop;
                var pixels = new byte[checked(Width * Height)];
                for (int y = 0; y < Height; y++)
                    for (int x = 0; x < Width; x++)
                    {
                        var point = At(x + .5, y + .5);
                        int ix = Math.Min(Crop.Width - 1, Math.Max(0, (int)Math.Floor(point.X) - Crop.Left));
                        int iy = Math.Min(Crop.Height - 1, Math.Max(0, (int)Math.Floor(point.Y) - Crop.Top));
                        pixels[y * Width + x] = crop[iy * Crop.Width + ix];
                    }
                return pixels;
            }
        }

        private Dictionary<int, VisionPart> InspectVisionParts(ObjectDetectionParameterSettings parameter,
            IList<ObjectDefinitionDetectedObject> objects, LargeImageSource large, Func<Rectangle, Bitmap> copySmall,
            Size size, bool preview, CancellationToken token)
        {
            var parts = objects.ToDictionary(o => o.Number, o => new VisionPart());
            lock (visionAutoLock)
            {
                VisionAutoSession session;
                ObjectDetectionInspectionRegionSettings roi;
                try
                {
                    roi = parameter.DefectInspectionRegions?.SingleOrDefault(r => r != null &&
                        r.Id == parameter.VisionAutoRegionId && r.ObjectDefinitionId == parameter.ObjectDefinitionId);
                    if (roi == null || !(roi.Left >= 0 && roi.Top >= 0 && roi.Right <= 1 && roi.Bottom <= 1 &&
                        roi.Right > roi.Left && roi.Bottom > roi.Top))
                        throw new InvalidDataException("指定的缺陷 ROI 不存在或無有效面積。");
                    session = LoadVisionAutoSession(parameter.VisionAutoRecipePath, parameter.VisionAutoRecipeHash, false, token);
                    foreach (var part in parts.Values) part.IsStub = session.IsStub;
                    if (!preview && session.IsStub) throw new InvalidOperationException("模擬模式（STUB），正式判定待確認。");
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception error)
                {
                    foreach (var part in parts.Values) part.Description = error.Message;
                    return parts;
                }
                var normalized = RectangleF.FromLTRB((float)roi.Left, (float)roi.Top, (float)roi.Right, (float)roi.Bottom);
                foreach (var obj in objects)
                {
                    token.ThrowIfCancellationRequested();
                    var part = parts[obj.Number];
                    try
                    {
                        var region = new VisionRegion(CreateObjectDetectionDefectRegionImageCorners(obj, normalized), size);
                        var outcome = session.Inspect(region.ReadPixels(large, copySmall), region.Width, region.Height, token);
                        part.Grade = GradeVisionOutcome(outcome);
                        part.Description = (session.IsStub ? "模擬模式 " : "") + "核心 " + outcome.Core + "，" +
                            outcome.Grade + "，" + outcome.ErrorCode + " " + outcome.Error;
                        if (outcome.ErrorCode == "RecipeProblem")
                        {
                            foreach (var remaining in parts.Values.Where(p => p.Description == null))
                                remaining.Description = part.Description;
                            session.Dispose(); visionAutoSession = null;
                            break;
                        }
                        foreach (var defect in outcome.Defects)
                        {
                            Rectangle b = Rectangle.Intersect(new Rectangle(0, 0, region.Width, region.Height), defect.Value);
                            if (b.Width <= 0 || b.Height <= 0) continue;
                            part.Marks.Add(new VisionMark { Type = defect.Key, Corners = new[] { region.At(b.Left,b.Top),
                                region.At(b.Right,b.Top),region.At(b.Right,b.Bottom),region.At(b.Left,b.Bottom) } });
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        session.Dispose(); visionAutoSession = null;
                        throw;
                    }
                    catch (IOException error)
                    {
                        session.Dispose(); visionAutoSession = null;
                        foreach (var unresolved in parts.Values.Where(p => p.Description == null))
                            unresolved.Description = "VisionAuto 檢測中斷：" + error.Message;
                        break;
                    }
                    catch (Exception error) { part.Description = "VisionAuto：" + error.Message; }
                }
            }
            return parts;
        }

        private static void DrawVisionMarks(ImageOverlayPaintEventArgs e, IEnumerable<VisionPart> parts)
        {
            if (parts == null) return;
            using (var pen = new Pen(Color.OrangeRed, 2))
                foreach (var mark in parts.SelectMany(p => p.Marks))
                {
                    var points = mark.Corners.Select(p => new PointF(e.Offset.X + p.X * e.Zoom, e.Offset.Y + p.Y * e.Zoom)).ToArray();
                    e.Graphics.DrawPolygon(pen, points);
                    e.Graphics.DrawString(mark.Type, SystemFonts.DefaultFont, Brushes.OrangeRed, points[0]);
                }
        }

        private Dictionary<int, ResultReviewDefectGrade> MergeVisionGrades(Dictionary<int, ResultReviewDefectGrade> grades,
            ObjectDetectionParameterSettings parameter, Dictionary<int, VisionPart> parts)
        {
            if (parameter == null || !parameter.VisionAutoEnabled) return grades;
            bool builtIn = (parameter.DefectDetectionCores ?? new List<ObjectDetectionDefectCoreSettings>()).Any(c => c != null && c.Enabled) ||
                IsObjectDetectionDefectFrequencyIntegrationRequired(parameter, 0) || IsObjectDetectionDefectFrequencyIntegrationRequired(parameter, 1);
            foreach (var number in grades.Keys.ToArray())
            {
                VisionPart part;
                var external = parts != null && parts.TryGetValue(number, out part) ? part.Grade : ResultReviewDefectGrade.Pending;
                if (grades[number] == ResultReviewDefectGrade.Ng || external == ResultReviewDefectGrade.Ng) grades[number] = ResultReviewDefectGrade.Ng;
                else if (!builtIn || grades[number] == ResultReviewDefectGrade.A) grades[number] = external;
            }
            return grades;
        }
    }
}
