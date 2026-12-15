using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using IntegratedImageProcessingApp.Controls;
using IntegratedImageProcessingApp.Services;

namespace IntegratedImageProcessingApp.Forms
{
    public partial class MainForm
    {
        private sealed class ObjectDetectionDefectIntegrationCandidate
        {
            public string CoreKey { get; set; }

            public ObjectDetectionDefectCoreSettings Core { get; set; }

            public int ObjectNumber { get; set; }

            public RectangleF Bounds { get; set; }

            public bool? IsBright { get; set; }

            public bool IsFrequency { get; set; }

            public int FrequencyIndex { get; set; }

            public string VisionDefectType { get; set; }

            public bool IsVisionAuto { get { return CoreKey == "VisionAuto"; } }
        }

        private const byte ObjectDetectionDefectIntegrationDarkFlag = 1;
        private const byte ObjectDetectionDefectIntegrationBrightFlag = 2;
        private const byte ObjectDetectionDefectIntegrationFrequencyFlag = 4;

        private sealed class ObjectDetectionDefectIntegrationGroup
        {
            public int ObjectNumber { get; set; }

            public RectangleF Bounds { get; set; }

            public List<ObjectDetectionDefectIntegrationCandidate> Candidates { get; set; }
        }

        private sealed class DefectIntegrationCacheEntry
        {
            public ObjectDetectionParameterSettings Parameter;
            public Dictionary<int, VisionPart> VisionParts;
            public List<ObjectDetectionDefectIntegrationGroup> Groups;
        }

        private readonly Dictionary<string, DefectIntegrationCacheEntry> objectDetectionDefectIntegrationCache =
            new Dictionary<string, DefectIntegrationCacheEntry>(StringComparer.Ordinal);

        private CheckBox objectDetectionDefectIntegrationDarkCheckBox;
        private CheckBox objectDetectionDefectIntegrationBrightCheckBox;
        private CheckBox objectDetectionDefectIntegrationMixedCheckBox;
        private CheckBox objectDetectionDefectIntegrationFrequencyCheckBox;
        private CheckBox objectDetectionDefectIntegrationFrequency2CheckBox;
        private CheckBox objectDetectionDefectIntegrationVisionAutoCheckBox;
        private NumericUpDown objectDetectionDefectIntegrationDistanceInput;
        private DataGridView objectDetectionDefectIntegrationResultsGrid;
        private Label objectDetectionDefectIntegrationResultsStatus;
        private string objectDetectionDefectIntegrationDraftParameterId;

        private TabPage BuildObjectDetectionDefectIntegrationTab(
            ObjectDetectionParameterSettings parameter)
        {
            var page = new TabPage("結果整合") { Name = "defectIntegrationTab" };
            var content = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Color.FromArgb(250, 251, 253)
            };
            objectDetectionDefectIntegrationDraftParameterId = parameter.Id;

            var mergeGroup = new GroupBox
            {
                Dock = DockStyle.Top,
                Height = 192,
                Text = "缺陷合併方式",
                Padding = new Padding(8, 16, 8, 4)
            };
            var mergeOptions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(2, 0, 0, 0),
                Margin = Padding.Empty
            };
            objectDetectionDefectIntegrationDarkCheckBox = new CheckBox
            {
                AutoSize = true,
                Text = "暗合併",
                Checked = parameter.DefectIntegrationMergeDark,
                Margin = new Padding(2, 1, 0, 1)
            };
            objectDetectionDefectIntegrationBrightCheckBox = new CheckBox
            {
                AutoSize = true,
                Text = "亮合併",
                Checked = parameter.DefectIntegrationMergeBright,
                Margin = new Padding(2, 1, 0, 1)
            };
            objectDetectionDefectIntegrationMixedCheckBox = new CheckBox
            {
                AutoSize = true,
                Text = "亮暗合併",
                Checked = parameter.DefectIntegrationMergeDarkBright,
                Margin = new Padding(2, 1, 0, 1)
            };
            objectDetectionDefectIntegrationFrequencyCheckBox = new CheckBox
            {
                AutoSize = true,
                Text = "納入頻域異常一",
                Checked = parameter.DefectIntegrationIncludeFrequency,
                Margin = new Padding(2, 1, 0, 1)
            };
            objectDetectionDefectIntegrationFrequency2CheckBox = new CheckBox
            {
                AutoSize = true,
                Text = "納入頻域異常二",
                Checked = parameter.DefectIntegrationIncludeFrequency2,
                Margin = new Padding(2, 1, 0, 1)
            };
            mergeOptions.Controls.Add(objectDetectionDefectIntegrationDarkCheckBox);
            mergeOptions.Controls.Add(objectDetectionDefectIntegrationBrightCheckBox);
            mergeOptions.Controls.Add(objectDetectionDefectIntegrationMixedCheckBox);
            mergeOptions.Controls.Add(objectDetectionDefectIntegrationFrequencyCheckBox);
            mergeOptions.Controls.Add(objectDetectionDefectIntegrationFrequency2CheckBox);
            objectDetectionDefectIntegrationVisionAutoCheckBox = new CheckBox
            {
                AutoSize = true,
                Text = "納入外部 Recipe 缺陷框",
                Checked = parameter.DefectIntegrationIncludeVisionAuto,
                Margin = new Padding(2, 1, 0, 1)
            };
            mergeOptions.Controls.Add(objectDetectionDefectIntegrationVisionAutoCheckBox);
            mergeGroup.Controls.Add(mergeOptions);

