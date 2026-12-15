using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using IntegratedImageProcessingApp.Controls;
using IntegratedImageProcessingApp.Services;

namespace IntegratedImageProcessingApp.Forms
{
    public partial class MainForm
    {
        private string detectionRecipePendingDefinitionId;
        private TaskCompletionSource<string> detectionRecipeDefinitionCompletion;
        private bool isDetectionRecipeAutoRunActive;

        private static bool IsSupportedDetectionParameterPackage(SystemParameterSettings settings)
        {
            if (settings == null || settings.ObjectDetectionParameters == null ||
                settings.ObjectDetectionParameters.Count == 0)
            {
                return false;
            }
            if (settings.ObjectDetectionParameters.Count == 1)
            {
                return true;
            }

            string groupName = settings.ObjectDetectionParameters[0].GroupName;
            return !string.IsNullOrWhiteSpace(groupName) &&
                settings.ObjectDetectionParameters.All(parameter =>
                    string.Equals(
                        parameter.GroupName == null ? string.Empty : parameter.GroupName.Trim(),
                        groupName.Trim(),
                        StringComparison.OrdinalIgnoreCase));
        }

        private void EnsureDetectionRecipeGenerationIsCurrent(
            int generation,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (generation != Interlocked.CompareExchange(ref detectionRecipeGeneration, 0, 0))
            {
                throw new OperationCanceledException(cancellationToken);
            }
        }

