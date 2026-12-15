using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows.Forms;
using IntegratedImageProcessingApp.Controls;
using IntegratedImageProcessingApp.Services;

namespace IntegratedImageProcessingApp.Forms
{
    public partial class MainForm
    {
        private readonly CameraDeviceSettingsIniService cameraDeviceSettingsIniService;
        private CameraDeviceSettings cameraDeviceSettings;
        private ConnectionControllerSettingsService connectionControllerSettingsService;
        private ConnectionControllerSettings connectionControllerSettings;
        private TabControl globalSettingsTabControl;
        private CameraCaptureHostControl cameraCaptureHostControl;
        private bool isGlobalSettingsActive;
        private SizeType[] globalSettingsPreviousColumnTypes;
        private float[] globalSettingsPreviousColumnWidths;

        private double GetCameraXMillimetersPerPixel()
        {
            double value = inspectionExecutionSettings.Value != null
                ? inspectionExecutionSettings.Value.Device.XMillimetersPerPixel

                : inspectionHistoryCalibrationOverride != null
                ? inspectionHistoryCalibrationOverride.XMillimetersPerPixel
                : (cameraDeviceSettings == null ? 0 : cameraDeviceSettings.XMillimetersPerPixel);
            return CameraDeviceSettings.IsValidScale(value) ? value : 0;
        }

        private double GetCameraYMillimetersPerPixel()
        {
            double value = inspectionExecutionSettings.Value != null
                ? inspectionExecutionSettings.Value.Device.YMillimetersPerPixel

                : inspectionHistoryCalibrationOverride != null
                ? inspectionHistoryCalibrationOverride.YMillimetersPerPixel
                : (cameraDeviceSettings == null ? 0 : cameraDeviceSettings.YMillimetersPerPixel);
            return CameraDeviceSettings.IsValidScale(value) ? value : 0;
        }

        private static string GetMillimeterCalibrationError(double x, double y)
        {
            bool validX = CameraDeviceSettings.IsValidScale(x);
            bool validY = CameraDeviceSettings.IsValidScale(y);
            if (validX && validY) return null;
            string axes = !validX && !validY ? "X、Y" : validX ? "Y" : "X";
            return axes + " 軸的相機精度缺漏或無效，請至全域設定確認 mm/pixel。";
        }

        private bool IsCameraMillimeterConversionEnabled()
        {
            return inspectionExecutionSettings.Value != null
                ? inspectionExecutionSettings.Value.Device.MillimeterConversionEnabled

                : inspectionHistoryCalibrationOverride != null
                ? inspectionHistoryCalibrationOverride.MillimeterConversionEnabled
                : cameraDeviceSettings != null && cameraDeviceSettings.MillimeterConversionEnabled;
        }

        private void ShowGlobalSettingsPanel()
        {
            EnsureGlobalSettingsTabControlCreated();

            if (!isGlobalSettingsActive)
            {
                globalSettingsPreviousColumnTypes = new SizeType[mainLayoutPanel.ColumnStyles.Count];
                globalSettingsPreviousColumnWidths = new float[mainLayoutPanel.ColumnStyles.Count];
                for (int index = 0; index < mainLayoutPanel.ColumnStyles.Count; index++)
                {
                    globalSettingsPreviousColumnTypes[index] = mainLayoutPanel.ColumnStyles[index].SizeType;
                    globalSettingsPreviousColumnWidths[index] = mainLayoutPanel.ColumnStyles[index].Width;
                }
            }

            isGlobalSettingsActive = true;
            mainLayoutPanel.SuspendLayout();
            try
            {
                SetMainLayoutColumnPercentages(false);
                rightPanel.Visible = false;
                imageLayoutPanel.Visible = false;
                globalSettingsTabControl.Visible = true;
                globalSettingsTabControl.BringToFront();
                centerPanel.Visible = true;
            }
            finally
            {
                mainLayoutPanel.ResumeLayout(true);
            }
        }

        private void EnsureGlobalSettingsTabControlCreated()
        {
            if (globalSettingsTabControl != null && !globalSettingsTabControl.IsDisposed)
            {
                return;
            }

            globalSettingsTabControl = CreateGlobalSettingsTabControl();
            centerPanel.Controls.Add(globalSettingsTabControl);
            globalSettingsTabControl.Visible = false;
        }

        private bool EnsureCameraCaptureProgramInitialized(out string message)
        {
            EnsureGlobalSettingsTabControlCreated();
            if (cameraCaptureHostControl == null || cameraCaptureHostControl.IsDisposed)
            {
                message = "無法建立線掃描攝影機控制項。";
                return false;
            }

            return cameraCaptureHostControl.InitializeCameraProgram(out message);
        }

        private void HideGlobalSettingsPanel()
        {
            if (!isGlobalSettingsActive)
            {
                return;
            }

            isGlobalSettingsActive = false;
            mainLayoutPanel.SuspendLayout();
            try
            {
                if (globalSettingsTabControl != null)
                {
                    globalSettingsTabControl.Visible = false;
                }

                imageLayoutPanel.Visible = true;
                rightPanel.Visible = true;
                if (globalSettingsPreviousColumnTypes != null &&
                    globalSettingsPreviousColumnWidths != null)
                {
                    for (int index = 0; index < mainLayoutPanel.ColumnStyles.Count &&
                        index < globalSettingsPreviousColumnTypes.Length &&
                        index < globalSettingsPreviousColumnWidths.Length; index++)
                    {
                        mainLayoutPanel.ColumnStyles[index].SizeType = globalSettingsPreviousColumnTypes[index];
                        mainLayoutPanel.ColumnStyles[index].Width = globalSettingsPreviousColumnWidths[index];
                    }
                }

                centerPanel.Visible = !IsImageDisplayUpdateSuppressed;
            }
            finally
            {
                mainLayoutPanel.ResumeLayout(true);
            }
        }

        private TabControl CreateGlobalSettingsTabControl()
        {
            var tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Visible = false,
                Name = "globalSettingsTabControl"
            };
            var lineScanPage = new TabPage("與線掃描取像結合");
            cameraCaptureHostControl = new CameraCaptureHostControl
            {
                Dock = DockStyle.Fill,
                Name = "cameraCaptureHostControl"
            };
            cameraCaptureHostControl.ImageAcquired += CameraCaptureHostControl_ImageAcquired;
            cameraCaptureHostControl.RemoteImageCaptured += CameraCaptureHostControl_RemoteImageCaptured;
            lineScanPage.Controls.Add(cameraCaptureHostControl);

            var internalParameterPage = new TabPage("內部參數")
            {
                AutoScroll = true,
                Padding = new Padding(12)
            };
            internalParameterPage.Controls.Add(CreateInternalParametersPanel());
            var connectionControllerPage = new TabPage("連線總控參數")
            {
                AutoScroll = true,
                Padding = new Padding(12)
            };
            EnsureConnectionControllerSettingsLoaded();
            connectionControllerPage.Controls.Add(CreateConnectionControllerSettingsPanel());
            tabs.TabPages.Add(lineScanPage);
            tabs.TabPages.Add(internalParameterPage);
            tabs.TabPages.Add(connectionControllerPage);
            return tabs;
        }