            var distanceGroup = new GroupBox
            {
                Dock = DockStyle.Top,
                Height = 66,
                Text = "附近判定",
                Padding = new Padding(8, 16, 8, 4)
            };
            distanceGroup.Controls.Add(new Label
            {
                AutoSize = true,
                Text = "合併距離 (px)",
                Location = new Point(8, 23)
            });
            objectDetectionDefectIntegrationDistanceInput = new NumericUpDown
            {
                Minimum = 0,
                Maximum = 1000000,
                DecimalPlaces = 1,
                Increment = 1,
                Value = (decimal)Math.Max(0, Math.Min(
                    1000000,
                    parameter.DefectIntegrationMergeDistancePixels)),
                Width = 112,
                Location = new Point(116, 19),
                Anchor = AnchorStyles.Top | AnchorStyles.Left
            };
            distanceGroup.Controls.Add(objectDetectionDefectIntegrationDistanceInput);

            var resultsGroup = new GroupBox
            {
                Dock = DockStyle.Top,
                Height = 250,
                Text = "ROI 整合結果",
                Padding = new Padding(6, 16, 6, 6)
            };
            objectDetectionDefectIntegrationResultsGrid = CreateObjectDetectionDefectIntegrationResultsGrid();
            objectDetectionDefectIntegrationResultsGrid.CellDoubleClick +=
                ObjectDetectionDefectIntegrationResultsGrid_CellDoubleClick;
            objectDetectionDefectIntegrationResultsStatus = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 20,
                AutoEllipsis = true,
                ForeColor = Color.FromArgb(75, 83, 95),
                TextAlign = ContentAlignment.MiddleLeft
            };
            resultsGroup.Controls.Add(objectDetectionDefectIntegrationResultsGrid);
            resultsGroup.Controls.Add(objectDetectionDefectIntegrationResultsStatus);
            var actionBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 38,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(2, 4, 2, 2),
                Margin = Padding.Empty
            };
            var cancel = new Button
            {
                Text = "取消",
                Width = 78,
                Height = 27,
                Margin = new Padding(3, 0, 0, 0)
            };
            var apply = new Button
            {
                Text = "套用",
                Width = 78,
                Height = 27,
                Margin = new Padding(3, 0, 0, 0)
            };
            cancel.Click += delegate { CancelObjectDetectionDefectIntegration(parameter); };
            apply.Click += delegate { ApplyObjectDetectionDefectIntegration(parameter); };
            actionBar.Controls.Add(cancel);
            actionBar.Controls.Add(apply);
            resultsGroup.Controls.Add(actionBar);

            content.Controls.Add(resultsGroup);
            content.Controls.Add(distanceGroup);
            content.Controls.Add(mergeGroup);
            page.Controls.Add(content);
            RefreshObjectDetectionDefectIntegrationResults(parameter);
            return page;
        }

        private static DataGridView CreateObjectDetectionDefectIntegrationResultsGrid()
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            grid.Columns.Add("Number", "編號");
            grid.Columns.Add("ObjectNumber", "ROI");
            grid.Columns.Add("Type", "類型");
            grid.Columns.Add("CandidateCount", "候選數");
            grid.Columns.Add("Sources", "來源條件");
            grid.Columns.Add("X", "X (px)");
            grid.Columns.Add("Y", "Y (px)");
            grid.Columns.Add("Width", "寬 (px)");
            grid.Columns.Add("Height", "高 (px)");
            grid.Columns[0].FillWeight = 45;
            grid.Columns[1].FillWeight = 45;
            grid.Columns[2].FillWeight = 55;
            grid.Columns[3].FillWeight = 55;
            grid.Columns[4].FillWeight = 125;
            for (int index = 5; index < grid.Columns.Count; index++)
            {
                grid.Columns[index].FillWeight = 65;
            }
            return grid;
        }

        private void ApplyObjectDetectionDefectIntegration(
            ObjectDetectionParameterSettings parameter)
        {
            if (parameter == null ||
                !string.Equals(objectDetectionDefectIntegrationDraftParameterId,
                    parameter.Id, StringComparison.Ordinal) ||
                objectDetectionDefectIntegrationDarkCheckBox == null ||
                objectDetectionDefectIntegrationBrightCheckBox == null ||
                objectDetectionDefectIntegrationMixedCheckBox == null ||
                objectDetectionDefectIntegrationFrequencyCheckBox == null ||
                objectDetectionDefectIntegrationFrequency2CheckBox == null ||
                objectDetectionDefectIntegrationDistanceInput == null)
            {
                return;
            }

            parameter.DefectIntegrationMergeDark =
                objectDetectionDefectIntegrationDarkCheckBox.Checked;
            parameter.DefectIntegrationMergeBright =
                objectDetectionDefectIntegrationBrightCheckBox.Checked;
            parameter.DefectIntegrationMergeDarkBright =
                objectDetectionDefectIntegrationMixedCheckBox.Checked;
            parameter.DefectIntegrationIncludeFrequency =
                objectDetectionDefectIntegrationFrequencyCheckBox.Checked;
            parameter.DefectIntegrationIncludeFrequency2 =
                objectDetectionDefectIntegrationFrequency2CheckBox.Checked;
            parameter.DefectIntegrationIncludeVisionAuto = objectDetectionDefectIntegrationVisionAutoCheckBox.Checked;
            parameter.DefectIntegrationMergeDistancePixels =
                (double)objectDetectionDefectIntegrationDistanceInput.Value;
            InvalidateObjectDetectionDefectIntegrationCache(parameter.Id);
            SaveSystemParameters();
            RefreshObjectDetectionDefectIntegrationResults(parameter);
            RefreshObjectDetectionDefectDisplay();
            ImageDisplayControl display = GetObjectDetectionDefectDisplayControl(
                ObjectDetectionDefectIntegratedDisplayIndex);
            if (display != null)
            {
                display.InvalidateImageView();
            }
            SetObjectDetectionDefectRegionStatus("已套用結果整合設定；核心檢測結果未重新運算。");
        }

        private void CancelObjectDetectionDefectIntegration(
            ObjectDetectionParameterSettings parameter)
        {
            if (parameter == null ||
                !string.Equals(objectDetectionDefectIntegrationDraftParameterId,
                    parameter.Id, StringComparison.Ordinal))
            {
                return;
            }

            objectDetectionDefectIntegrationDarkCheckBox.Checked =
                parameter.DefectIntegrationMergeDark;
            objectDetectionDefectIntegrationBrightCheckBox.Checked =
                parameter.DefectIntegrationMergeBright;
            objectDetectionDefectIntegrationMixedCheckBox.Checked =
                parameter.DefectIntegrationMergeDarkBright;
            objectDetectionDefectIntegrationFrequencyCheckBox.Checked =
                parameter.DefectIntegrationIncludeFrequency;
            objectDetectionDefectIntegrationFrequency2CheckBox.Checked =
                parameter.DefectIntegrationIncludeFrequency2;
            objectDetectionDefectIntegrationVisionAutoCheckBox.Checked = parameter.DefectIntegrationIncludeVisionAuto;
            objectDetectionDefectIntegrationDistanceInput.Value =
                (decimal)Math.Max(0, Math.Min(
                    1000000,
                    parameter.DefectIntegrationMergeDistancePixels));
            RefreshObjectDetectionDefectIntegrationResults(parameter);
        }

        private void RefreshObjectDetectionDefectIntegrationResults(
            ObjectDetectionParameterSettings parameter,
            Action<long> computationElapsed = null)
        {
            DataGridView grid = objectDetectionDefectIntegrationResultsGrid;
            if (grid == null || grid.IsDisposed)
            {
                return;
            }

            grid.Rows.Clear();
            if (parameter == null)
            {
                return;
            }

            Stopwatch computationStopwatch = Stopwatch.StartNew();
            List<ObjectDetectionDefectIntegrationGroup> allGroups =
                GetObjectDetectionDefectIntegrationGroups(parameter);
            computationStopwatch.Stop();
            if (computationElapsed != null)
            {
                computationElapsed(computationStopwatch.ElapsedMilliseconds);
            }
            List<ObjectDetectionDefectIntegrationGroup> groups = allGroups
                    .Where(group => selectedObjectDetectionNumber <= 0 ||
                        group.ObjectNumber == selectedObjectDetectionNumber)
                    .OrderBy(group => group.ObjectNumber)
                    .ThenBy(group => group.Bounds.Top)
                    .ThenBy(group => group.Bounds.Left)
                    .ToList();
            for (int index = 0; index < groups.Count; index++)
            {
                ObjectDetectionDefectIntegrationGroup group = groups[index];
                bool hasDark = group.Candidates.Any(item => item.IsBright == false);
                bool hasBright = group.Candidates.Any(item => item.IsBright == true);
                bool hasFrequency = group.Candidates.Any(item => item.IsFrequency);
                var typeParts = new List<string>();
                if (hasDark && hasBright) typeParts.Add("亮暗");
                else if (hasBright) typeParts.Add("亮");
                else if (hasDark) typeParts.Add("暗");
                if (hasFrequency) typeParts.Add("頻域");
                if (group.Candidates.Any(item => item.IsVisionAuto)) typeParts.Add("外部 Recipe");
                string type = string.Join("+", typeParts);
                string sources = string.Join("、", group.Candidates
                    .Select(item => item.IsVisionAuto ? GetVisionDefectSourceLabel(item.VisionDefectType) : item.IsFrequency
                        ? (item.FrequencyIndex == 1 ? "頻域異常二" : "頻域異常一")
                        : GetObjectDetectionDefectCoreLabel(
                            GetObjectDetectionDefectCoreIndex(item.CoreKey)))
                    .Distinct(StringComparer.Ordinal));
                int rowIndex = grid.Rows.Add(
                    (index + 1).ToString(CultureInfo.InvariantCulture),
                    group.ObjectNumber.ToString(CultureInfo.InvariantCulture),
                    type,
                    group.Candidates.Count.ToString(CultureInfo.InvariantCulture),
                    sources,
                    Math.Round(group.Bounds.Left).ToString(CultureInfo.InvariantCulture),
                    Math.Round(group.Bounds.Top).ToString(CultureInfo.InvariantCulture),
                    Math.Round(group.Bounds.Width).ToString(CultureInfo.InvariantCulture),
                    Math.Round(group.Bounds.Height).ToString(CultureInfo.InvariantCulture));
                grid.Rows[rowIndex].Tag = group;
            }

            bool frequency1Required = IsObjectDetectionDefectFrequencyIntegrationRequired(
                parameter,
                0);
            bool frequency2Required = IsObjectDetectionDefectFrequencyIntegrationRequired(
                parameter,
                1);
            ObjectDetectionFrequencyResult frequencyResult;
            bool frequency1Ready = !frequency1Required ||
                TryGetCurrentObjectDetectionFrequencyResult(parameter, out frequencyResult, 0);
            bool frequency2Ready = !frequency2Required ||
                TryGetCurrentObjectDetectionFrequencyResult(parameter, out frequencyResult, 1);
            string pendingAnalysisMessage = !frequency1Ready || !frequency2Ready
                ? "已勾選納入頻域異常，但對應分析尚未完成；整合判定待確認。"
                : null;
            var trial = parameter.DefectIntegrationIncludeVisionAuto && !isObjectDetectionResultReviewMode &&
                !isObjectDetectionResultReviewRunning ? GetCurrentVisionTrial(parameter) : null;
            string trialLabel = trial != null && trial.Values.Any(part => part.IsStub) ? "模擬試檢（STUB）　" : "";
            SetObjectDetectionDefectIntegrationResultsStatus(trialLabel + (
                pendingAnalysisMessage != null
                    ? pendingAnalysisMessage
                    : (parameter.DefectIntegrationIncludeFrequency && !parameter.DefectFrequencyEnabled) ||
                        (parameter.DefectIntegrationIncludeFrequency2 &&
                            !(parameter.DefectFrequency2Settings ?? new ObjectDetectionFrequencySettings()).Enabled)
                    ? "已勾選納入的頻域分析目前停用；本次僅整合其他已完成來源。"
                    : groups.Count == 0
                    ? selectedObjectDetectionNumber > 0
                        ? "物件" + selectedObjectDetectionNumber.ToString(CultureInfo.InvariantCulture) +
                            " 尚無符合目前設定的缺陷結果"
                        : "目前沒有符合設定的 ROI 整合缺陷結果"
                    : selectedObjectDetectionNumber > 0
                        ? "物件" + selectedObjectDetectionNumber.ToString(CultureInfo.InvariantCulture) +
                            " 整合出 " + groups.Count.ToString("N0", CultureInfo.CurrentCulture) + " 組缺陷"
                        : "全部 ROI 共整合出 " + groups.Count.ToString("N0", CultureInfo.CurrentCulture) + " 組缺陷"));
        }

        private void ObjectDetectionDefectIntegrationResultsGrid_CellDoubleClick(
            object sender,
            DataGridViewCellEventArgs e)
        {
            DataGridView grid = sender as DataGridView;
            if (grid == null || e.RowIndex < 0 || e.RowIndex >= grid.Rows.Count)
            {
                return;
            }

            ObjectDetectionDefectIntegrationGroup group =
                grid.Rows[e.RowIndex].Tag as ObjectDetectionDefectIntegrationGroup;
            if (group == null || group.Bounds.Width <= 0 || group.Bounds.Height <= 0)
            {
                return;
            }

            TabPage integratedPage = GetObjectDetectionDefectDisplayTabPage(
                ObjectDetectionDefectIntegratedDisplayIndex);
            if (leftImageTabControl != null && integratedPage != null &&
                leftImageTabControl.TabPages.Contains(integratedPage))
            {
                leftImageTabControl.SelectedTab = integratedPage;
                RefreshObjectDetectionDefectDisplay();
            }

            FocusObjectDetectionImage(Rectangle.Ceiling(group.Bounds));
            ImageDisplayControl integratedDisplay = GetObjectDetectionDefectDisplayControl(
                ObjectDetectionDefectIntegratedDisplayIndex);
            if (integratedDisplay != null)
            {
                integratedDisplay.InvalidateImageView();
            }

            SetObjectDetectionDefectRegionStatus(
                "已顯示 ROI " + group.ObjectNumber.ToString(CultureInfo.InvariantCulture) +
                " 的整合缺陷位置。 ");
        }

        private void SetObjectDetectionDefectIntegrationResultsStatus(string text)
        {
            if (objectDetectionDefectIntegrationResultsStatus != null &&
                !objectDetectionDefectIntegrationResultsStatus.IsDisposed)
            {
                objectDetectionDefectIntegrationResultsStatus.Text = text ?? string.Empty;
            }
        }

        private void InvalidateObjectDetectionDefectIntegrationCache(string parameterId)
        {
            if (DeferInspectionSettingsInvalidation("integration:" + parameterId, () => InvalidateObjectDetectionDefectIntegrationCache(parameterId))) return;
            if (string.IsNullOrWhiteSpace(parameterId))
            {
                objectDetectionDefectIntegrationCache.Clear();
            }
            else
            {
                objectDetectionDefectIntegrationCache.Remove(parameterId);
            }
        }

        private static bool IsObjectDetectionDefectFrequencyIntegrationRequired(
            ObjectDetectionParameterSettings parameter,
            int frequencyIndex)
        {
            if (parameter == null)
            {
                return false;
            }
            return frequencyIndex == 1
                ? parameter.DefectIntegrationIncludeFrequency2 &&
                    (parameter.DefectFrequency2Settings ?? new ObjectDetectionFrequencySettings()).Enabled
                : parameter.DefectIntegrationIncludeFrequency && parameter.DefectFrequencyEnabled;
        }

        private List<ObjectDetectionDefectIntegrationGroup> GetObjectDetectionDefectIntegrationGroups(
            ObjectDetectionParameterSettings parameter)
        {
            if (!isObjectDetectionResultReviewRunning && IsActiveObjectDetectionResultReviewSnapshot(parameter))
            {
                return objectDetectionResultReviewSnapshot.IntegrationGroups ??
                    new List<ObjectDetectionDefectIntegrationGroup>();
            }
            if (parameter == null)
            {
                return new List<ObjectDetectionDefectIntegrationGroup>();
            }

            bool includeFrequency1 = IsObjectDetectionDefectFrequencyIntegrationRequired(parameter, 0);
            bool includeFrequency2 = IsObjectDetectionDefectFrequencyIntegrationRequired(parameter, 1);
            ObjectDetectionFrequencyResult frequencyResult1 = null;
            ObjectDetectionFrequencyResult frequencyResult2 = null;
            bool frequencyResult1Available = includeFrequency1 &&
                TryGetCurrentObjectDetectionFrequencyResult(parameter, out frequencyResult1, 0);
            bool frequencyResult2Available = includeFrequency2 &&
                TryGetCurrentObjectDetectionFrequencyResult(parameter, out frequencyResult2, 1);
            var visionParts = parameter.DefectIntegrationIncludeVisionAuto ? GetVisionPartsForIntegration(parameter) : null;
            DefectIntegrationCacheEntry cached;
            if (objectDetectionDefectIntegrationCache.TryGetValue(parameter.Id, out cached) &&
                ReferenceEquals(cached.Parameter, parameter) && ReferenceEquals(cached.VisionParts, visionParts))
            {
                return cached.Groups;
            }

            EnsureObjectDetectionDefectCores(parameter);
            var candidates = new List<ObjectDetectionDefectIntegrationCandidate>();
            foreach (ObjectDetectionDefectCoreSettings core in parameter.DefectDetectionCores
                .Take(ObjectDetectionDefectCoreKeys.Length)
                .Where(item => item != null && item.Enabled))
            {
                ObjectDetectionDefectCoreResult result;
                if (!TryGetObjectDetectionDefectCoreResult(parameter, core.CoreKey, out result) ||
                    result.Contours == null)
                {
                    continue;
                }

                candidates.AddRange(result.Contours
                    .Where(contour => contour != null && contour.ObjectNumber > 0)
                    .Select(contour => new ObjectDetectionDefectIntegrationCandidate
                    {
                        CoreKey = core.CoreKey,
                        Core = core,
                        ObjectNumber = contour.ObjectNumber,
                        Bounds = contour.Bounds,
                        IsBright = contour.IsBright
                    }));
            }

            AddObjectDetectionFrequencyCandidates(
                candidates,
                frequencyResult1Available ? frequencyResult1 : null,
                0);
            AddObjectDetectionFrequencyCandidates(
                candidates,
                frequencyResult2Available ? frequencyResult2 : null,
                1);

            if (visionParts != null)
                foreach (var part in visionParts)
                    foreach (var mark in part.Value.Marks)
                        candidates.Add(new ObjectDetectionDefectIntegrationCandidate
                        {
                            CoreKey = "VisionAuto", VisionDefectType = mark.Type, ObjectNumber = part.Key,
                            Bounds = RectangleF.FromLTRB(mark.Corners.Min(p => p.X), mark.Corners.Min(p => p.Y),
                                mark.Corners.Max(p => p.X), mark.Corners.Max(p => p.Y))
                        });

            List<ObjectDetectionDefectIntegrationGroup> groups =
                MergeObjectDetectionDefectIntegrationCandidates(parameter, candidates);
            objectDetectionDefectIntegrationCache[parameter.Id] = new DefectIntegrationCacheEntry
                { Parameter = parameter, VisionParts = visionParts, Groups = groups };
            return groups;
        }

        private static void AddObjectDetectionFrequencyCandidates(
            List<ObjectDetectionDefectIntegrationCandidate> candidates,
            ObjectDetectionFrequencyResult result,
            int frequencyIndex)
        {
            if (candidates == null || result == null || result.Cells == null)
            {
                return;
            }
            candidates.AddRange(result.Cells
                .Where(cell => cell != null &&
                    (cell.IsAnomaly || cell.IsNeighborAnomaly) &&
                    cell.ObjectNumber > 0)
                .Select(cell => new ObjectDetectionDefectIntegrationCandidate
                {
                    CoreKey = frequencyIndex == 1 ? "Frequency2" : "Frequency1",
                    ObjectNumber = cell.ObjectNumber,
                    Bounds = cell.ValidBounds.Width > 0 && cell.ValidBounds.Height > 0
                        ? cell.ValidBounds
                        : cell.Bounds,
                    IsFrequency = true,
                    FrequencyIndex = frequencyIndex
                }));
        }

        private static List<ObjectDetectionDefectIntegrationGroup>
            MergeObjectDetectionDefectIntegrationCandidates(
                ObjectDetectionParameterSettings parameter,
                List<ObjectDetectionDefectIntegrationCandidate> candidates)
        {
            if (candidates == null || candidates.Count == 0)
            {
                return new List<ObjectDetectionDefectIntegrationGroup>();
            }

            int[] parents = new int[candidates.Count];
            var sourceFlags = new byte[candidates.Count];
            for (int index = 0; index < parents.Length; index++)
            {
                parents[index] = index;
                ObjectDetectionDefectIntegrationCandidate candidate = candidates[index];
                // External SDK boxes have no bright/dark polarity.
                sourceFlags[index] = candidate.IsVisionAuto ? (byte)0 : candidate.IsFrequency
                    ? ObjectDetectionDefectIntegrationFrequencyFlag
                    : candidate.IsBright == true
                        ? ObjectDetectionDefectIntegrationBrightFlag
                        : ObjectDetectionDefectIntegrationDarkFlag;
            }

            double distance = Math.Max(0, Math.Min(
                1000000,
                parameter.DefectIntegrationMergeDistancePixels));
            double distanceSquared = distance * distance;
            foreach (IGrouping<int, int> roiCandidates in Enumerable.Range(0, candidates.Count)
                .GroupBy(index => candidates[index].ObjectNumber))
            {
                List<int> orderedIndexes = roiCandidates
                    .OrderBy(index => candidates[index].Bounds.Left)
                    .ToList();
                var activeIndexes = new List<int>();
                foreach (int currentIndex in orderedIndexes)
                {
                    RectangleF currentBounds = candidates[currentIndex].Bounds;
                    for (int activeIndex = activeIndexes.Count - 1; activeIndex >= 0; activeIndex--)
                    {
                        int previousIndex = activeIndexes[activeIndex];
                        if (candidates[previousIndex].Bounds.Right + distance < currentBounds.Left)
                        {
                            activeIndexes.RemoveAt(activeIndex);
                        }
                    }

                    foreach (int previousIndex in activeIndexes)
                    {
                        int previousRoot = FindObjectDetectionDefectIntegrationParent(
                            parents,
                            previousIndex);
                        int currentRoot = FindObjectDetectionDefectIntegrationParent(
                            parents,
                            currentIndex);
                        if (previousRoot == currentRoot ||
                            !CanMergeObjectDetectionDefectIntegrationRoots(
                                parameter,
                                sourceFlags[previousRoot],
                                sourceFlags[currentRoot]))
                        {
                            continue;
                        }
                        if (GetObjectDetectionDefectCandidateGapSquared(
                            candidates[previousIndex],
                            candidates[currentIndex]) <= distanceSquared)
                        {
                            byte mergedFlags = (byte)(sourceFlags[previousRoot] |
                                sourceFlags[currentRoot]);
                            UnionObjectDetectionDefectIntegrationParents(
                                parents,
                                previousRoot,
                                currentRoot);
                            int mergedRoot = FindObjectDetectionDefectIntegrationParent(
                                parents,
                                previousRoot);
                            sourceFlags[mergedRoot] = mergedFlags;
                        }
                    }

                    activeIndexes.Add(currentIndex);
                }
            }

            var byRoot = new Dictionary<int, ObjectDetectionDefectIntegrationGroup>();
            for (int index = 0; index < candidates.Count; index++)
            {
                int root = FindObjectDetectionDefectIntegrationParent(parents, index);
                ObjectDetectionDefectIntegrationGroup group;
                if (!byRoot.TryGetValue(root, out group))
                {
                    group = new ObjectDetectionDefectIntegrationGroup
                    {
                        ObjectNumber = candidates[index].ObjectNumber,
                        Bounds = candidates[index].Bounds,
                        Candidates = new List<ObjectDetectionDefectIntegrationCandidate>()
                    };
                    byRoot[root] = group;
                }
                else
                {
                    group.Bounds = RectangleF.Union(group.Bounds, candidates[index].Bounds);
                }
                group.Candidates.Add(candidates[index]);
            }

            return byRoot.Values
                .OrderBy(group => group.ObjectNumber)
                .ThenBy(group => group.Bounds.Top)
                .ThenBy(group => group.Bounds.Left)
                .ToList();
        }

        private static bool CanMergeObjectDetectionDefectIntegrationRoots(
            ObjectDetectionParameterSettings parameter,
            byte firstFlags,
            byte secondFlags)
        {
            bool firstHasDark = (firstFlags & ObjectDetectionDefectIntegrationDarkFlag) != 0;
            bool firstHasBright = (firstFlags & ObjectDetectionDefectIntegrationBrightFlag) != 0;
            bool secondHasDark = (secondFlags & ObjectDetectionDefectIntegrationDarkFlag) != 0;
            bool secondHasBright = (secondFlags & ObjectDetectionDefectIntegrationBrightFlag) != 0;
            if (firstHasDark && secondHasDark && !parameter.DefectIntegrationMergeDark)
            {
                return false;
            }
            if (firstHasBright && secondHasBright && !parameter.DefectIntegrationMergeBright)
            {
                return false;
            }
            bool hasCrossPolarity = firstHasDark && secondHasBright ||
                firstHasBright && secondHasDark;
            return !hasCrossPolarity || parameter.DefectIntegrationMergeDarkBright;
        }

        private static double GetObjectDetectionDefectBoundsGapSquared(
            RectangleF first,
            RectangleF second)
        {
            double dx = first.Right < second.Left
                ? second.Left - first.Right
                : second.Right < first.Left ? first.Left - second.Right : 0;
            double dy = first.Bottom < second.Top
                ? second.Top - first.Bottom
                : second.Bottom < first.Top ? first.Top - second.Bottom : 0;
            return (dx * dx) + (dy * dy);
        }

        private static double GetObjectDetectionDefectCandidateGapSquared(
            ObjectDetectionDefectIntegrationCandidate first,
            ObjectDetectionDefectIntegrationCandidate second)
        {
            return GetObjectDetectionDefectBoundsGapSquared(first.Bounds, second.Bounds);
        }

        private static int FindObjectDetectionDefectIntegrationParent(int[] parents, int index)
        {
            int root = index;
            while (parents[root] != root)
            {
                root = parents[root];
            }
            while (parents[index] != index)
            {
                int next = parents[index];
                parents[index] = root;
                index = next;
            }
            return root;
        }

        private static void UnionObjectDetectionDefectIntegrationParents(
            int[] parents,
            int first,
            int second)
        {
            int firstRoot = FindObjectDetectionDefectIntegrationParent(parents, first);
            int secondRoot = FindObjectDetectionDefectIntegrationParent(parents, second);
            if (firstRoot != secondRoot)
            {
                parents[secondRoot] = firstRoot;
            }
        }

        private List<ObjectDetectionDefectIntegrationGroup> GetObjectDetectionDefectIntegrationGroupsForDisplay(
            ObjectDetectionParameterSettings parameter)
        {
            return GetObjectDetectionDefectIntegrationGroups(parameter);
        }

        private void DrawObjectDetectionDefectIntegrationGroups(
            Graphics graphics,
            float zoom,
            PointF offset,
            Rectangle visibleSourceRect,
            ObjectDetectionParameterSettings parameter)
        {
            if (graphics == null || parameter == null || zoom <= 0)
            {
                return;
            }

            RectangleF visibleBounds = visibleSourceRect;
            ObjectDetectionFrequencyResult frequencyResult1;
            ObjectDetectionFrequencyResult frequencyResult2;
            bool hasFrequencyResult1 = TryGetCurrentObjectDetectionFrequencyResult(
                parameter,
                out frequencyResult1,
                0);
            bool hasFrequencyResult2 = TryGetCurrentObjectDetectionFrequencyResult(
                parameter,
                out frequencyResult2,
                1);
            using (var darkPen = new Pen(Color.Red, Math.Max(1f, 2f * zoom)))
            using (var brightPen = new Pen(Color.DarkOrange, Math.Max(1f, 2f * zoom)))
            using (var mixedPen = new Pen(Color.Magenta, Math.Max(1f, 2f * zoom)))
            using (var frequencyPen = new Pen(Color.DeepSkyBlue, Math.Max(1f, 2f * zoom)))
            using (var visionPen = new Pen(Color.OrangeRed, Math.Max(1f, 2f * zoom)))
            using (var darkFrequencyPen = new Pen(Color.Red, Math.Max(1f, 2f * zoom))
            {
                DashStyle = DashStyle.Dash
            })
            using (var brightFrequencyPen = new Pen(Color.DarkOrange, Math.Max(1f, 2f * zoom))
            {
                DashStyle = DashStyle.Dash
            })
            using (var mixedFrequencyPen = new Pen(Color.Magenta, Math.Max(1f, 2f * zoom))
            {
                DashStyle = DashStyle.Dash
            })
            {
                foreach (ObjectDetectionDefectIntegrationGroup group in
                    GetObjectDetectionDefectIntegrationGroupsForDisplay(parameter))
                {
                    if (!group.Bounds.IntersectsWith(visibleBounds))
                    {
                        continue;
                    }

                    bool showDark = group.Candidates.Any(candidate =>
                        candidate.IsBright == false && candidate.Core != null &&
                        candidate.Core.ShowRedBoxes);
                    bool showBright = group.Candidates.Any(candidate =>
                        candidate.IsBright == true && candidate.Core != null &&
                        candidate.Core.ShowOrangeBoxes);
                    bool showFrequency = group.Candidates.Any(candidate => candidate.IsFrequency);
                    bool showVision = group.Candidates.Any(candidate => candidate.IsVisionAuto);
                    if (!showDark && !showBright && !showFrequency && !showVision)
                    {
                        continue;
                    }

                    Pen pen = showDark && showBright
                        ? showFrequency ? mixedFrequencyPen : mixedPen
                        : showDark ? showFrequency ? darkFrequencyPen : darkPen
                        : showBright ? showFrequency ? brightFrequencyPen : brightPen
                        : showFrequency ? frequencyPen : visionPen;
                    GraphicsState state = graphics.Save();
                    try
                    {
                        List<PointF[]> imagePolygons;
                        ObjectDetectionDefectIntegrationCandidate frequencyCandidate =
                            group.Candidates.FirstOrDefault(candidate => candidate.IsFrequency);
                        int frequencyIndex = frequencyCandidate == null
                            ? 0
                            : frequencyCandidate.FrequencyIndex;
                        ObjectDetectionFrequencyResult frequencyResult = frequencyIndex == 1
                            ? frequencyResult2
                            : frequencyResult1;
                        bool hasFrequencyResult = frequencyIndex == 1
                            ? hasFrequencyResult2
                            : hasFrequencyResult1;
                        if (showFrequency && !showVision && hasFrequencyResult && frequencyResult != null &&
                            frequencyResult.ObjectPolygons != null &&
                            frequencyResult.ObjectPolygons.TryGetValue(
                                group.ObjectNumber,
                                out imagePolygons) &&
                            imagePolygons != null && imagePolygons.Count > 0)
                        {
                            using (var clipPath = new GraphicsPath())
                            {
                                clipPath.FillMode = FillMode.Winding;
                                foreach (PointF[] imagePolygon in imagePolygons.Where(polygon =>
                                    polygon != null && polygon.Length >= 3))
                                {
                                    PointF[] screenPolygon = imagePolygon.Select(point => new PointF(
                                        offset.X + point.X * zoom,
                                        offset.Y + point.Y * zoom)).ToArray();
                                    clipPath.AddPolygon(screenPolygon);
                                }
                                if (clipPath.PointCount > 0)
                                {
                                    graphics.SetClip(clipPath, CombineMode.Intersect);
                                }
                            }
                        }

                        graphics.DrawRectangle(
                            pen,
                            offset.X + group.Bounds.X * zoom,
                            offset.Y + group.Bounds.Y * zoom,
                            Math.Max(1f, group.Bounds.Width * zoom),
                            Math.Max(1f, group.Bounds.Height * zoom));
                    }
                    finally
                    {
                        graphics.Restore(state);
                    }
                }
            }
        }
    }
}