        private void AddDetectionParameterRecipe()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "讀取檢測參數並加入 Recipe";
                dialog.Filter = "檢測參數設定檔 (*.ini)|*.ini|所有檔案 (*.*)|*.*";
                dialog.CheckFileExists = true;
                dialog.Multiselect = false;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    SystemParameterSettings imported = new SystemParameterIniService(dialog.FileName).Load();
                    if (!IsSupportedDetectionParameterPackage(imported))
                    {
                        MessageBox.Show(
                            this,
                            "參數檔需包含一組檢測參數，或包含同一分組內的多個參數。",
                            "檔案內容不符",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                        return;
                    }

                    ObjectDetectionParameterSettings parameter = imported.ObjectDetectionParameters[0];
                    string suggestedName = imported.ObjectDetectionParameters.Count > 1
                        ? parameter.GroupName.Trim()
                        : string.IsNullOrWhiteSpace(parameter.DisplayName)
                            ? Path.GetFileNameWithoutExtension(dialog.FileName)
                            : parameter.DisplayName.Trim();
                    using (var metadata = new DetectionRecipeMetadataDialog(
                        "加入檢測參數 Recipe",
                        suggestedName,
                        string.Empty))
                    {
                        if (metadata.ShowDialog(this) != DialogResult.OK) return;

                        var catalog = new DetectionRecipeCatalogService(AppDomain.CurrentDomain.BaseDirectory);
                        DetectionRecipeCatalogEntry entry = catalog.AddRecipe(
                            dialog.FileName,
                            metadata.DisplayName,
                            metadata.Description);
                        statusLabel.Text = "已加入 Recipe：「" + entry.DisplayName + "」";
                        MessageBox.Show(
                            this,
                            "參數已加入軟體根目錄的 recipe 資料夾。\r\n" +
                            "加入後不會自動啟用，請使用「檢測參數選擇」載入。",
                            "加入完成",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                }
                catch (Exception exception)
                {
                    MessageBox.Show(
                        this,
                        "無法加入檢測參數 Recipe：\r\n" + exception.Message +
                        "\r\n\r\n請確認軟體根目錄允許寫入。",
                        "加入失敗",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }

        private async void SelectDetectionParameterRecipe()
        {
            DetectionRecipeCatalogService catalog;
            System.Collections.Generic.IList<DetectionRecipeCatalogEntry> entries;
            try
            {
                catalog = new DetectionRecipeCatalogService(AppDomain.CurrentDomain.BaseDirectory);
                entries = catalog.LoadParameterList();
            }
            catch (Exception exception)
            {
                MessageBox.Show(
                    this,
                    "無法讀取 recipe 參數清單：\r\n" + exception.Message,
                    "參數清單錯誤",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            if (entries.Count == 0)
            {
                MessageBox.Show(
                    this,
                    "recipe 參數庫目前是空的。請先使用「檢測參數讀取加入」。",
                    "尚無參數",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            IList<string> inUseRecipeIds;
            try
            {
                inUseRecipeIds = FindInUseDetectionRecipeIds(catalog, entries);
            }
            catch (Exception exception)
            {
                MessageBox.Show(
                    this,
                    "無法確認哪些參數正在使用，因此本次暫停刪除功能。\r\n" + exception.Message,
                    "使用狀態無法確認",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                inUseRecipeIds = entries.Select(entry => entry.Id).ToList();
            }
            using (var dialog = new DetectionRecipeSelectionDialog(catalog, entries, inUseRecipeIds))
            {
                DialogResult result = dialog.ShowDialog(this);
                InvalidateConnectionControllerRecipeMetadata();
                if (result != DialogResult.OK)
                {
                    QueueStationStatusPublish(true);
                    return;
                }

                try
                {
                    entries = catalog.LoadParameterList();
                }
                catch (Exception exception)
                {
                    MessageBox.Show(
                        this,
                        "無法重新讀取 recipe 參數清單：\r\n" + exception.Message,
                        "參數清單錯誤",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return;
                }
                DetectionRecipeCatalogEntry entry = entries.FirstOrDefault(
                    item => string.Equals(item.Id, dialog.SelectedRecipeId, StringComparison.Ordinal));
                if (entry == null || !catalog.ParameterFileExists(entry))
                {
                    MessageBox.Show(
                        this,
                        "找不到所選 Recipe 的參數檔，請重新加入該參數。",
                        "參數檔缺失",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                await LoadDetectionParameterRecipeAsync(catalog, entry);
            }
        }

        private void UpdateCurrentDetectionParameterRecipe()
        {
            try
            {
                var catalog = new DetectionRecipeCatalogService(AppDomain.CurrentDomain.BaseDirectory);
                IList<DetectionRecipeCatalogEntry> entries = catalog.LoadParameterList();
                DetectionRecipeCatalogEntry entry = FindCurrentDetectionRecipe(catalog, entries);
                if (entry == null)
                {
                    MessageBox.Show(
                        this,
                        "目前設定沒有對應到唯一一份已載入的 Recipe，無法安全覆寫。\r\n" +
                        "請先載入 Recipe，或使用「另存為新的 Recipe」。",
                        "目前沒有可更新的 Recipe",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }
                if (!catalog.ParameterFileExists(entry))
                {
                    MessageBox.Show(
                        this,
                        "找不到目前 Recipe 的參數檔，請重新載入或另存為新 Recipe。",
                        "Recipe 檔案遺失",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                DialogResult confirm = MessageBox.Show(
                    this,
                    "將以目前畫面中的設定覆寫 Recipe「" + entry.DisplayName + "」。\r\n" +
                    "此操作無法自動還原原本內容。\r\n\r\n確定更新嗎？",
                    "更新目前 Recipe",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (confirm != DialogResult.Yes)
                {
                    return;
                }

                systemParameters.ActiveDetectionRecipeId = entry.Id;
                SaveSystemParameters();
                catalog.UpdateRecipeSettings(entry.Id, systemParameters);
                InvalidateConnectionControllerRecipeMetadata();
                QueueStationStatusPublish(true);
                statusLabel.Text = "已更新目前 Recipe：「" + entry.DisplayName + "」";
                MessageBox.Show(
                    this,
                    "目前設定已更新至 Recipe「" + entry.DisplayName + "」。",
                    "更新完成",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception exception)
            {
                statusLabel.Text = "更新目前 Recipe 失敗：" + exception.Message;
                MessageBox.Show(
                    this,
                    "無法更新目前 Recipe：\r\n" + exception.Message,
                    "更新失敗",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private async void CreateNewDetectionParameter()
        {
            DialogResult confirm = MessageBox.Show(
                this,
                "新建參數會清空目前的 ROI、找尋物件流程、量測與缺陷設定，並解除目前作用中的 Recipe。\r\n" +
                "已載入圖片、Recipe 清單，以及全域設定中的內部參數（包含相機精度）會保留。\r\n" +
                "此操作會立即保存，且無法自動還原；若要保留目前設定，請先另存為新的Recipe。\r\n\r\n" +
                "確定要從空白參數開始嗎？",
                "新建參數",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (confirm != DialogResult.Yes)
            {
                return;
            }

            string settingsPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "SystemParameters.ini");
            string temporaryPath = settingsPath + ".new-" + Guid.NewGuid().ToString("N") + ".tmp";
            IDisposable transition = null;
            var blankSettings = new SystemParameterSettings
            {
                LastImagePath = systemParameters == null
                    ? string.Empty
                    : systemParameters.LastImagePath
            };
            bool settingsSaved = false;
            try
            {
                transition = await EnterDetectionRecipeTransitionAsync();
                blankSettings.LastImagePath = systemParameters.LastImagePath;
                new SystemParameterIniService(temporaryPath).Save(blankSettings);
                if (File.Exists(settingsPath))
                {
                    File.Replace(temporaryPath, settingsPath, null);
                }
                else
                {
                    File.Move(temporaryPath, settingsPath);
                }
                settingsSaved = true;

                ApplyImportedDetectionParameterSettings(blankSettings, null);
                statusLabel.Text = "已新建空白檢測參數；全域內部參數與目前圖片均保留。";
                MessageBox.Show(
                    this,
                    "空白檢測參數已建立並保存。全域內部參數與已載入圖片未變更。",
                    "新建完成",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (OperationCanceledException)
            {
                statusLabel.Text = "已取消新建參數；原設定保留，舊運算已安全結束。";
            }
            catch (Exception exception)
            {
                statusLabel.Text = "新建檢測參數失敗：" + exception.Message;
                MessageBox.Show(
                    this,
                    (settingsSaved
                        ? "空白參數已寫入，但介面更新未完成；請重新啟動軟體。\r\n"
                        : "目前參數未變更。\r\n") + exception.Message,
                    "新建失敗",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                if (transition != null) transition.Dispose();
                try
                {
                    if (File.Exists(temporaryPath))
                    {
                        File.Delete(temporaryPath);
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private void SaveAsNewDetectionParameterRecipe()
        {
            if (!IsSupportedDetectionParameterPackage(systemParameters))
            {
                MessageBox.Show(
                    this,
                    "目前沒有可保存的檢測參數，或多筆參數不屬於同一個群組。",
                    "無法另存 Recipe",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            try
            {
                var catalog = new DetectionRecipeCatalogService(AppDomain.CurrentDomain.BaseDirectory);
                IList<DetectionRecipeCatalogEntry> entries = catalog.LoadParameterList();
                DetectionRecipeCatalogEntry currentEntry = FindCurrentDetectionRecipe(catalog, entries);
                string suggestedName = GetDetectionRecipeCopyName(
                    currentEntry,
                    entries,
                    systemParameters.ObjectDetectionParameters[0]);
                using (var metadata = new DetectionRecipeMetadataDialog(
                    "另存為新的 Recipe",
                    suggestedName,
                    currentEntry == null ? string.Empty : currentEntry.Description))
                {
                    if (metadata.ShowDialog(this) != DialogResult.OK)
                    {
                        return;
                    }

                    DetectionRecipeCatalogEntry newEntry = catalog.AddRecipe(
                        systemParameters,
                        metadata.DisplayName,
                        metadata.Description);
                    string previousRecipeId = systemParameters.ActiveDetectionRecipeId;
                    systemParameters.ActiveDetectionRecipeId = newEntry.Id;
                    try
                    {
                        SaveSystemParameters();
                    }
                    catch (Exception exception)
                    {
                        systemParameters.ActiveDetectionRecipeId = previousRecipeId;
                        statusLabel.Text = "Recipe 已建立，但無法切換目前使用項目：" + exception.Message;
                        MessageBox.Show(
                            this,
                            "Recipe「" + newEntry.DisplayName + "」已建立，但無法將它設定為目前使用項目。\r\n" +
                            exception.Message,
                            "部分完成",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                        return;
                    }

                    InvalidateConnectionControllerRecipeMetadata();
                    QueueStationStatusPublish(true);
                    statusLabel.Text = "已另存並切換至新 Recipe：「" + newEntry.DisplayName + "」";
                    MessageBox.Show(
                        this,
                        "目前設定已另存為新的 Recipe「" + newEntry.DisplayName + "」，並設為目前使用項目。",
                        "另存完成",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
            }
            catch (Exception exception)
            {
                statusLabel.Text = "另存新 Recipe 失敗：" + exception.Message;
                MessageBox.Show(
                    this,
                    "無法另存新的 Recipe：\r\n" + exception.Message,
                    "另存失敗",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private DetectionRecipeCatalogEntry FindCurrentDetectionRecipe(
            DetectionRecipeCatalogService catalog,
            IList<DetectionRecipeCatalogEntry> entries)
        {
            DetectionRecipeCatalogEntry activeEntry = entries.FirstOrDefault(entry =>
                string.Equals(
                    entry.Id,
                    systemParameters.ActiveDetectionRecipeId,
                    StringComparison.Ordinal));
            if (activeEntry != null)
            {
                return activeEntry;
            }

            IList<DetectionRecipeCatalogEntry> matches =
                catalog.FindRecipesMatchingSettings(systemParameters);
            return matches.Count == 1 ? matches[0] : null;
        }

        private static string GetDetectionRecipeCopyName(
            DetectionRecipeCatalogEntry currentEntry,
            IList<DetectionRecipeCatalogEntry> entries,
            ObjectDetectionParameterSettings parameter)
        {
            string sourceName = currentEntry == null ? null : currentEntry.DisplayName;
            if (string.IsNullOrWhiteSpace(sourceName) && parameter != null)
            {
                sourceName = string.IsNullOrWhiteSpace(parameter.GroupName)
                    ? parameter.DisplayName
                    : parameter.GroupName;
            }
            if (string.IsNullOrWhiteSpace(sourceName))
            {
                sourceName = "檢測參數";
            }

            string baseName = sourceName.Trim() + " - 副本";
            string candidate = baseName;
            int suffix = 2;
            while (entries.Any(entry => string.Equals(
                entry.DisplayName,
                candidate,
                StringComparison.OrdinalIgnoreCase)))
            {
                candidate = baseName + " " + suffix.ToString(CultureInfo.InvariantCulture);
                suffix++;
            }
            return candidate;
        }

        private async Task LoadDetectionParameterRecipeAsync(
            DetectionRecipeCatalogService catalog,
            DetectionRecipeCatalogEntry entry)
        {
            SystemParameterSettings imported;
            try
            {
                imported = catalog.LoadRecipeSettings(entry);
                if (!IsSupportedDetectionParameterPackage(imported))
                {
                    throw new InvalidDataException(
                        "Recipe 檔案需包含一組檢測參數，或包含同一分組內的多個參數。");
                }
            }
            catch (Exception exception)
            {
                MessageBox.Show(
                    this,
                    "無法讀取所選 Recipe：\r\n" + exception.Message,
                    "讀取失敗",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            DialogResult confirm = MessageBox.Show(
                this,
                "將載入「" + entry.DisplayName + "」的完整檢測參數及關聯流程，取代目前的流程設定。\r\n" +
                "若舊參數仍在運算，會取消舊運算並清除舊結果。套用後會保留目前圖片，\r\n" +
                "重新處理參數所需的影像／物件流程，並執行所有啟用的缺陷條件（含頻域）。\r\n" +
                "Recipe 原檔與說明不會被修改；大型影像可能需要較長時間。\r\n\r\n" +
                "確定要載入嗎？",
                "載入檢測參數",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            if (confirm != DialogResult.Yes) return;

            imported.LastImagePath = systemParameters.LastImagePath;
            imported.ActiveDetectionRecipeId = entry.Id;
            string settingsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SystemParameters.ini");
            string temporarySettingsPath = settingsPath + ".recipe-" + Guid.NewGuid().ToString("N") + ".tmp";
            IDisposable transition = null;
            bool settingsSaved = false;
            try
            {
                transition = await EnterDetectionRecipeTransitionAsync();
                imported.LastImagePath = systemParameters.LastImagePath;
                new SystemParameterIniService(temporarySettingsPath).Save(imported);
                if (File.Exists(settingsPath)) File.Replace(temporarySettingsPath, settingsPath, null);
                else File.Move(temporarySettingsPath, settingsPath);
                settingsSaved = true;

                ApplyImportedDetectionParameterSettings(
                    imported,
                    imported.ObjectDetectionParameters[0].Id);
            }
            catch (OperationCanceledException)
            {
                SetCameraInspectionStatus("已取消載入 Recipe；原設定保留，舊運算已安全結束。");
                return;
            }
            catch (Exception exception)
            {
                MessageBox.Show(
                    this,
                    (settingsSaved
                        ? "Recipe 已寫入目前設定檔，但畫面載入未完成；建議重新啟動軟體。\r\n"
                        : "無法保存 Recipe，原本設定未變更：\r\n") + exception.Message,
                    "載入失敗",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }
            finally
            {
                if (transition != null) transition.Dispose();
                if (File.Exists(temporarySettingsPath)) File.Delete(temporarySettingsPath);
            }

            await ReprocessAppliedDetectionRecipeAsync(
                entry.DisplayName,
                imported.ObjectDetectionParameters[0].Id);
        }

        private async Task ReprocessAppliedDetectionRecipeAsync(
            string recipeName, string parameterId)
        {
            await RunTrackedInspectionOperationAsync(() => ReprocessAppliedDetectionRecipeCoreAsync(recipeName, parameterId));
        }

        private async Task ReprocessAppliedDetectionRecipeCoreAsync(
            string recipeName,
            string parameterId)
        {
            ObjectDetectionParameterSettings parameter = FindObjectDetectionParameter(parameterId);
            if (parameter == null)
            {
                ReportAppliedRecipeProcessingFailure(recipeName, "找不到已套用的檢測參數。");
                return;
            }

            ObjectDefinitionSettings definition = string.IsNullOrWhiteSpace(parameter.ObjectDefinitionId)
                ? null
                : FindObjectDefinition(parameter.ObjectDefinitionId);
            if (definition == null || !HasConfiguredObjectDefinitionSource(definition))
            {
                ReportAppliedRecipeProcessingFailure(recipeName, "參數未指定有效的物件定義來源。");
                return;
            }
            if (systemParameters.RoiRegions == null ||
                !systemParameters.RoiRegions.Any(region => region.Bounds.Width > 0 && region.Bounds.Height > 0))
            {
                ReportAppliedRecipeProcessingFailure(recipeName, "參數沒有有效的 ROI，無法重新處理影像。");
                return;
            }
            if (parameter.DefectInspectionRegions == null ||
                !parameter.DefectInspectionRegions.Any(region => region != null &&
                    string.Equals(region.ObjectDefinitionId,
                        parameter.ObjectDefinitionId, StringComparison.Ordinal) &&
                    region.Right > region.Left &&
                    region.Bottom > region.Top))
            {
                ReportAppliedRecipeProcessingFailure(recipeName, "參數沒有對應目前物件定義的有效缺陷檢測範圍。");
                return;
            }
            bool hasEnabledCore = parameter.DefectDetectionCores != null &&
                parameter.DefectDetectionCores.Take(ObjectDetectionDefectCoreKeys.Length)
                    .Any(core => core.Enabled);
            bool frequency2Enabled = parameter.DefectFrequency2Settings != null &&
                parameter.DefectFrequency2Settings.Enabled;
            if (!hasEnabledCore && !parameter.DefectFrequencyEnabled && !frequency2Enabled && !parameter.VisionAutoEnabled)
            {
                ReportAppliedRecipeProcessingFailure(recipeName, "目前沒有啟用任何缺陷條件。");
                return;
            }

            LargeImageSource sharedSource = GetObjectDefinitionSharedImageSource();
            bool hasImage = sharedSource != null ||
                (rightOriginalDisplayControl != null && rightOriginalDisplayControl.HasImage) ||
                (leftOriginalDisplayControl != null && leftOriginalDisplayControl.HasImage);
            if (sharedSource != null)
            {
                sharedSource.ReleaseReference();
            }
            if (!hasImage)
            {
                ReportAppliedRecipeProcessingFailure(recipeName, "目前沒有載入圖片，請先載入圖片後再執行完整流程。");
                return;
            }

            int recipeGeneration = Interlocked.CompareExchange(ref detectionRecipeGeneration, 0, 0);
            CancellationToken cancellationToken = detectionRecipeCancellationTokenSource.Token;
            string definitionSignature = CreateObjectDefinitionProcessingSignature(definition);
            var definitionCompletion = new TaskCompletionSource<string>();

            try
            {
                await WaitForPreviousDetectionRecipeRunsAsync(cancellationToken, recipeGeneration);
                statusLabel.Text = "已套用 Recipe：「" + recipeName + "」；正在重新處理影像與物件定義...";
                if (!HasCompletedObjectDefinitionResult(definition, definitionSignature))
                {
                    detectionRecipePendingDefinitionId = definition.Id;
                    detectionRecipeDefinitionCompletion = definitionCompletion;
                    isDetectionRecipeAutoRunActive = true;
                    StartObjectDefinitionProcessing(definition.Id);
                    await WaitForAppliedRecipeDefinitionAsync(
                        definition,
                        definitionSignature,
                        definitionCompletion,
                        cancellationToken,
                        recipeGeneration);
                }
                EnsureDetectionRecipeGenerationIsCurrent(recipeGeneration, cancellationToken);

                if (!string.IsNullOrWhiteSpace(parameter.FlatFieldMaskPrimaryId))
                {
                    if (objectDetectionFlatFieldResultLabel == null ||
                        objectDetectionFlatFieldResultLabel.IsDisposed)
                    {
                        throw new InvalidOperationException("平場校正設定尚未就緒，無法套用參數保存的 MASK。");
                    }

                    statusLabel.Text = "物件處理完成；正在套用平場校正 MASK 與校正值...";
                    await ApplyObjectDetectionFlatFieldMaskAsync(
                        parameter,
                        objectDetectionFlatFieldResultLabel,
                        null,
                        false,
                        true);
                    EnsureDetectionRecipeGenerationIsCurrent(recipeGeneration, cancellationToken);
                }

                statusLabel.Text = "前置影像處理完成；正在執行所有啟用的缺陷條件...";
                if (hasEnabledCore || parameter.DefectFrequencyEnabled || frequency2Enabled)
                    await RunObjectDetectionDefectProcessingAsync(parameter.Id, null);
                EnsureDetectionRecipeGenerationIsCurrent(recipeGeneration, cancellationToken);
                EnsureAppliedRecipeDefectResultsCompleted(parameter);

                if (leftImageTabControl != null &&
                    objectDetectionDefectDisplayTabPages != null &&
                    objectDetectionDefectDisplayTabPages.Length > ObjectDetectionDefectIntegratedDisplayIndex)
                {
                    leftImageTabControl.SelectedTab =
                        objectDetectionDefectDisplayTabPages[ObjectDetectionDefectIntegratedDisplayIndex];
                }
                statusLabel.Text = parameter.VisionAutoEnabled
                    ? "Recipe「" + recipeName + "」已套用；逐片 VisionAuto 判定位於結果確認與自動檢測。"
                    : "Recipe「" + recipeName + "」已套用，影像處理與全部啟用的缺陷檢測均已完成。";
            }
            catch (OperationCanceledException)
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    ReportAppliedRecipeProcessingFailure(recipeName, "處理流程已中止。");
                }
            }
            catch (Exception exception)
            {
                ReportAppliedRecipeProcessingFailure(recipeName, exception.Message);
            }
            finally
            {
                if (ReferenceEquals(detectionRecipeDefinitionCompletion, definitionCompletion))
                {
                    isDetectionRecipeAutoRunActive = false;
                    detectionRecipeDefinitionCompletion = null;
                    detectionRecipePendingDefinitionId = null;
                }
            }
        }

        private async Task WaitForPreviousDetectionRecipeRunsAsync(
            CancellationToken cancellationToken,
            int recipeGeneration)
        {
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            while (isDetectionRecipeAutoRunActive ||
                objectDetectionDefectProcessingRequested ||
                IsAnyObjectDetectionFrequencyAnalysisRunning)
            {
                EnsureDetectionRecipeGenerationIsCurrent(recipeGeneration, cancellationToken);
                if (elapsed.Elapsed > TimeSpan.FromMinutes(30))
                {
                    throw new TimeoutException("舊的檢測工作未能在 30 分鐘內停止，新的 Recipe 尚未開始運算。");
                }
                await Task.Delay(100, cancellationToken);
            }
        }

        private async Task WaitForAppliedRecipeDefinitionAsync(
            ObjectDefinitionSettings definition,
            string signature,
            TaskCompletionSource<string> completion,
            CancellationToken cancellationToken,
            int recipeGeneration)
        {
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            while (!HasCompletedObjectDefinitionResult(definition, signature))
            {
                EnsureDetectionRecipeGenerationIsCurrent(recipeGeneration, cancellationToken);
                if (elapsed.Elapsed > TimeSpan.FromMinutes(30))
                {
                    throw new TimeoutException("物件定義處理超過 30 分鐘，請檢查影像大小與來源設定。");
                }
                if (completion.Task.IsCompleted)
                {
                    string error = await completion.Task;
                    throw new InvalidOperationException(string.IsNullOrWhiteSpace(error)
                        ? "物件定義未能完成，請檢查左下角 MEMO 的處理訊息。"
                        : error);
                }
                if (elapsed.Elapsed > TimeSpan.FromSeconds(2) &&
                    !string.Equals(pendingObjectDefinitionProcessingSignature, signature, StringComparison.Ordinal) &&
                    !string.Equals(activeObjectDefinitionProcessingSignature, signature, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("物件定義流程未能啟動，請確認影像來源與 ROI 設定。");
                }
                await Task.WhenAny(completion.Task, Task.Delay(100, cancellationToken));
            }
        }

        private void EnsureAppliedRecipeDefectResultsCompleted(ObjectDetectionParameterSettings parameter)
        {
            bool hasEnabledCore = parameter.DefectDetectionCores != null &&
                parameter.DefectDetectionCores.Take(ObjectDetectionDefectCoreKeys.Length)
                    .Any(core => core.Enabled);
            if (hasEnabledCore)
            {
                Dictionary<string, ObjectDetectionDefectCoreResult> results;
                if (!objectDetectionDefectCoreResults.TryGetValue(parameter.Id, out results))
                {
                    throw new InvalidOperationException("缺陷核心沒有產生結果，請檢查缺陷檢測範圍與平場校正設定。");
                }
                foreach (ObjectDetectionDefectCoreSettings core in parameter.DefectDetectionCores
                    .Take(ObjectDetectionDefectCoreKeys.Length).Where(item => item.Enabled))
                {
                    if (!results.ContainsKey(core.CoreKey))
                    {
                        int coreIndex = Array.IndexOf(ObjectDetectionDefectCoreKeys, core.CoreKey);
                        string coreName = coreIndex >= 0
                            ? GetObjectDetectionDefectCoreLabel(coreIndex)
                            : "缺陷條件";
                        throw new InvalidOperationException(coreName + "未完成運算。");
                    }
                }
            }

            ObjectDetectionFrequencyResult frequencyResult;
            if (parameter.DefectFrequencyEnabled &&
                !TryGetCurrentObjectDetectionFrequencyResult(parameter, out frequencyResult))
            {
                throw new InvalidOperationException("頻域異常分析未完成。");
            }
            ObjectDetectionFrequencySettings frequency2 =
                parameter.DefectFrequency2Settings ?? new ObjectDetectionFrequencySettings();
            if (frequency2.Enabled &&
                !TryGetCurrentObjectDetectionFrequencyResult(parameter, out frequencyResult, 1))
            {
                throw new InvalidOperationException("頻域異常二未完成。");
            }
        }

        private void ReportAppliedRecipeProcessingFailure(string recipeName, string reason)
        {
            string message = "Recipe「" + recipeName + "」已套用，但完整流程未完成：" + reason;
            if (statusLabel != null && !statusLabel.IsDisposed)
            {
                statusLabel.Text = message;
            }
            SetObjectDetectionDefectRegionStatus(message);
            if (!IsDisposed)
            {
                MessageBox.Show(this, message, "自動檢測未完成", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private IList<string> FindInUseDetectionRecipeIds(
            DetectionRecipeCatalogService catalog,
            IList<DetectionRecipeCatalogEntry> entries)
        {
            string activeRecipeId = systemParameters.ActiveDetectionRecipeId;
            if (!string.IsNullOrWhiteSpace(activeRecipeId) &&
                entries.Any(entry => string.Equals(entry.Id, activeRecipeId, StringComparison.Ordinal)))
            {
                return new[] { activeRecipeId };
            }

            IList<DetectionRecipeCatalogEntry> matchingEntries =
                catalog.FindRecipesMatchingSettings(systemParameters);
            if (matchingEntries.Count == 1)
            {
                activeRecipeId = matchingEntries[0].Id;
                systemParameters.ActiveDetectionRecipeId = activeRecipeId;
                try
                {
                    SaveSystemParameters();
                }
                catch (Exception exception)
                {
                    statusLabel.Text = "已辨認目前使用的 Recipe，但無法保存使用狀態：" + exception.Message;
                }
            }

            return matchingEntries.Select(entry => entry.Id).ToList();
        }

    }
}