        private Control CreateInternalParametersPanel()
        {
            var cameraPrecisionGroup = new GroupBox
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Width = 480,
                Height = 220,
                Text = "攝影機精度",
                Padding = new Padding(10)
            };
            var precisionLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 4,
                Padding = new Padding(4)
            };
            precisionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));
            precisionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58F));
            precisionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            precisionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            precisionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            precisionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));

            NumericUpDown xPrecisionBox = CreateCameraPrecisionInput(
                cameraDeviceSettings == null ? 0 : cameraDeviceSettings.XMillimetersPerPixel);
            NumericUpDown yPrecisionBox = CreateCameraPrecisionInput(
                cameraDeviceSettings == null ? 0 : cameraDeviceSettings.YMillimetersPerPixel);
            var conversionEnabled = new CheckBox
            {
                AutoSize = true,
                Text = "啟用 mm 換算（未啟用時以 pixel 計算）",
                Checked = cameraDeviceSettings != null && cameraDeviceSettings.MillimeterConversionEnabled,
                Anchor = AnchorStyles.Left
            };
            var precisionApplyButton = new Button
            {
                Text = "套用內部參數",
                Width = 150,
                Height = 28,
                Anchor = AnchorStyles.Right
            };
            precisionLayout.Controls.Add(CreateCameraPrecisionLabel("攝影機 X 向精度 (mm/pixel)"), 0, 0);
            precisionLayout.Controls.Add(xPrecisionBox, 1, 0);
            precisionLayout.Controls.Add(CreateCameraPrecisionLabel("攝影機 Y 向精度 (mm/pixel)"), 0, 1);
            precisionLayout.Controls.Add(yPrecisionBox, 1, 1);
            precisionLayout.Controls.Add(conversionEnabled, 0, 2);
            precisionLayout.SetColumnSpan(conversionEnabled, 2);
            precisionLayout.Controls.Add(precisionApplyButton, 0, 3);
            precisionLayout.SetColumnSpan(precisionApplyButton, 2);
            cameraPrecisionGroup.Controls.Add(precisionLayout);

            var programNameGroup = new GroupBox
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Left = 0,
                Top = 228,
                Width = 480,
                Height = 116,
                Text = "取像程式名稱",
                Padding = new Padding(10)
            };
            var programNameLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 2,
                Padding = new Padding(4)
            };
            programNameLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35F));
            programNameLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65F));
            programNameLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            programNameLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            var programNameTextBox = new TextBox
            {
                Dock = DockStyle.Fill,
                MaxLength = 48,
                Text = cameraDeviceSettings == null ? string.Empty : cameraDeviceSettings.ProgramName
            };
            var programNameApplyButton = new Button
            {
                Text = "套用程式名稱",
                Width = 128,
                Height = 28,
                Anchor = AnchorStyles.Right
            };
            programNameLayout.Controls.Add(CreateCameraPrecisionLabel("程式名稱"), 0, 0);
            programNameLayout.Controls.Add(programNameTextBox, 1, 0);
            programNameLayout.Controls.Add(programNameApplyButton, 1, 1);
            programNameGroup.Controls.Add(programNameLayout);

            var connectionSettingsGroup = new GroupBox
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Left = 0,
                Top = 352,
                Width = 480,
                Height = 248,
                Text = "連線設定",
                Padding = new Padding(10)
            };
            var localConnectionLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 7,
                Padding = new Padding(4)
            };
            localConnectionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35F));
            localConnectionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65F));
            localConnectionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            localConnectionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            localConnectionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            localConnectionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            localConnectionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            localConnectionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            localConnectionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            var listenIpComboBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDown,
                Width = 240,
                Anchor = AnchorStyles.Left
            };
            PopulateLocalIpv4Addresses(listenIpComboBox);
            listenIpComboBox.Text = cameraDeviceSettings == null ||
                string.IsNullOrWhiteSpace(cameraDeviceSettings.ListenIpAddress)
                ? "0.0.0.0"
                : cameraDeviceSettings.ListenIpAddress;
            var listenPortBox = new NumericUpDown
            {
                Minimum = 1024,
                Maximum = 65535,
                Value = cameraDeviceSettings == null
                    ? 5000
                    : Math.Max(1024, Math.Min(65535, cameraDeviceSettings.ListenPort)),
                Width = 130,
                Anchor = AnchorStyles.Left
            };
            var localConnectionApplyButton = new Button
            {
                Text = "套用本機連線設定",
                Width = 160,
                Height = 28,
                Anchor = AnchorStyles.Right
            };
            var localConnectionNote = new Label
            {
                AutoSize = true,
                Text = "只保存程式監聽位址，不會修改 Windows 網卡 IP。",
                ForeColor = Color.FromArgb(92, 101, 116),
                Anchor = AnchorStyles.Left
            };
            var allowConnectionsCheckBox = new CheckBox
            {
                AutoSize = true,
                Text = "允許總控端連線",
                Checked = cameraDeviceSettings != null && cameraDeviceSettings.AllowConnections,
                Anchor = AnchorStyles.Left
            };
            var requireCommandAuthenticationCheckBox = new CheckBox
            {
                AutoSize = true,
                Text = "要求命令／結果回執驗證（兩端金鑰相同）",
                Checked = cameraDeviceSettings != null &&
                    cameraDeviceSettings.RequireAuthenticatedCommands,
                Anchor = AnchorStyles.Left
            };
            var remoteCommandSecretTextBox = new TextBox
            {
                Dock = DockStyle.Fill,
                MaxLength = 256,
                UseSystemPasswordChar = true,
                Text = cameraDeviceSettings == null
                    ? string.Empty
                    : cameraDeviceSettings.RemoteCommandSecret ?? string.Empty,
                Enabled = requireCommandAuthenticationCheckBox.Checked
            };
            requireCommandAuthenticationCheckBox.CheckedChanged += delegate
            {
                remoteCommandSecretTextBox.Enabled = requireCommandAuthenticationCheckBox.Checked;
            };
            localConnectionLayout.Controls.Add(CreateCameraPrecisionLabel("本機監聽 IP"), 0, 0);
            localConnectionLayout.Controls.Add(listenIpComboBox, 1, 0);
            localConnectionLayout.Controls.Add(CreateCameraPrecisionLabel("監聽埠"), 0, 1);
            localConnectionLayout.Controls.Add(listenPortBox, 1, 1);
            localConnectionLayout.Controls.Add(localConnectionApplyButton, 1, 2);
            localConnectionLayout.Controls.Add(localConnectionNote, 0, 3);
            localConnectionLayout.SetColumnSpan(localConnectionNote, 2);
            localConnectionLayout.Controls.Add(allowConnectionsCheckBox, 0, 4);
            localConnectionLayout.SetColumnSpan(allowConnectionsCheckBox, 2);
            localConnectionLayout.Controls.Add(requireCommandAuthenticationCheckBox, 0, 5);
            localConnectionLayout.SetColumnSpan(requireCommandAuthenticationCheckBox, 2);
            localConnectionLayout.Controls.Add(CreateCameraPrecisionLabel("命令驗證金鑰"), 0, 6);
            localConnectionLayout.Controls.Add(remoteCommandSecretTextBox, 1, 6);
            connectionSettingsGroup.Controls.Add(localConnectionLayout);
            var stationIdentityGroup = new GroupBox
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Left = 0,
                Top = 608,
                Width = 480,
                Height = 94,
                Text = "站點識別",
                Padding = new Padding(10)
            };
            var stationIdentityLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 2,
                Padding = new Padding(4)
            };
            stationIdentityLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35F));
            stationIdentityLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65F));
            stationIdentityLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            stationIdentityLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            var softwareIdComboBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 120,
                Anchor = AnchorStyles.Left
            };
            for (int softwareId = 1; softwareId <= 10; softwareId++)
            {
                softwareIdComboBox.Items.Add(softwareId.ToString(CultureInfo.InvariantCulture));
            }
            int selectedSoftwareId = cameraDeviceSettings == null
                ? 1
                : Math.Max(1, Math.Min(10, cameraDeviceSettings.SoftwareId));
            softwareIdComboBox.SelectedIndex = selectedSoftwareId - 1;
            var softwareIdApplyButton = new Button
            {
                Text = "套用軟體 ID",
                Width = 128,
                Height = 28,
                Anchor = AnchorStyles.Right
            };
            stationIdentityLayout.Controls.Add(CreateCameraPrecisionLabel("軟體 ID (1-10)"), 0, 0);
            stationIdentityLayout.Controls.Add(softwareIdComboBox, 1, 0);
            stationIdentityLayout.Controls.Add(softwareIdApplyButton, 1, 1);
            stationIdentityGroup.Controls.Add(stationIdentityLayout);

            var historyRecordGroup = new GroupBox
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Left = 496,
                Top = 0,
                Width = 480,
                Height = 126,
                Text = "歷史紀錄",
                Padding = new Padding(10)
            };
            var historyRecordLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 3,
                Padding = new Padding(4)
            };
            historyRecordLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 76F));
            historyRecordLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24F));
            historyRecordLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            historyRecordLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            historyRecordLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            var recordResultReviewCheckBox = new CheckBox
            {
                AutoSize = true,
                Text = "參數結果確認執行完成後，新增一筆歷史資料",
                Checked = cameraDeviceSettings != null && cameraDeviceSettings.RecordResultReviewRuns,
                Anchor = AnchorStyles.Left
            };
            var keepResultReviewImagesCheckBox = new CheckBox
            {
                AutoSize = true,
                Text = "保留參數結果確認的圖片",
                Checked = cameraDeviceSettings == null || cameraDeviceSettings.KeepResultReviewImages,
                Anchor = AnchorStyles.Left
            };
            var historyRecordApplyButton = new Button
            {
                Text = "套用",
                Width = 84,
                Height = 28,
                Anchor = AnchorStyles.Right
            };
            historyRecordLayout.Controls.Add(recordResultReviewCheckBox, 0, 0);
            historyRecordLayout.SetColumnSpan(recordResultReviewCheckBox, 2);
            historyRecordLayout.Controls.Add(keepResultReviewImagesCheckBox, 0, 1);
            historyRecordLayout.SetColumnSpan(keepResultReviewImagesCheckBox, 2);
            historyRecordLayout.Controls.Add(historyRecordApplyButton, 1, 2);
            historyRecordGroup.Controls.Add(historyRecordLayout);

            var imageSpecificationGroup = new GroupBox
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Left = 496,
                Top = 136,
                Width = 480,
                Height = 150,
                Text = "合格影像規格",
                Padding = new Padding(10)
            };
            var imageSpecificationLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 4,
                Padding = new Padding(4)
            };
            imageSpecificationLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));
            imageSpecificationLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58F));
            imageSpecificationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            imageSpecificationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            imageSpecificationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            imageSpecificationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            var limitImageYHeightCheckBox = new CheckBox
            {
                AutoSize = true,
                Text = "是否限制影像條件",
                Checked = cameraDeviceSettings != null && cameraDeviceSettings.LimitImageYHeightEnabled,
                Anchor = AnchorStyles.Left
            };
            var requiredImageYHeightTextBox = new TextBox
            {
                Dock = DockStyle.Fill,
                MaxLength = 10,
                Text = cameraDeviceSettings == null || cameraDeviceSettings.RequiredImageYHeight <= 0
                    ? string.Empty
                    : cameraDeviceSettings.RequiredImageYHeight.ToString(CultureInfo.InvariantCulture),
                Enabled = limitImageYHeightCheckBox.Checked
            };
            var imageSpecificationApplyButton = new Button
            {
                Text = "套用",
                Width = 84,
                Height = 28,
                Anchor = AnchorStyles.Right
            };
            var imageSpecificationNote = new Label
            {
                AutoSize = true,
                Text = "高度不符時略過檢測，仍建立待確認歷史紀錄。",
                ForeColor = Color.FromArgb(92, 101, 116),
                Anchor = AnchorStyles.Left
            };
            imageSpecificationLayout.Controls.Add(limitImageYHeightCheckBox, 0, 0);
            imageSpecificationLayout.SetColumnSpan(limitImageYHeightCheckBox, 2);
            imageSpecificationLayout.Controls.Add(CreateCameraPrecisionLabel("Y 高度 (pixel，須相等)"), 0, 1);
            imageSpecificationLayout.Controls.Add(requiredImageYHeightTextBox, 1, 1);
            imageSpecificationLayout.Controls.Add(imageSpecificationApplyButton, 1, 2);
            imageSpecificationLayout.Controls.Add(imageSpecificationNote, 0, 3);
            imageSpecificationLayout.SetColumnSpan(imageSpecificationNote, 2);
            imageSpecificationGroup.Controls.Add(imageSpecificationLayout);
            limitImageYHeightCheckBox.CheckedChanged += delegate
            {
                requiredImageYHeightTextBox.Enabled = limitImageYHeightCheckBox.Checked;
            };

            var processingResourcesGroup = new GroupBox
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Left = 496,
                Top = 296,
                Width = 480,
                Height = 126,
                Text = "影像處理資源",
                Padding = new Padding(10)
            };
            var processingResourcesLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 3,
                Padding = new Padding(4)
            };
            processingResourcesLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56F));
            processingResourcesLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44F));
            processingResourcesLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            processingResourcesLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            processingResourcesLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            var maxProcessingWorkersBox = new NumericUpDown
            {
                Minimum = 0,
                Maximum = 32,
                Value = cameraDeviceSettings == null
                    ? 0
                    : Math.Max(0, Math.Min(32, cameraDeviceSettings.MaxProcessingWorkers)),
                Width = 110,
                Anchor = AnchorStyles.Left
            };
            var processingResourcesNote = new Label
            {
                AutoSize = true,
                Text = "0 = 自動（最多 8 個工作）；增加上限會提高記憶體使用量。",
                ForeColor = Color.FromArgb(92, 101, 116),
                Anchor = AnchorStyles.Left
            };
            var processingResourcesApplyButton = new Button
            {
                Text = "套用",
                Width = 84,
                Height = 28,
                Anchor = AnchorStyles.Right
            };
            processingResourcesLayout.Controls.Add(
                CreateCameraPrecisionLabel("最大並行工作數 (0-32)"), 0, 0);
            processingResourcesLayout.Controls.Add(maxProcessingWorkersBox, 1, 0);
            processingResourcesLayout.Controls.Add(processingResourcesNote, 0, 1);
            processingResourcesLayout.SetColumnSpan(processingResourcesNote, 2);
            processingResourcesLayout.Controls.Add(processingResourcesApplyButton, 1, 2);
            processingResourcesGroup.Controls.Add(processingResourcesLayout);

            var visionAutoGroup = CreateVisionAutoSdkDirectoryGroup();
            visionAutoGroup.Top = processingResourcesGroup.Bottom + 10;

            var pathLabel = new Label
            {
                AutoSize = true,
                Text = "設定檔：config/device-settings.ini",
                ForeColor = Color.FromArgb(92, 101, 116),
                Padding = new Padding(0, 4, 0, 0)
            };
            var container = new Panel { Dock = DockStyle.Top, Height = 820, AutoScroll = true };
            container.Controls.Add(cameraPrecisionGroup);
            container.Controls.Add(programNameGroup);
            container.Controls.Add(connectionSettingsGroup);
            container.Controls.Add(stationIdentityGroup);
            container.Controls.Add(historyRecordGroup);
            container.Controls.Add(imageSpecificationGroup);
            container.Controls.Add(processingResourcesGroup);
            container.Controls.Add(visionAutoGroup);
            container.Controls.Add(pathLabel);
            Action updateGroupWidth = delegate
            {
                int availableWidth = container.ClientSize.Width;
                if (availableWidth > 0)
                {
                    int groupWidth = Math.Min(480, Math.Max(410, (availableWidth - 16) / 2));
                    cameraPrecisionGroup.Width = groupWidth;
                    programNameGroup.Width = groupWidth;
                    connectionSettingsGroup.Width = groupWidth;
                    stationIdentityGroup.Width = groupWidth;
                    historyRecordGroup.Width = groupWidth;
                    imageSpecificationGroup.Width = groupWidth;
                    processingResourcesGroup.Width = groupWidth;
                    visionAutoGroup.Width = groupWidth;
                    historyRecordGroup.Left = groupWidth + 16;
                    imageSpecificationGroup.Left = groupWidth + 16;
                    processingResourcesGroup.Left = groupWidth + 16;
                    visionAutoGroup.Left = groupWidth + 16;
                }
                pathLabel.Location = new Point(4,
                    Math.Max(stationIdentityGroup.Bottom, imageSpecificationGroup.Bottom) + 2);
            };
            container.Resize += delegate { updateGroupWidth(); };
            updateGroupWidth();

            precisionApplyButton.Click += delegate
            {
                CameraDeviceSettings updated = CreateCameraDeviceSettingsCopy();
                updated.XMillimetersPerPixel = Decimal.ToDouble(xPrecisionBox.Value);
                updated.YMillimetersPerPixel = Decimal.ToDouble(yPrecisionBox.Value);
                updated.MillimeterConversionEnabled = conversionEnabled.Checked;
                string error = GetMillimeterCalibrationError(updated.XMillimetersPerPixel, updated.YMillimetersPerPixel);
                if (updated.MillimeterConversionEnabled && error != null)
                {
                    MessageBox.Show(this, error, "全域設定", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                try
                {
                    SaveCameraDeviceSettings(updated);
                    statusLabel.Text = "已套用全域攝影機精度：X " +
                        updated.XMillimetersPerPixel.ToString("0.######", CultureInfo.InvariantCulture) +
                        "、Y " +
                        updated.YMillimetersPerPixel.ToString("0.######", CultureInfo.InvariantCulture) +
                        " mm/pixel；尺寸量測以 " +
                        (updated.MillimeterConversionEnabled ? "mm" : "pixel") + " 計算";
                }
                catch (Exception exception)
                {
                    MessageBox.Show(
                        this,
                        "無法保存全域攝影機設定：" + exception.Message,
                        "全域設定",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            };

            localConnectionApplyButton.Click += delegate
            {
                IPAddress parsedAddress;
                if (!IPAddress.TryParse(listenIpComboBox.Text.Trim(), out parsedAddress) ||
                    parsedAddress.AddressFamily != AddressFamily.InterNetwork)
                {
                    MessageBox.Show(
                        this,
                        "請輸入有效的 IPv4 位址，例如 192.168.1.20，或使用 0.0.0.0 監聽所有網卡。",
                        "本機連線設定",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                CameraDeviceSettings updated = CreateCameraDeviceSettingsCopy();
                updated.ListenIpAddress = parsedAddress.ToString();
                updated.ListenPort = Decimal.ToInt32(listenPortBox.Value);
                updated.AllowConnections = allowConnectionsCheckBox.Checked;
                updated.RequireAuthenticatedCommands =
                    requireCommandAuthenticationCheckBox.Checked;
                updated.RemoteCommandSecret = remoteCommandSecretTextBox.Text.Trim();
                if (updated.RequireAuthenticatedCommands &&
                    (updated.RemoteCommandSecret.Length < 16 ||
                     updated.RemoteCommandSecret.Any(char.IsWhiteSpace)))
                {
                    MessageBox.Show(this,
                        "啟用命令驗證時，請設定至少 16 個字元且不含空白的金鑰，並在總控端對應站點輸入相同金鑰。",
                        "本機連線設定", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                try
                {
                    SaveCameraDeviceSettings(updated);
                    statusLabel.Text = "已保存本機監聽端點：" + updated.ListenIpAddress + ":" +
                        updated.ListenPort.ToString(CultureInfo.InvariantCulture) +
                        (updated.AllowConnections ? "（已允許總控端連線）" : "（總控端連線已停用）");
                }
                catch (Exception exception)
                {
                    MessageBox.Show(
                        this,
                        "無法保存本機連線設定：" + exception.Message,
                        "全域設定",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            };

            programNameApplyButton.Click += delegate
            {
                CameraDeviceSettings updated = CreateCameraDeviceSettingsCopy();
                updated.ProgramName = (programNameTextBox.Text ?? string.Empty).Trim();
                try
                {
                    SaveCameraDeviceSettings(updated);
                    statusLabel.Text = string.IsNullOrWhiteSpace(updated.ProgramName)
                        ? "已清除自訂取像程式名稱，使用預設名稱"
                        : "已套用取像程式名稱：" + updated.ProgramName;
                }
                catch (Exception exception)
                {
                    MessageBox.Show(
                        this,
                        "無法保存取像程式名稱：" + exception.Message,
                        "全域設定",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            };

            softwareIdApplyButton.Click += delegate
            {
                CameraDeviceSettings updated = CreateCameraDeviceSettingsCopy();
                updated.SoftwareId = softwareIdComboBox.SelectedIndex + 1;
                try
                {
                    SaveCameraDeviceSettings(updated);
                    statusLabel.Text = "已套用站點軟體 ID：" +
                        updated.SoftwareId.ToString(CultureInfo.InvariantCulture);
                }
                catch (Exception exception)
                {
                    MessageBox.Show(
                        this,
                        "無法保存軟體 ID：" + exception.Message,
                        "全域設定",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            };

            historyRecordApplyButton.Click += delegate
            {
                CameraDeviceSettings updated = CreateCameraDeviceSettingsCopy();
                updated.RecordResultReviewRuns = recordResultReviewCheckBox.Checked;
                updated.KeepResultReviewImages = keepResultReviewImagesCheckBox.Checked;
                try
                {
                    SaveCameraDeviceSettings(updated);
                    string historyStatus = updated.RecordResultReviewRuns
                        ? "已套用歷史紀錄設定：手動執行確認完成後會新增一筆歷史資料"
                        : "已套用歷史紀錄設定：手動執行確認不新增歷史資料";
                    statusLabel.Text = historyStatus + (updated.KeepResultReviewImages
                        ? "；保留參數結果確認圖片"
                        : "；不另存參數結果確認圖片");
                }
                catch (Exception exception)
                {
                    MessageBox.Show(
                        this,
                        "無法保存歷史紀錄設定：" + exception.Message,
                        "全域設定",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            };

            imageSpecificationApplyButton.Click += delegate
            {
                int requiredHeight = 0;
                if (limitImageYHeightCheckBox.Checked &&
                    (!int.TryParse(requiredImageYHeightTextBox.Text.Trim(), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out requiredHeight) || requiredHeight <= 0))
                {
                    MessageBox.Show(
                        this,
                        "啟用影像尺寸限制時，請輸入大於 0 的 Y 高度像素整數。",
                        "合格影像規格",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    requiredImageYHeightTextBox.Focus();
                    return;
                }

                if (!limitImageYHeightCheckBox.Checked)
                {
                    int.TryParse(requiredImageYHeightTextBox.Text.Trim(), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out requiredHeight);
                    requiredHeight = Math.Max(0, requiredHeight);
                }

                CameraDeviceSettings updated = CreateCameraDeviceSettingsCopy();
                updated.LimitImageYHeightEnabled = limitImageYHeightCheckBox.Checked;
                updated.RequiredImageYHeight = requiredHeight;
                try
                {
                    SaveCameraDeviceSettings(updated);
                    statusLabel.Text = updated.LimitImageYHeightEnabled
                        ? "已套用合格影像規格：Y 高度必須等於 " +
                            updated.RequiredImageYHeight.ToString(CultureInfo.InvariantCulture) + " pixel；不符影像略過檢測並記錄歷史"
                        : "已套用合格影像規格：未限制影像 Y 高度";
                }
                catch (Exception exception)
                {
                    MessageBox.Show(
                        this,
                        "無法保存合格影像規格：" + exception.Message,
                        "全域設定",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            };
            processingResourcesApplyButton.Click += delegate
            {
                CameraDeviceSettings updated = CreateCameraDeviceSettingsCopy();
                updated.MaxProcessingWorkers = Decimal.ToInt32(maxProcessingWorkersBox.Value);
                try
                {
                    SaveCameraDeviceSettings(updated);
                    statusLabel.Text = "已套用影像處理併發上限：" +
                        InspectionParallelism.WorkerLimit.ToString(CultureInfo.InvariantCulture) +
                        " 個工作；變更會套用於後續運算。";
                }
                catch (Exception exception)
                {
                    MessageBox.Show(this, "無法保存影像處理資源設定：" + exception.Message,
                        "全域設定", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            return container;
        }

        private GroupBox CreateVisionAutoSdkDirectoryGroup()
        {
            var group = new GroupBox { Text = "VisionAuto SDK（參考 DLL 資料夾）", Width = 480, Height = 136, Padding = new Padding(10) };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            var folderBox = new TextBox { Dock = DockStyle.Fill, Text = cameraDeviceSettings?.VisionAutoSdkDirectory ?? string.Empty };
            var browse = new Button { Text = "瀏覽…", Dock = DockStyle.Fill };
            var apply = new Button { Text = "套用", Dock = DockStyle.Fill };
            var hint = new Label { Dock = DockStyle.Fill, Text = "選擇含 VisionAuto.Sdk.dll 的完整 SDK 資料夾。留白使用環境變數或預設目錄。" };
            layout.Controls.Add(folderBox, 0, 0);
            layout.Controls.Add(browse, 1, 0);
            layout.Controls.Add(hint, 0, 1);
            layout.SetColumnSpan(hint, 2);
            layout.Controls.Add(apply, 1, 2);
            group.Controls.Add(layout);

            browse.Click += delegate
            {
                using (var dialog = new FolderBrowserDialog { Description = "選取 VisionAuto SDK 的 DLL 資料夾", ShowNewFolderButton = false })
                {
                    if (Directory.Exists(folderBox.Text)) dialog.SelectedPath = folderBox.Text;
                    if (dialog.ShowDialog(this) == DialogResult.OK) folderBox.Text = dialog.SelectedPath;
                }
            };
            apply.Click += delegate
            {
                try
                {
                    string folder = folderBox.Text.Trim().Trim('"');
                    if (folder.Length > 0)
                    {
                        folder = VisionAutoSession.ResolveSdkDirectory(folder);
                        if (!File.Exists(Path.Combine(folder, "VisionAuto.Sdk.dll")))
                            throw new FileNotFoundException("指定的資料夾中找不到 VisionAuto.Sdk.dll：" + folder);
                    }
                    var updated = CreateCameraDeviceSettingsCopy();
                    updated.VisionAutoSdkDirectory = folder;
                    SaveCameraDeviceSettings(updated);
                    folderBox.Text = folder;
                    statusLabel.Text = "已套用 VisionAuto SDK 資料夾。下次載入 Recipe 或檢測時生效。";
                }
                catch (Exception error)
                {
                    MessageBox.Show(this, error.Message, "VisionAuto SDK 資料夾", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            return group;
        }

        private Control CreateConnectionControllerSettingsPanel()
        {
            if (connectionControllerSettings == null)
            {
                connectionControllerSettings = new ConnectionControllerSettings();
            }

            var container = new Panel { Dock = DockStyle.Top, Height = 660 };
            var descriptionLabel = new Label
            {
                AutoSize = false,
                Location = new Point(4, 2),
                Height = 38,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Text = "總控端會依站點 IP 與埠號主動連線；「是否監控攝影機」是站點連線與狀態監控的總開關。"
            };
            var behaviorGroup = new GroupBox
            {
                Text = "連線行為",
                Location = new Point(0, 42),
                Size = new Size(900, 190),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Padding = new Padding(10)
            };
            var behaviorLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 4,
                Padding = new Padding(4)
            };
            behaviorLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28F));
            behaviorLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22F));
            behaviorLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28F));
            behaviorLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22F));
            behaviorLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            behaviorLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            behaviorLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            behaviorLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));

            var monitorCameraCheckBox = new CheckBox
            {
                AutoSize = true,
                Text = "是否監控攝影機",
                Checked = connectionControllerSettings.MonitorCamera,
                Anchor = AnchorStyles.Left
            };
            var connectWhenOpenedCheckBox = new CheckBox
            {
                AutoSize = true,
                Text = "進入總控頁面時自動連線",
                Checked = connectionControllerSettings.ConnectWhenOpened,
                Anchor = AnchorStyles.Left
            };
            var autoReconnectCheckBox = new CheckBox
            {
                AutoSize = true,
                Text = "斷線後自動重連",
                Checked = connectionControllerSettings.AutoReconnect,
                Anchor = AnchorStyles.Left
            };
            Action updateMonitorDependentControls = delegate
            {
                connectWhenOpenedCheckBox.Enabled = monitorCameraCheckBox.Checked;
                autoReconnectCheckBox.Enabled = monitorCameraCheckBox.Checked;
            };
            monitorCameraCheckBox.CheckedChanged += delegate
            {
                updateMonitorDependentControls();
            };
            updateMonitorDependentControls();
            NumericUpDown connectTimeoutBox = CreateControllerIntegerInput(
                connectionControllerSettings.ConnectTimeoutSeconds, 1, 60);
            NumericUpDown reconnectIntervalBox = CreateControllerIntegerInput(
                connectionControllerSettings.ReconnectIntervalSeconds, 1, 300);
            NumericUpDown heartbeatTimeoutBox = CreateControllerIntegerInput(
                connectionControllerSettings.HeartbeatTimeoutSeconds, 3, 300);
            behaviorLayout.Controls.Add(monitorCameraCheckBox, 0, 0);
            behaviorLayout.SetColumnSpan(monitorCameraCheckBox, 4);
            behaviorLayout.Controls.Add(connectWhenOpenedCheckBox, 0, 1);
            behaviorLayout.SetColumnSpan(connectWhenOpenedCheckBox, 2);
            behaviorLayout.Controls.Add(autoReconnectCheckBox, 2, 1);
            behaviorLayout.SetColumnSpan(autoReconnectCheckBox, 2);
            behaviorLayout.Controls.Add(CreateCameraPrecisionLabel("連線逾時 (秒)"), 0, 2);
            behaviorLayout.Controls.Add(connectTimeoutBox, 1, 2);
            behaviorLayout.Controls.Add(CreateCameraPrecisionLabel("重連間隔 (秒)"), 2, 2);
            behaviorLayout.Controls.Add(reconnectIntervalBox, 3, 2);
            behaviorLayout.Controls.Add(CreateCameraPrecisionLabel("心跳逾時 (秒)"), 0, 3);
            behaviorLayout.Controls.Add(heartbeatTimeoutBox, 1, 3);
            behaviorGroup.Controls.Add(behaviorLayout);

            var stationsGroup = new GroupBox
            {
                Text = "被控站點 (最多 10 個；ID 不可重複)",
                Location = new Point(0, 240),
                Size = new Size(900, 354),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Padding = new Padding(8)
            };
            var stationContentLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(2)
            };
            stationContentLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            stationContentLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            stationContentLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            var stationGrid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                ColumnHeadersHeight = 30,
                MultiSelect = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect
            };
            stationGrid.Columns.Add(new DataGridViewCheckBoxColumn
            {
                Name = "Enabled",
                HeaderText = "啟用",
                FillWeight = 45,
                MinimumWidth = 52
            });
            var stationIdColumn = new DataGridViewComboBoxColumn
            {
                Name = "SoftwareId",
                HeaderText = "站點 ID",
                FillWeight = 55,
                MinimumWidth = 72,
                FlatStyle = FlatStyle.Flat
            };
            for (int softwareId = 1; softwareId <= 10; softwareId++)
            {
                stationIdColumn.Items.Add(softwareId);
            }
            stationGrid.Columns.Add(stationIdColumn);
            stationGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Name",
                HeaderText = "站點名稱",
                FillWeight = 120,
                MinimumWidth = 110
            });
            stationGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "IpAddress",
                HeaderText = "被控站 IP",
                FillWeight = 120,
                MinimumWidth = 130
            });
            stationGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Port",
                HeaderText = "通訊埠",
                FillWeight = 60,
                MinimumWidth = 75
            });
            stationGrid.DataError += delegate(object sender, DataGridViewDataErrorEventArgs e)
            {
                e.ThrowException = false;
            };
            foreach (ConnectionControllerStation station in connectionControllerSettings.Stations)
            {
                AddConnectionControllerStationRow(stationGrid, station);
            }

            var stationActions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false
            };
            var addStationButton = new Button { Text = "新增站點", Width = 100, Height = 28 };
            var removeStationButton = new Button { Text = "移除站點", Width = 100, Height = 28 };
            var stationSecretEditor = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(2, 4, 2, 0)
            };
            stationSecretEditor.Controls.Add(new Label
            {
                AutoSize = true,
                Text = "選取站點金鑰（須與被控端相同）",
                Padding = new Padding(0, 5, 4, 0)
            });
            var stationCommandSecretTextBox = new TextBox
            {
                Width = 260,
                MaxLength = 256,
                UseSystemPasswordChar = true
            };
            var showStationCommandSecretCheckBox = new CheckBox
            {
                AutoSize = true,
                Text = "顯示",
                Padding = new Padding(4, 5, 0, 0)
            };
            stationSecretEditor.Controls.Add(stationCommandSecretTextBox);
            stationSecretEditor.Controls.Add(showStationCommandSecretCheckBox);
            bool loadingStationCommandSecret = false;
            int selectedSecretRowIndex = -1;
            stationCommandSecretTextBox.TextChanged += delegate
            {
                if (loadingStationCommandSecret || selectedSecretRowIndex < 0 ||
                    selectedSecretRowIndex >= stationGrid.Rows.Count)
                {
                    return;
                }
                stationGrid.Rows[selectedSecretRowIndex].Tag = stationCommandSecretTextBox.Text;
            };
            stationGrid.SelectionChanged += delegate
            {
                if (selectedSecretRowIndex >= 0 && selectedSecretRowIndex < stationGrid.Rows.Count)
                {
                    stationGrid.Rows[selectedSecretRowIndex].Tag = stationCommandSecretTextBox.Text;
                }
                selectedSecretRowIndex = stationGrid.SelectedRows.Count == 0
                    ? -1
                    : stationGrid.SelectedRows[0].Index;
                loadingStationCommandSecret = true;
                stationCommandSecretTextBox.Text = selectedSecretRowIndex < 0
                    ? string.Empty
                    : Convert.ToString(stationGrid.Rows[selectedSecretRowIndex].Tag) ?? string.Empty;
                stationCommandSecretTextBox.Enabled = selectedSecretRowIndex >= 0;
                loadingStationCommandSecret = false;
            };
            showStationCommandSecretCheckBox.CheckedChanged += delegate
            {
                stationCommandSecretTextBox.UseSystemPasswordChar =
                    !showStationCommandSecretCheckBox.Checked;
            };
            stationCommandSecretTextBox.Enabled = false;
            stationActions.Controls.Add(removeStationButton);
            stationActions.Controls.Add(addStationButton);
            stationContentLayout.Controls.Add(stationGrid, 0, 0);
            stationContentLayout.Controls.Add(stationActions, 0, 1);
            stationContentLayout.Controls.Add(stationSecretEditor, 0, 2);
            stationsGroup.Controls.Add(stationContentLayout);

            var settingsStatusLabel = new Label
            {
                AutoSize = false,
                Location = new Point(4, 608),
                Size = new Size(560, 30),
                Anchor = AnchorStyles.Left | AnchorStyles.Bottom
            };
            var saveControllerSettingsButton = new Button
            {
                Text = "保存連線總控參數",
                Location = new Point(680, 606),
                Size = new Size(180, 30),
                Anchor = AnchorStyles.Right | AnchorStyles.Bottom
            };

            container.Controls.Add(descriptionLabel);
            container.Controls.Add(behaviorGroup);
            container.Controls.Add(stationsGroup);
            container.Controls.Add(settingsStatusLabel);
            container.Controls.Add(saveControllerSettingsButton);
            Action updateWidths = delegate
            {
                int width = Math.Max(500, container.ClientSize.Width - 8);
                behaviorGroup.Width = width;
                stationsGroup.Width = width;
                saveControllerSettingsButton.Left = Math.Max(4, width - saveControllerSettingsButton.Width);
                settingsStatusLabel.Width = Math.Max(100, saveControllerSettingsButton.Left - 16);
                descriptionLabel.Width = width;
            };
            container.Resize += delegate { updateWidths(); };
            updateWidths();

            addStationButton.Click += delegate
            {
                if (stationGrid.Rows.Count >= 10)
                {
                    MessageBox.Show(this, "最多可設定 10 個被控站點。", "連線總控參數",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                int nextId = FindAvailableControllerStationId(stationGrid);
                if (nextId < 1)
                {
                    MessageBox.Show(this, "1-10 的站點 ID 已用完，請先移除或修改既有站點。", "連線總控參數",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                int rowIndex = stationGrid.Rows.Add(false, nextId, "站點 " + nextId, string.Empty, "5000");
                stationGrid.Rows[rowIndex].Tag = string.Empty;
                stationGrid.ClearSelection();
                stationGrid.Rows[rowIndex].Selected = true;
            };
            removeStationButton.Click += delegate
            {
                if (stationGrid.SelectedRows.Count > 0)
                {
                    if (selectedSecretRowIndex >= 0 && selectedSecretRowIndex < stationGrid.Rows.Count)
                    {
                        stationGrid.Rows[selectedSecretRowIndex].Tag = stationCommandSecretTextBox.Text;
                    }
                    selectedSecretRowIndex = -1;
                    loadingStationCommandSecret = true;
                    stationCommandSecretTextBox.Text = string.Empty;
                    stationCommandSecretTextBox.Enabled = false;
                    loadingStationCommandSecret = false;
                    stationGrid.Rows.Remove(stationGrid.SelectedRows[0]);
                }
            };
            saveControllerSettingsButton.Click += delegate
            {
                stationGrid.EndEdit();
                if (selectedSecretRowIndex >= 0 && selectedSecretRowIndex < stationGrid.Rows.Count)
                {
                    stationGrid.Rows[selectedSecretRowIndex].Tag = stationCommandSecretTextBox.Text;
                }
                if (stationGrid.Rows.Count > 10)
                {
                    ShowControllerSettingsValidationError("最多只能設定 10 個被控站點。");
                    return;
                }

                var updated = new ConnectionControllerSettings
                {
                    MonitorCamera = monitorCameraCheckBox.Checked,
                    ConnectWhenOpened = connectWhenOpenedCheckBox.Checked,
                    AutoReconnect = autoReconnectCheckBox.Checked,
                    ConnectTimeoutSeconds = Decimal.ToInt32(connectTimeoutBox.Value),
                    ReconnectIntervalSeconds = Decimal.ToInt32(reconnectIntervalBox.Value),
                    HeartbeatTimeoutSeconds = Decimal.ToInt32(heartbeatTimeoutBox.Value)
                };
                var configuredIds = new HashSet<int>();
                var endpoints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int rowIndex = 0; rowIndex < stationGrid.Rows.Count; rowIndex++)
                {
                    DataGridViewRow row = stationGrid.Rows[rowIndex];
                    bool enabled = Convert.ToBoolean(row.Cells["Enabled"].Value ?? false);
                    int id;
                    if (!int.TryParse(Convert.ToString(row.Cells["SoftwareId"].Value, CultureInfo.InvariantCulture),
                        NumberStyles.Integer, CultureInfo.InvariantCulture, out id) || id < 1 || id > 10)
                    {
                        ShowControllerSettingsValidationError("每個站點都必須指定 1-10 的站點 ID。");
                        return;
                    }
                    if (!configuredIds.Add(id))
                    {
                        ShowControllerSettingsValidationError("被控站點 ID 不可重複：" + id + "。");
                        return;
                    }

                    string name = Convert.ToString(row.Cells["Name"].Value) ?? string.Empty;
                    string ipText = (Convert.ToString(row.Cells["IpAddress"].Value) ?? string.Empty).Trim();
                    int port;
                    if (!int.TryParse(Convert.ToString(row.Cells["Port"].Value), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out port))
                    {
                        ShowControllerSettingsValidationError("站點「" + id + "」的通訊埠必須是數字。");
                        return;
                    }
                    string commandSecret = (Convert.ToString(row.Tag) ?? string.Empty).Trim();
                    if (enabled && commandSecret.Length > 0 &&
                        (commandSecret.Length < 16 || commandSecret.Any(char.IsWhiteSpace)))
                    {
                        ShowControllerSettingsValidationError(
                            "站點「" + id + "」的命令驗證金鑰若有設定，至少需要 16 個字元且不可含空白。");
                        return;
                    }
                    if (port < 1024 || port > 65535)
                    {
                        ShowControllerSettingsValidationError("站點「" + id + "」的通訊埠需介於 1024-65535。");
                        return;
                    }
                    if (enabled)
                    {
                        IPAddress ipAddress;
                        if (!IPAddress.TryParse(ipText, out ipAddress) ||
                            ipAddress.AddressFamily != AddressFamily.InterNetwork ||
                            ipAddress.Equals(IPAddress.Any))
                        {
                            ShowControllerSettingsValidationError("啟用中的站點「" + id + "」需填入有效的目標 IPv4 位址；127.0.0.1 可用於本機測試，0.0.0.0 不可作為目標位址。");
                            return;
                        }
                        string endpoint = ipAddress + ":" + port.ToString(CultureInfo.InvariantCulture);
                        if (!endpoints.Add(endpoint))
                        {
                            ShowControllerSettingsValidationError("被控站點 IP 與通訊埠不可重複：" + endpoint + "。");
                            return;
                        }
                        if (string.IsNullOrWhiteSpace(name))
                        {
                            name = "站點 " + id;
                        }
                    }
                    updated.Stations.Add(new ConnectionControllerStation
                    {
                        Enabled = enabled,
                        SoftwareId = id,
                        Name = name.Trim(),
                        IpAddress = ipText,
                        Port = port,
                        CommandSecret = commandSecret
                    });
                }

                try
                {
                    ConnectionControllerSettings previousSettings = connectionControllerSettings;
                    connectionControllerSettingsService.Save(updated);
                    connectionControllerSettings = updated;
                    if (inspectionTcpTransport != null)
                    {
                        foreach (ConnectionControllerStation previousStation in
                            previousSettings.Stations ?? new List<ConnectionControllerStation>())
                        {
                            if (previousStation == null)
                            {
                                continue;
                            }
                            ConnectionControllerStation nextStation = updated.Stations.FirstOrDefault(
                                station => station.SoftwareId == previousStation.SoftwareId);
                            if (nextStation == null || !nextStation.Enabled ||
                                !string.Equals(nextStation.IpAddress, previousStation.IpAddress,
                                    StringComparison.OrdinalIgnoreCase) ||
                                nextStation.Port != previousStation.Port)
                            {
                                inspectionTcpTransport.DisconnectStation(previousStation.SoftwareId);
                            }
                        }
                        inspectionTcpTransport.SetHeartbeatTimeout(updated.HeartbeatTimeoutSeconds);
                    }
                    if (connectionControllerReconnectTimer != null)
                    {
                        connectionControllerReconnectTimer.Interval =
                            Math.Max(1000, updated.ReconnectIntervalSeconds * 1000);
                    }
                    if (!updated.MonitorCamera)
                    {
                        connectionControllerConnectRequested = false;
                        if (connectionControllerReconnectTimer != null)
                        {
                            connectionControllerReconnectTimer.Stop();
                        }
                        foreach (ConnectionControllerStation station in
                            previousSettings.Stations ?? new List<ConnectionControllerStation>())
                        {
                            if (inspectionTcpTransport != null && station != null)
                            {
                                inspectionTcpTransport.DisconnectStation(station.SoftwareId);
                            }
                        }
                    }
                    else if (isConnectionControllerPanelActive)
                    {
                        if (updated.ConnectWhenOpened)
                        {
                            connectionControllerConnectRequested = true;
                        }
                        if (connectionControllerReconnectTimer != null)
                        {
                            connectionControllerReconnectTimer.Start();
                            if (updated.ConnectWhenOpened)
                            {
                                ConnectionControllerReconnectTimer_Tick(this, EventArgs.Empty);
                            }
                        }
                    }
                    UpdateConnectionControllerMonitoringControls();
                    RefreshConnectionControllerCards();
                    settingsStatusLabel.Text = updated.MonitorCamera
                        ? "參數已保存。"
                        : "參數已保存；攝影機監控已停用，站點連線已中斷。";
                    statusLabel.Text = "已保存連線總控參數。";
                }
                catch (Exception exception)
                {
                    MessageBox.Show(this, "無法保存連線總控參數：" + exception.Message,
                        "全域設定", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            return container;
        }

        private void ShowControllerSettingsValidationError(string message)
        {
            MessageBox.Show(this, message, "連線總控參數", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private int FindAvailableControllerStationId(DataGridView stationGrid)
        {
            var usedIds = new HashSet<int>();
            for (int rowIndex = 0; rowIndex < stationGrid.Rows.Count; rowIndex++)
            {
                int id;
                if (int.TryParse(Convert.ToString(stationGrid.Rows[rowIndex].Cells["SoftwareId"].Value), out id))
                {
                    usedIds.Add(id);
                }
            }

            int localId = cameraDeviceSettings == null ? 1 : cameraDeviceSettings.SoftwareId;
            for (int id = 1; id <= 10; id++)
            {
                if (id != localId && !usedIds.Contains(id))
                {
                    return id;
                }
            }
            return -1;
        }

        private static void AddConnectionControllerStationRow(
            DataGridView stationGrid,
            ConnectionControllerStation station)
        {
            if (station == null)
            {
                return;
            }

            int id = Math.Max(1, Math.Min(10, station.SoftwareId));
            int port = Math.Max(1024, Math.Min(65535, station.Port));
            stationGrid.Rows.Add(
                station.Enabled,
                id,
                station.Name ?? string.Empty,
                station.IpAddress ?? string.Empty,
                port.ToString(CultureInfo.InvariantCulture));
            stationGrid.Rows[stationGrid.Rows.Count - 1].Tag = station.CommandSecret ?? string.Empty;
        }

        private static NumericUpDown CreateControllerIntegerInput(int value, int minimum, int maximum)
        {
            return new NumericUpDown
            {
                Minimum = minimum,
                Maximum = maximum,
                Value = Math.Max(minimum, Math.Min(maximum, value)),
                Width = 100,
                Anchor = AnchorStyles.Left
            };
        }

        private static void PopulateLocalIpv4Addresses(ComboBox comboBox)
        {
            comboBox.Items.Add("0.0.0.0");
            try
            {
                foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (networkInterface.OperationalStatus != OperationalStatus.Up ||
                        networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    {
                        continue;
                    }

                    foreach (UnicastIPAddressInformation addressInfo in networkInterface.GetIPProperties().UnicastAddresses)
                    {
                        IPAddress address = addressInfo.Address;
                        if (address.AddressFamily == AddressFamily.InterNetwork &&
                            !IPAddress.IsLoopback(address) && !comboBox.Items.Contains(address.ToString()))
                        {
                            comboBox.Items.Add(address.ToString());
                        }
                    }
                }
            }
            catch (NetworkInformationException)
            {
            }
        }

        private CameraDeviceSettings CreateCameraDeviceSettingsCopy()
        {
            return new CameraDeviceSettings
            {
                XMillimetersPerPixel = cameraDeviceSettings == null ? 0 : cameraDeviceSettings.XMillimetersPerPixel,
                YMillimetersPerPixel = cameraDeviceSettings == null ? 0 : cameraDeviceSettings.YMillimetersPerPixel,
                InvalidXScaleText = cameraDeviceSettings?.InvalidXScaleText,
                VisionAutoSdkDirectory = cameraDeviceSettings?.VisionAutoSdkDirectory ?? string.Empty,
                InvalidYScaleText = cameraDeviceSettings?.InvalidYScaleText,
                MillimeterConversionEnabled = cameraDeviceSettings != null && cameraDeviceSettings.MillimeterConversionEnabled,
                ProgramName = cameraDeviceSettings == null
                    ? string.Empty
                    : cameraDeviceSettings.ProgramName,
                SoftwareId = cameraDeviceSettings == null
                    ? 1
                    : cameraDeviceSettings.SoftwareId,
                ListenIpAddress = cameraDeviceSettings == null
                    ? "0.0.0.0"
                    : cameraDeviceSettings.ListenIpAddress,
                ListenPort = cameraDeviceSettings == null
                    ? 5000
                    : cameraDeviceSettings.ListenPort,
                AllowConnections = cameraDeviceSettings != null && cameraDeviceSettings.AllowConnections,
                MaxProcessingWorkers = cameraDeviceSettings == null
                    ? 0
                    : cameraDeviceSettings.MaxProcessingWorkers,
                RequireAuthenticatedCommands = cameraDeviceSettings != null &&
                    cameraDeviceSettings.RequireAuthenticatedCommands,
                RemoteCommandSecret = cameraDeviceSettings == null
                    ? string.Empty
                    : cameraDeviceSettings.RemoteCommandSecret ?? string.Empty,
                RecordResultReviewRuns = cameraDeviceSettings != null && cameraDeviceSettings.RecordResultReviewRuns,
                KeepResultReviewImages = cameraDeviceSettings == null || cameraDeviceSettings.KeepResultReviewImages,
                LimitImageYHeightEnabled = cameraDeviceSettings != null && cameraDeviceSettings.LimitImageYHeightEnabled,
                RequiredImageYHeight = cameraDeviceSettings == null ? 0 : cameraDeviceSettings.RequiredImageYHeight,
                LastSelectedRole = cameraDeviceSettings == null ||
                    string.IsNullOrWhiteSpace(cameraDeviceSettings.LastSelectedRole)
                    ? "Operator"
                    : cameraDeviceSettings.LastSelectedRole
            };
        }

        private void SaveCameraDeviceSettings(CameraDeviceSettings settings)
        {
            cameraDeviceSettingsIniService.Save(settings);
            if (!string.Equals(cameraDeviceSettings?.VisionAutoSdkDirectory, settings.VisionAutoSdkDirectory,
                StringComparison.OrdinalIgnoreCase))
            {
                visionAutoSdkDirectoryGeneration++;
                visionTrial = null;
            }
            cameraDeviceSettings = settings;
            InspectionParallelism.Configure(settings.MaxProcessingWorkers);
            ConfigureInspectionTcpListener(settings);
            UpdateProgramNameHeader();
        }

        private void UpdateProgramNameHeader()
        {
            if (projectLabel == null || topBarPanel == null)
            {
                return;
            }

            string programName = cameraDeviceSettings == null
                ? string.Empty
                : cameraDeviceSettings.ProgramName;
            projectLabel.Text = string.IsNullOrWhiteSpace(programName)
                ? "影像處理介面框架"
                : programName.Trim();
            projectLabel.AutoSize = false;
            projectLabel.AutoEllipsis = true;
            projectLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            projectLabel.TextAlign = ContentAlignment.MiddleLeft;
            projectLabel.Height = 20;
            projectLabel.Width = Math.Max(0, topBarPanel.ClientSize.Width - projectLabel.Left - 16);
        }

        private static Label CreateCameraPrecisionLabel(string text)
        {
            return new Label
            {
                Dock = DockStyle.Fill,
                Text = text,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };
        }

        private static NumericUpDown CreateCameraPrecisionInput(double value)
        {
            decimal numericValue = CameraDeviceSettings.IsValidScale(value) ? (decimal)Math.Min(1000.0, value) : 0;
            return new NumericUpDown
            {
                Dock = DockStyle.Left,
                Width = 220,
                Minimum = 0m,
                Maximum = 1000m,
                DecimalPlaces = 6,
                Increment = 0.000001m,
                Value = numericValue
            };
        }
    }
}
