using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using IntegratedImageProcessingApp.Controls;
using IntegratedImageProcessingApp.Services;

namespace IntegratedImageProcessingApp.Forms
{
    public partial class MainForm
    {
        private sealed class ObjectDetectionRoiGroupChoice
        {
            public ObjectDetectionRoiGroupChoice(string id, string displayName)
            {
                Id = id ?? string.Empty;
                DisplayName = displayName ?? string.Empty;
            }

            public string Id { get; private set; }

            public string DisplayName { get; private set; }

            public override string ToString()
            {
                return string.IsNullOrWhiteSpace(DisplayName)
                    ? "未命名 ROI 組"
                    : DisplayName;
            }
        }

        private sealed class ObjectDetectionRoiGroupMemberChoice
        {
            public ObjectDetectionRoiGroupMemberChoice(string roiId, string text)
            {
                RoiId = roiId ?? string.Empty;
                Text = text;
            }

            public string RoiId { get; private set; }

            public string Text { get; private set; }

            public override string ToString()
            {
                return Text;
            }
        }

        private sealed class ObjectDetectionInspectionRegionChoice
        {
            public ObjectDetectionInspectionRegionChoice(string roiId, string text)
            {
                RoiId = roiId ?? string.Empty;
                Text = text ?? string.Empty;
            }

            public string RoiId { get; private set; }

            public string Text { get; private set; }

            public override string ToString()
            {
                return Text;
            }
        }

        private sealed class ObjectDetectionInspectionRegionWorkItem
        {
            public string GroupId { get; set; }

            public ObjectDefinitionDetectedObject DetectedObject { get; set; }

            public List<ObjectDetectionInspectionRegionSettings> Regions { get; set; }

            public List<RectangleF> NormalizedRegions { get; set; }
        }

        [Flags]
        private enum ObjectDetectionDefectRegionEdges
        {
            None = 0,
            Left = 1,
            Top = 2,
            Right = 4,
            Bottom = 8
        }

        private Button objectDetectionDefectRegionDrawButton;
        private Button objectDetectionDefectRegionApplyButton;
        private Button objectDetectionDefectRegionCancelButton;
        private Button objectDetectionDefectRegionClearButton;
        private Button objectDetectionDefectRunButton;
        private CheckBox objectDetectionDefectParallelExecutionCheckBox;
        private Label objectDetectionDefectRegionStatusLabel;
        private bool objectDetectionDefectRegionDrawMode;
        private bool objectDetectionDefectRegionIsDrawing;
        private bool objectDetectionDefectRegionIsResizing;
        private bool objectDetectionDefectRegionDraftConfigured;
        private ObjectDetectionDefectRegionEdges objectDetectionDefectRegionResizeEdges;
        private Point objectDetectionDefectRegionDrawStart;
        private Point objectDetectionDefectRegionDrawCurrent;
        private RectangleF objectDetectionDefectRegionDraft;
        private string objectDetectionDefectRegionDraftParameterId;
        private int objectDetectionDefectRegionDraftObjectNumber;
        private string objectDetectionDefectRegionDraftRoiId;
        private ComboBox objectDetectionDefectRegionRoiSelector;
        private TextBox objectDetectionDefectRegionNameTextBox;
        private bool isRefreshingObjectDetectionInspectionRegionSelector;
        private ComboBox objectDetectionDefectRoiGroupManagerComboBox;
        private CheckedListBox objectDetectionDefectRoiGroupMembersListBox;
        private Label objectDetectionDefectRoiGroupStatusLabel;
        private Button objectDetectionDefectRoiGroupRenameButton;
        private Button objectDetectionDefectRoiGroupDeleteButton;
        private Button objectDetectionDefectRoiGroupMoveUpButton;
        private Button objectDetectionDefectRoiGroupMoveDownButton;
        private ToolTip objectDetectionDefectRoiGroupMoveToolTip;
        private Button objectDetectionDefectRoiGroupApplyButton;
        private Button objectDetectionDefectRoiGroupCancelButton;
        private Control objectDetectionDefectRoiGroupPanel;
        private bool isLoadingObjectDetectionDefectRoiGroupMembers;
        private bool isRefreshingObjectDetectionRoiGroupSelectors;
        private bool objectDetectionDefectRoiGroupMemberMouseDown;
        private bool objectDetectionDefectRoiGroupMemberMouseDownOnCheckbox;
        private CheckBox objectDetectionDefectInspectionRegionVisibleCheckBox;
        private bool showObjectDetectionDefectInspectionRegionFrames = true;

        private Control BuildObjectDetectionDefectRoiGroupPanel(
            ObjectDetectionParameterSettings parameter)
        {
            var group = new GroupBox
            {
                Dock = DockStyle.Top,
                Height = 188,
                Text = "檢測範圍組",
                Padding = new Padding(8, 18, 8, 6)
            };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));

            objectDetectionDefectRoiGroupManagerComboBox = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Margin = new Padding(0, 0, 0, 2)
            };
            objectDetectionDefectRoiGroupManagerComboBox.SelectedIndexChanged += delegate
            {
                LoadObjectDetectionDefectRoiGroupMembers(parameter);
            };
            var groupActions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            var refreshButton = new Button
            {
                Text = "更新 ROI",
                Width = 78,
                Height = 26,
                Margin = new Padding(0, 1, 4, 0)
            };
            refreshButton.Click += delegate
            {
                LoadObjectDetectionDefectRoiGroupMembers(parameter);
            };
            var createButton = new Button
            {
                Text = "新增組",
                Width = 72,
                Height = 26,
                Margin = new Padding(0, 1, 4, 0)
            };
            objectDetectionDefectRoiGroupRenameButton = new Button
            {
                Text = "改名",
                Width = 62,
                Height = 26,
                Margin = new Padding(0, 1, 4, 0)
            };
            objectDetectionDefectRoiGroupDeleteButton = new Button
            {
                Text = "刪除組",
                Width = 72,
                Height = 26,
                Margin = new Padding(0, 1, 4, 0)
            };
            createButton.Click += delegate { CreateObjectDetectionDefectRoiGroup(parameter); };
            objectDetectionDefectRoiGroupRenameButton.Click +=
                delegate { RenameObjectDetectionDefectRoiGroup(parameter); };
            objectDetectionDefectRoiGroupDeleteButton.Click +=
                delegate { DeleteObjectDetectionDefectRoiGroup(parameter); };
            groupActions.Controls.Add(refreshButton);
            groupActions.Controls.Add(createButton);
            groupActions.Controls.Add(objectDetectionDefectRoiGroupRenameButton);
            groupActions.Controls.Add(objectDetectionDefectRoiGroupDeleteButton);

            objectDetectionDefectRoiGroupMembersListBox = new CheckedListBox
            {
                Dock = DockStyle.Fill,
                CheckOnClick = true,
                IntegralHeight = false,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = Padding.Empty
            };
            objectDetectionDefectRoiGroupMembersListBox.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                objectDetectionDefectRoiGroupMemberMouseDown = e.Button == MouseButtons.Left;
                objectDetectionDefectRoiGroupMemberMouseDownOnCheckbox =
                    objectDetectionDefectRoiGroupMemberMouseDown &&
                    IsObjectDetectionRoiGroupCheckboxHit(
                        objectDetectionDefectRoiGroupMembersListBox,
                        e.Location);
            };
            objectDetectionDefectRoiGroupMembersListBox.MouseUp += delegate
            {
                CheckedListBox list = objectDetectionDefectRoiGroupMembersListBox;
                if (list != null && !list.IsDisposed && list.IsHandleCreated)
                {
                    list.BeginInvoke((MethodInvoker)delegate
                    {
                        objectDetectionDefectRoiGroupMemberMouseDown = false;
                        objectDetectionDefectRoiGroupMemberMouseDownOnCheckbox = false;
                    });
                }
                else
                {
                    objectDetectionDefectRoiGroupMemberMouseDown = false;
                    objectDetectionDefectRoiGroupMemberMouseDownOnCheckbox = false;
                }
            };
            objectDetectionDefectRoiGroupMembersListBox.SelectedIndexChanged += delegate
            {
                UpdateObjectDetectionDefectRoiGroupMoveButtons();
            };
            objectDetectionDefectRoiGroupMembersListBox.ItemCheck += delegate(object sender, ItemCheckEventArgs e)
            {
                if (isLoadingObjectDetectionDefectRoiGroupMembers)
                {
                    return;
                }

                if (objectDetectionDefectRoiGroupMemberMouseDown &&
                    !objectDetectionDefectRoiGroupMemberMouseDownOnCheckbox)
                {
                    e.NewValue = e.CurrentValue;
                    return;
                }

                if (objectDetectionDefectRoiGroupStatusLabel != null)
                {
                    objectDetectionDefectRoiGroupStatusLabel.Text =
                        "成員選擇尚未保存；按套用保存，或按取消還原。";
                }

                CheckedListBox list = sender as CheckedListBox;
                if (list != null && e.Index >= 0 && e.Index < list.Items.Count)
                {
                    ObjectDetectionRoiGroupMemberChoice changedChoice =
                        list.Items[e.Index] as ObjectDetectionRoiGroupMemberChoice;
                    CheckState changedState = e.NewValue;
                    if (list.IsHandleCreated)
                    {
                        list.BeginInvoke((MethodInvoker)delegate
                        {
                            ReorderObjectDetectionRoiGroupMembersAfterCheck(
                                list,
                                changedChoice,
                                changedState);
                        });
                    }
                }
            };
            objectDetectionDefectRoiGroupStatusLabel = new Label
            {
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.FromArgb(75, 83, 95),
                Margin = new Padding(0, 2, 4, 0)
            };
            var footer = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 5,
                RowCount = 1,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 66));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 66));
            objectDetectionDefectRoiGroupMoveUpButton = new Button
            {
                Text = "↑",
                Dock = DockStyle.Fill,
                Margin = new Padding(1, 2, 1, 0),
                AccessibleName = "上移選取的 ROI",
                AccessibleDescription = "將勾選的 ROI 在目前群組中往前移動"
            };
            objectDetectionDefectRoiGroupMoveDownButton = new Button
            {
                Text = "↓",
                Dock = DockStyle.Fill,
                Margin = new Padding(1, 2, 1, 0),
                AccessibleName = "下移選取的 ROI",
                AccessibleDescription = "將勾選的 ROI 在目前群組中往後移動"
            };
            objectDetectionDefectRoiGroupMoveToolTip = new ToolTip
            {
                ShowAlways = true
            };
            objectDetectionDefectRoiGroupMoveToolTip.SetToolTip(
                objectDetectionDefectRoiGroupMoveUpButton,
                "上移所選且已勾選的 ROI");
            objectDetectionDefectRoiGroupMoveToolTip.SetToolTip(
                objectDetectionDefectRoiGroupMoveDownButton,
                "下移所選且已勾選的 ROI");
            objectDetectionDefectRoiGroupMoveUpButton.Click += delegate
            {
                MoveSelectedObjectDetectionRoiGroupMember(-1);
            };
            objectDetectionDefectRoiGroupMoveDownButton.Click += delegate
            {
                MoveSelectedObjectDetectionRoiGroupMember(1);
            };
            objectDetectionDefectRoiGroupApplyButton = new Button
            {
                Text = "套用",
                Dock = DockStyle.Fill,
                Margin = new Padding(2, 2, 2, 0)
            };
            objectDetectionDefectRoiGroupCancelButton = new Button
            {
                Text = "取消",
                Dock = DockStyle.Fill,
                Margin = new Padding(2, 2, 0, 0)
            };
            objectDetectionDefectRoiGroupApplyButton.Click +=
                delegate { ApplyObjectDetectionDefectRoiGroupMembers(parameter); };
            objectDetectionDefectRoiGroupCancelButton.Click +=
                delegate { LoadObjectDetectionDefectRoiGroupMembers(parameter); };
            footer.Controls.Add(objectDetectionDefectRoiGroupStatusLabel, 0, 0);
            footer.Controls.Add(objectDetectionDefectRoiGroupMoveUpButton, 1, 0);
            footer.Controls.Add(objectDetectionDefectRoiGroupMoveDownButton, 2, 0);
            footer.Controls.Add(objectDetectionDefectRoiGroupApplyButton, 3, 0);
            footer.Controls.Add(objectDetectionDefectRoiGroupCancelButton, 4, 0);

            layout.Controls.Add(objectDetectionDefectRoiGroupManagerComboBox, 0, 0);
            layout.Controls.Add(groupActions, 0, 1);
            layout.Controls.Add(objectDetectionDefectRoiGroupMembersListBox, 0, 2);
            layout.Controls.Add(footer, 0, 3);
            group.Controls.Add(layout);

            RefreshObjectDetectionDefectRoiGroupManager(parameter, null);
            objectDetectionDefectRoiGroupPanel = group;
            return group;
        }

        private void RefreshObjectDetectionDefectRoiGroupManager(
            ObjectDetectionParameterSettings parameter,
            string selectedGroupId)
        {
            if (objectDetectionDefectRoiGroupManagerComboBox == null ||
                objectDetectionDefectRoiGroupManagerComboBox.IsDisposed)
            {
                return;
            }

            isLoadingObjectDetectionDefectRoiGroupMembers = true;
            try
            {
                ComboBox comboBox = objectDetectionDefectRoiGroupManagerComboBox;
                comboBox.BeginUpdate();
                comboBox.Items.Clear();
                if (parameter != null && parameter.DefectInspectionRoiGroups != null)
                {
                    foreach (ObjectDetectionRoiGroupSettings roiGroup in
                        parameter.DefectInspectionRoiGroups)
                    {
                        if (roiGroup != null)
                        {
                            comboBox.Items.Add(new ObjectDetectionRoiGroupChoice(
                                roiGroup.Id,
                                roiGroup.DisplayName));
                        }
                    }
                }
                ObjectDetectionRoiGroupChoice selected = comboBox.Items
                    .Cast<ObjectDetectionRoiGroupChoice>()
                    .FirstOrDefault(item => string.Equals(
                        item.Id,
                        selectedGroupId,
                        StringComparison.Ordinal));
                if (selected == null && comboBox.Items.Count > 0)
                {
                    selected = comboBox.Items[0] as ObjectDetectionRoiGroupChoice;
                }
                comboBox.SelectedItem = selected;
                comboBox.EndUpdate();
            }
            finally
            {
                isLoadingObjectDetectionDefectRoiGroupMembers = false;
            }
            LoadObjectDetectionDefectRoiGroupMembers(parameter);
        }

        private void LoadObjectDetectionDefectRoiGroupMembers(
            ObjectDetectionParameterSettings parameter)
        {
            if (isLoadingObjectDetectionDefectRoiGroupMembers ||
                objectDetectionDefectRoiGroupMembersListBox == null ||
                objectDetectionDefectRoiGroupMembersListBox.IsDisposed)
            {
                return;
            }

            ObjectDetectionRoiGroupChoice choice =
                objectDetectionDefectRoiGroupManagerComboBox == null
                    ? null
                    : objectDetectionDefectRoiGroupManagerComboBox.SelectedItem
                        as ObjectDetectionRoiGroupChoice;
            ObjectDetectionRoiGroupSettings roiGroup =
                FindObjectDetectionRoiGroup(parameter, choice == null ? null : choice.Id);
            isLoadingObjectDetectionDefectRoiGroupMembers = true;
            try
            {
                CheckedListBox list = objectDetectionDefectRoiGroupMembersListBox;
                list.Items.Clear();
                HashSet<string> savedRoiIds = roiGroup == null || roiGroup.RoiIds == null
                    ? new HashSet<string>(StringComparer.Ordinal)
                    : new HashSet<string>(roiGroup.RoiIds, StringComparer.Ordinal);
                List<string> savedRoiOrder = roiGroup == null || roiGroup.RoiIds == null
                    ? new List<string>()
                    : roiGroup.RoiIds
                        .Where(id => !string.IsNullOrWhiteSpace(id))
                        .Distinct(StringComparer.Ordinal)
                        .ToList();
                List<ObjectDetectionInspectionRegionSettings> regions = parameter == null
                    ? new List<ObjectDetectionInspectionRegionSettings>()
                    : (parameter.DefectInspectionRegions ??
                        new List<ObjectDetectionInspectionRegionSettings>())
                        .Where(region => region != null &&
                            roiGroup != null &&
                            string.Equals(region.ObjectDefinitionId, roiGroup.ObjectDefinitionId,
                                StringComparison.Ordinal))
                        .OrderBy(region => region.DisplayName, StringComparer.CurrentCulture)
                        .ToList();
                var availableIds = new HashSet<string>(StringComparer.Ordinal);
                Dictionary<string, ObjectDetectionInspectionRegionSettings> regionsById = regions
                    .Where(region => !string.IsNullOrWhiteSpace(region.Id))
                    .GroupBy(region => region.Id, StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
                List<ObjectDetectionInspectionRegionSettings> orderedRegions = savedRoiOrder
                    .Where(regionsById.ContainsKey)
                    .Select(id => regionsById[id])
                    .Concat(regions.Where(region => !savedRoiIds.Contains(region.Id)))
                    .ToList();
                foreach (ObjectDetectionInspectionRegionSettings region in orderedRegions)
                {
                    availableIds.Add(region.Id);
                    int index = list.Items.Add(new ObjectDetectionRoiGroupMemberChoice(
                        region.Id,
                        region.DisplayName));
                    list.SetItemChecked(index, savedRoiIds.Contains(region.Id));
                }
                foreach (string missingRoiId in savedRoiOrder.Where(id => !availableIds.Contains(id)))
                {
                    int index = list.Items.Add(new ObjectDetectionRoiGroupMemberChoice(
                        missingRoiId,
                        "ROI（目前不存在）"));
                    list.SetItemChecked(index, true);
                }

                bool canEdit = roiGroup != null;
                list.Enabled = canEdit;
                if (objectDetectionDefectRoiGroupRenameButton != null)
                {
                    objectDetectionDefectRoiGroupRenameButton.Enabled = canEdit;
                }
                if (objectDetectionDefectRoiGroupDeleteButton != null)
                {
                    objectDetectionDefectRoiGroupDeleteButton.Enabled = canEdit;
                }
                if (objectDetectionDefectRoiGroupApplyButton != null)
                {
                    objectDetectionDefectRoiGroupApplyButton.Enabled = canEdit;
                }
                if (objectDetectionDefectRoiGroupCancelButton != null)
                {
                    objectDetectionDefectRoiGroupCancelButton.Enabled = canEdit;
                }
                if (objectDetectionDefectRoiGroupStatusLabel != null)
                {
                    objectDetectionDefectRoiGroupStatusLabel.Text = roiGroup == null
                        ? "先新增範圍組，再勾選共用 ROI。"
                        : regions.Count == 0
                            ? "尚未建立共用 ROI；先在左側任一物件上框選新增。"
                            : "已勾選 " + savedRoiIds.Count.ToString(CultureInfo.CurrentCulture) +
                                " 個 ROI；變更後按套用保存。";
                }
            }
            finally
            {
                isLoadingObjectDetectionDefectRoiGroupMembers = false;
            }
            UpdateObjectDetectionDefectRoiGroupMoveButtons();
        }

        private static bool IsObjectDetectionRoiGroupCheckboxHit(
            CheckedListBox list,
            Point location)
        {
            if (list == null)
            {
                return false;
            }

            int index = list.IndexFromPoint(location);
            if (index < 0 || index >= list.Items.Count)
            {
                return false;
            }

            Rectangle itemBounds = list.GetItemRectangle(index);
            int checkAreaWidth = Math.Max(16, SystemInformation.MenuCheckSize.Width + 4);
            Rectangle checkArea = new Rectangle(
                itemBounds.Left,
                itemBounds.Top,
                Math.Min(checkAreaWidth, itemBounds.Width),
                itemBounds.Height);
            return checkArea.Contains(location);
        }

        private void ReorderObjectDetectionRoiGroupMembersAfterCheck(
            CheckedListBox list,
            ObjectDetectionRoiGroupMemberChoice changedChoice,
            CheckState changedState)
        {
            if (list == null || list.IsDisposed ||
                !ReferenceEquals(list, objectDetectionDefectRoiGroupMembersListBox))
            {
                return;
            }

            var rows = new List<KeyValuePair<ObjectDetectionRoiGroupMemberChoice, bool>>();
            for (int index = 0; index < list.Items.Count; index++)
            {
                ObjectDetectionRoiGroupMemberChoice item =
                    list.Items[index] as ObjectDetectionRoiGroupMemberChoice;
                if (item == null)
                {
                    continue;
                }
                bool isChangedItem = changedChoice != null &&
                    string.Equals(item.RoiId, changedChoice.RoiId, StringComparison.Ordinal);
                bool isChecked = isChangedItem
                    ? changedState == CheckState.Checked
                    : list.GetItemChecked(index);
                rows.Add(new KeyValuePair<ObjectDetectionRoiGroupMemberChoice, bool>(
                    item,
                    isChecked));
            }

            List<KeyValuePair<ObjectDetectionRoiGroupMemberChoice, bool>> checkedRows = rows
                .Where(row => row.Value && (changedChoice == null ||
                    !string.Equals(row.Key.RoiId, changedChoice.RoiId, StringComparison.Ordinal)))
                .ToList();
            if (changedChoice != null && changedState == CheckState.Checked)
            {
                checkedRows.Add(new KeyValuePair<ObjectDetectionRoiGroupMemberChoice, bool>(
                    changedChoice,
                    true));
            }
            List<KeyValuePair<ObjectDetectionRoiGroupMemberChoice, bool>> uncheckedRows = rows
                .Where(row => !row.Value && (changedChoice == null ||
                    !string.Equals(row.Key.RoiId, changedChoice.RoiId, StringComparison.Ordinal)))
                .OrderBy(row => row.Key.Text, StringComparer.CurrentCulture)
                .ToList();
            if (changedChoice != null && changedState != CheckState.Checked)
            {
                uncheckedRows.Add(new KeyValuePair<ObjectDetectionRoiGroupMemberChoice, bool>(
                    changedChoice,
                    false));
                uncheckedRows = uncheckedRows
                    .OrderBy(row => row.Key.Text, StringComparer.CurrentCulture)
                    .ToList();
            }

            string selectedRoiId = changedChoice == null
                ? (list.SelectedItem as ObjectDetectionRoiGroupMemberChoice)?.RoiId
                : changedChoice.RoiId;
            ReplaceObjectDetectionRoiGroupMemberRows(
                list,
                checkedRows.Concat(uncheckedRows),
                selectedRoiId);
            if (objectDetectionDefectRoiGroupStatusLabel != null)
            {
                objectDetectionDefectRoiGroupStatusLabel.Text =
                    "成員選擇尚未保存；按套用保存，或按取消還原。";
            }
        }

        private void MoveSelectedObjectDetectionRoiGroupMember(int direction)
        {
            CheckedListBox list = objectDetectionDefectRoiGroupMembersListBox;
            if (list == null || list.IsDisposed || !list.Enabled ||
                list.SelectedIndex < 0 || !list.GetItemChecked(list.SelectedIndex) ||
                direction == 0)
            {
                return;
            }

            var rows = Enumerable.Range(0, list.Items.Count)
                .Select(index => new KeyValuePair<ObjectDetectionRoiGroupMemberChoice, bool>(
                    list.Items[index] as ObjectDetectionRoiGroupMemberChoice,
                    list.GetItemChecked(index)))
                .ToList();
            List<int> checkedIndices = rows
                .Select((row, index) => new { row, index })
                .Where(item => item.row.Key != null && item.row.Value)
                .Select(item => item.index)
                .ToList();
            int selectedPosition = checkedIndices.IndexOf(list.SelectedIndex);
            int targetPosition = selectedPosition + Math.Sign(direction);
            if (selectedPosition < 0 || targetPosition < 0 || targetPosition >= checkedIndices.Count)
            {
                UpdateObjectDetectionDefectRoiGroupMoveButtons();
                return;
            }

            int sourceIndex = checkedIndices[selectedPosition];
            int targetIndex = checkedIndices[targetPosition];
            KeyValuePair<ObjectDetectionRoiGroupMemberChoice, bool> movedRow = rows[sourceIndex];
            rows[sourceIndex] = rows[targetIndex];
            rows[targetIndex] = movedRow;
            ReplaceObjectDetectionRoiGroupMemberRows(list, rows, movedRow.Key.RoiId);
            if (objectDetectionDefectRoiGroupStatusLabel != null)
            {
                objectDetectionDefectRoiGroupStatusLabel.Text =
                    "群組順序尚未保存；按套用保存，或按取消還原。";
            }
        }

        private void ReplaceObjectDetectionRoiGroupMemberRows(
            CheckedListBox list,
            IEnumerable<KeyValuePair<ObjectDetectionRoiGroupMemberChoice, bool>> rows,
            string selectedRoiId)
        {
            bool wasLoading = isLoadingObjectDetectionDefectRoiGroupMembers;
            isLoadingObjectDetectionDefectRoiGroupMembers = true;
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                int selectedIndex = -1;
                foreach (KeyValuePair<ObjectDetectionRoiGroupMemberChoice, bool> row in rows)
                {
                    if (row.Key == null)
                    {
                        continue;
                    }
                    int index = list.Items.Add(row.Key);
                    list.SetItemChecked(index, row.Value);
                    if (string.Equals(row.Key.RoiId, selectedRoiId, StringComparison.Ordinal))
                    {
                        selectedIndex = index;
                    }
                }
                list.SelectedIndex = selectedIndex;
            }
            finally
            {
                list.EndUpdate();
                isLoadingObjectDetectionDefectRoiGroupMembers = wasLoading;
            }
            UpdateObjectDetectionDefectRoiGroupMoveButtons();
        }

        private void UpdateObjectDetectionDefectRoiGroupMoveButtons()
        {
            if (objectDetectionDefectRoiGroupMoveUpButton == null ||
                objectDetectionDefectRoiGroupMoveDownButton == null)
            {
                return;
            }

            CheckedListBox list = objectDetectionDefectRoiGroupMembersListBox;
            int selectedIndex = list == null ? -1 : list.SelectedIndex;
            List<int> checkedIndices = list == null
                ? new List<int>()
                : Enumerable.Range(0, list.Items.Count)
                    .Where(index => list.GetItemChecked(index))
                    .ToList();
            int selectedPosition = checkedIndices.IndexOf(selectedIndex);
            bool canMove = list != null && !list.IsDisposed && list.Enabled &&
                selectedIndex >= 0 && selectedPosition >= 0;
            objectDetectionDefectRoiGroupMoveUpButton.Enabled = canMove && selectedPosition > 0;
            objectDetectionDefectRoiGroupMoveDownButton.Enabled = canMove &&
                selectedPosition < checkedIndices.Count - 1;
        }

        private void CreateObjectDetectionDefectRoiGroup(
            ObjectDetectionParameterSettings parameter)
        {
            if (parameter == null || string.IsNullOrWhiteSpace(parameter.ObjectDefinitionId))
            {
                MessageBox.Show(
                    this,
                    "請先在主參數設定選擇物件定義，ROI 組才能知道成員物件的來源。",
                    "新增檢測範圍組",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }
            string name = PromptForObjectDetectionRoiGroupName("新增檢測範圍組", string.Empty);
            if (name == null)
            {
                return;
            }
            if (string.IsNullOrWhiteSpace(name))
            {
                MessageBox.Show(this, "請輸入 ROI 組名稱。", "名稱不可空白",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (parameter.DefectInspectionRoiGroups == null)
            {
                parameter.DefectInspectionRoiGroups = new List<ObjectDetectionRoiGroupSettings>();
            }
            if (parameter.DefectInspectionRoiGroups.Any(group => group != null &&
                string.Equals(group.DisplayName, name, StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show(this, "此參數已存在相同名稱的 ROI 組。", "名稱重複",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var newGroup = new ObjectDetectionRoiGroupSettings
            {
                DisplayName = name,
                ObjectDefinitionId = parameter.ObjectDefinitionId
            };
            parameter.DefectInspectionRoiGroups.Add(newGroup);
            SaveSystemParameters();
            RefreshObjectDetectionDefectRoiGroupManager(parameter, newGroup.Id);
            RefreshObjectDetectionRoiGroupSelectors(parameter);
        }

        private void RenameObjectDetectionDefectRoiGroup(
            ObjectDetectionParameterSettings parameter)
        {
            ObjectDetectionRoiGroupSettings roiGroup = GetSelectedObjectDetectionRoiGroup(parameter);
            if (roiGroup == null)
            {
                return;
            }
            string name = PromptForObjectDetectionRoiGroupName(
                "修改檢測範圍組名稱",
                roiGroup.DisplayName);
            if (name == null || string.Equals(name, roiGroup.DisplayName, StringComparison.Ordinal))
            {
                return;
            }
            if (string.IsNullOrWhiteSpace(name))
            {
                MessageBox.Show(this, "請輸入 ROI 組名稱。", "名稱不可空白",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (parameter.DefectInspectionRoiGroups.Any(group => group != null &&
                !string.Equals(group.Id, roiGroup.Id, StringComparison.Ordinal) &&
                string.Equals(group.DisplayName, name, StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show(this, "此參數已存在相同名稱的 ROI 組。", "名稱重複",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            roiGroup.DisplayName = name;
            SaveSystemParameters();
            RefreshObjectDetectionDefectRoiGroupManager(parameter, roiGroup.Id);
            RefreshObjectDetectionRoiGroupSelectors(parameter);
        }

        private void DeleteObjectDetectionDefectRoiGroup(
            ObjectDetectionParameterSettings parameter)
        {
            ObjectDetectionRoiGroupSettings roiGroup = GetSelectedObjectDetectionRoiGroup(parameter);
            if (roiGroup == null)
            {
                return;
            }
            EnsureObjectDetectionDefectCores(parameter);
            ObjectDetectionFrequencySettings frequency2 =
                parameter.DefectFrequency2Settings ?? new ObjectDetectionFrequencySettings();
            bool referenced = parameter.DefectDetectionCores.Any(core => core != null &&
                    string.Equals(core.RoiGroupId, roiGroup.Id, StringComparison.Ordinal)) ||
                string.Equals(parameter.DefectFrequencyRoiGroupId, roiGroup.Id, StringComparison.Ordinal) ||
                string.Equals(frequency2.RoiGroupId, roiGroup.Id, StringComparison.Ordinal) ||
                (objectDetectionDefectCoreDrafts != null && objectDetectionDefectCoreDrafts.Any(core =>
                    core != null && string.Equals(core.RoiGroupId, roiGroup.Id, StringComparison.Ordinal)));
            if (referenced)
            {
                MessageBox.Show(
                    this,
                    "此 ROI 組仍被缺陷條件或頻域條件使用。請先將條件改為其他組，再刪除此組。",
                    "無法刪除檢測範圍組",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }
            if (MessageBox.Show(
                    this,
                    "確定刪除 ROI 組「" + roiGroup.DisplayName + "」嗎？",
                    "刪除檢測範圍組",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }
            parameter.DefectInspectionRoiGroups.Remove(roiGroup);
            SaveSystemParameters();
            RefreshObjectDetectionDefectRoiGroupManager(parameter, null);
            RefreshObjectDetectionRoiGroupSelectors(parameter);
        }

        private void ApplyObjectDetectionDefectRoiGroupMembers(
            ObjectDetectionParameterSettings parameter)
        {
            ObjectDetectionRoiGroupSettings roiGroup = GetSelectedObjectDetectionRoiGroup(parameter);
            if (roiGroup == null || objectDetectionDefectRoiGroupMembersListBox == null)
            {
                return;
            }
            CheckedListBox list = objectDetectionDefectRoiGroupMembersListBox;
            roiGroup.RoiIds = Enumerable.Range(0, list.Items.Count)
                .Where(index => list.GetItemChecked(index))
                .Select(index => list.Items[index] as ObjectDetectionRoiGroupMemberChoice)
                .Where(item => item != null)
                .Select(item => item.RoiId)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            roiGroup.RoiObjectNumbers = new List<int>();
            SaveSystemParameters();
            InvalidateObjectDetectionDefectRoiGroupResults(parameter, roiGroup.Id);
            RefreshObjectDetectionRoiGroupSelectors(parameter);
            LoadObjectDetectionDefectRoiGroupMembers(parameter);
            if (objectDetectionDefectRoiGroupStatusLabel != null)
            {
                objectDetectionDefectRoiGroupStatusLabel.Text = roiGroup.RoiIds.Count == 0
                    ? "已保存空組；至少勾選一個共用 ROI 後才能執行。"
                    : "已保存 " + roiGroup.RoiIds.Count.ToString(CultureInfo.CurrentCulture) +
                        " 個共用 ROI。";
            }
        }

        private void InvalidateObjectDetectionDefectRoiGroupResults(
            ObjectDetectionParameterSettings parameter,
            string roiGroupId)
        {
            if (DeferInspectionSettingsInvalidation("roi-group:" + (parameter == null ? "" : parameter.Id) + ":" + roiGroupId, () => InvalidateObjectDetectionDefectRoiGroupResults(parameter, roiGroupId))) return;
            if (parameter == null || string.IsNullOrWhiteSpace(roiGroupId))
            {
                return;
            }
            EnsureObjectDetectionDefectCores(parameter);
            foreach (ObjectDetectionDefectCoreSettings core in parameter.DefectDetectionCores)
            {
                if (core != null && string.Equals(core.RoiGroupId, roiGroupId, StringComparison.Ordinal))
                {
                    RemoveObjectDetectionDefectCoreResult(parameter.Id, core.CoreKey);
                }
            }
            if (string.Equals(parameter.DefectFrequencyRoiGroupId, roiGroupId, StringComparison.Ordinal))
            {
                RemoveObjectDetectionFrequencyResult(parameter.Id, 0);
            }
            if (parameter.DefectFrequency2Settings != null &&
                string.Equals(parameter.DefectFrequency2Settings.RoiGroupId, roiGroupId, StringComparison.Ordinal))
            {
                RemoveObjectDetectionFrequencyResult(parameter.Id, 1);
            }
            InvalidateObjectDetectionDefectIntegrationCache(parameter.Id);
            RefreshObjectDetectionDefectIntegrationResults(parameter);
            InvalidateObjectDetectionDefectIntegrationDisplay();
            for (int index = 0; index < ObjectDetectionDefectDisplayNames.Length - 1; index++)
            {
                ImageDisplayControl display = GetObjectDetectionDefectDisplayControl(index);
                if (display != null)
                {
                    display.InvalidateImageView();
                }
            }
        }

        private void InvalidateObjectDetectionDefectRegionResults(
            ObjectDetectionParameterSettings parameter)
        {
            if (DeferInspectionSettingsInvalidation("regions:" + (parameter == null ? "" : parameter.Id), () => InvalidateObjectDetectionDefectRegionResults(parameter))) return;
            if (parameter == null)
            {
                return;
            }
            EnsureObjectDetectionDefectCores(parameter);
            foreach (ObjectDetectionDefectCoreSettings core in parameter.DefectDetectionCores)
            {
                if (core != null)
                {
                    RemoveObjectDetectionDefectCoreResult(parameter.Id, core.CoreKey);
                }
            }
            RemoveObjectDetectionFrequencyResult(parameter.Id, 0);
            RemoveObjectDetectionFrequencyResult(parameter.Id, 1);
            InvalidateObjectDetectionDefectIntegrationCache(parameter.Id);
            RefreshObjectDetectionDefectIntegrationResults(parameter);
            InvalidateObjectDetectionDefectIntegrationDisplay();
            if (objectDetectionDefectCoreTabs != null && !objectDetectionDefectCoreTabs.IsDisposed)
            {
                objectDetectionDefectCoreTabs.Invalidate();
            }
            for (int index = 0; index < ObjectDetectionDefectDisplayNames.Length - 1; index++)
            {
                ImageDisplayControl display = GetObjectDetectionDefectDisplayControl(index);
                if (display != null)
                {
                    display.InvalidateImageView();
                }
            }
        }

        private ObjectDetectionRoiGroupSettings GetSelectedObjectDetectionRoiGroup(
            ObjectDetectionParameterSettings parameter)
        {
            ObjectDetectionRoiGroupChoice choice =
                objectDetectionDefectRoiGroupManagerComboBox == null
                    ? null
                    : objectDetectionDefectRoiGroupManagerComboBox.SelectedItem
                        as ObjectDetectionRoiGroupChoice;
            return FindObjectDetectionRoiGroup(parameter, choice == null ? null : choice.Id);
        }

        private static ObjectDetectionRoiGroupSettings FindObjectDetectionRoiGroup(
            ObjectDetectionParameterSettings parameter,
            string roiGroupId)
        {
            return parameter == null || string.IsNullOrWhiteSpace(roiGroupId) ||
                parameter.DefectInspectionRoiGroups == null
                ? null
                : parameter.DefectInspectionRoiGroups.FirstOrDefault(group => group != null &&
                    string.Equals(group.Id, roiGroupId, StringComparison.Ordinal));
        }

        private string PromptForObjectDetectionRoiGroupName(string title, string initialValue)
        {
            using (var dialog = new Form
            {
                Text = title,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                ClientSize = new Size(330, 112)
            })
            {
                var label = new Label
                {
                    AutoSize = false,
                    Text = "檢測範圍組名稱",
                    Location = new Point(12, 10),
                    Size = new Size(300, 20)
                };
                var textBox = new TextBox
                {
                    Location = new Point(12, 34),
                    Width = 306,
                    MaxLength = 64,
                    Text = initialValue ?? string.Empty
                };
                var ok = new Button
                {
                    Text = "確定",
                    DialogResult = DialogResult.OK,
                    Location = new Point(162, 72),
                    Size = new Size(72, 28)
                };
                var cancel = new Button
                {
                    Text = "取消",
                    DialogResult = DialogResult.Cancel,
                    Location = new Point(244, 72),
                    Size = new Size(72, 28)
                };
                dialog.Controls.Add(label);
                dialog.Controls.Add(textBox);
                dialog.Controls.Add(ok);
                dialog.Controls.Add(cancel);
                dialog.AcceptButton = ok;
                dialog.CancelButton = cancel;
                textBox.SelectAll();
                return dialog.ShowDialog(this) == DialogResult.OK
                    ? textBox.Text.Trim()
                    : null;
            }
        }

        private void PopulateObjectDetectionRoiGroupSelector(
            ObjectDetectionParameterSettings parameter,
            ComboBox selector,
            string selectedGroupId)
        {
            if (selector == null || selector.IsDisposed)
            {
                return;
            }
            bool wasRefreshing = isRefreshingObjectDetectionRoiGroupSelectors;
            isRefreshingObjectDetectionRoiGroupSelectors = true;
            try
            {
                selector.BeginUpdate();
                selector.Items.Clear();
                selector.Items.Add(new ObjectDetectionRoiGroupChoice(string.Empty, "未指定 ROI 組"));
                if (parameter != null && parameter.DefectInspectionRoiGroups != null)
                {
                    foreach (ObjectDetectionRoiGroupSettings roiGroup in
                        parameter.DefectInspectionRoiGroups.Where(group => group != null &&
                            string.Equals(group.ObjectDefinitionId, parameter.ObjectDefinitionId,
                                StringComparison.Ordinal)))
                    {
                        selector.Items.Add(new ObjectDetectionRoiGroupChoice(
                            roiGroup.Id,
                            roiGroup.DisplayName));
                    }
                }
                ObjectDetectionRoiGroupChoice selected = selector.Items
                    .Cast<ObjectDetectionRoiGroupChoice>()
                    .FirstOrDefault(choice => string.Equals(
                        choice.Id,
                        selectedGroupId ?? string.Empty,
                        StringComparison.Ordinal));
                selector.SelectedItem = selected ?? selector.Items[0];
                selector.EndUpdate();
            }
            finally
            {
                isRefreshingObjectDetectionRoiGroupSelectors = wasRefreshing;
            }
        }

        private void RefreshObjectDetectionRoiGroupSelectors(
            ObjectDetectionParameterSettings parameter)
        {
            if (parameter == null)
            {
                return;
            }
            EnsureObjectDetectionDefectCores(parameter);
            EnsureObjectDetectionDefectCoreDrafts(parameter);
            if (objectDetectionDefectCoreRoiGroupSelectors != null)
            {
                for (int index = 0; index < objectDetectionDefectCoreRoiGroupSelectors.Length; index++)
                {
                    if (index < objectDetectionDefectCoreDrafts.Count)
                    {
                        PopulateObjectDetectionRoiGroupSelector(
                            parameter,
                            objectDetectionDefectCoreRoiGroupSelectors[index],
                            objectDetectionDefectCoreDrafts[index].RoiGroupId);
                    }
                }
            }
            foreach (ObjectDetectionFrequencyUiState state in objectDetectionFrequencyUiStates)
            {
                if (state == null || state.RoiGroupSelector == null || state.RoiGroupSelector.IsDisposed ||
                    !string.Equals(state.DraftParameterId, parameter.Id, StringComparison.Ordinal))
                {
                    continue;
                }
                ObjectDetectionRoiGroupChoice currentChoice =
                    state.RoiGroupSelector.SelectedItem as ObjectDetectionRoiGroupChoice;
                string groupId = currentChoice == null ? string.Empty : currentChoice.Id;
                PopulateObjectDetectionRoiGroupSelector(
                    parameter,
                    state.RoiGroupSelector,
                    groupId);
            }
        }

        private bool TryValidateObjectDetectionRoiGroupAssignments(
            ObjectDetectionParameterSettings parameter,
            string singleCoreKey,
            bool includeEnabledCores,
            bool includeFrequency1,
            bool includeFrequency2,
            out string error)
        {
            error = null;
            if (parameter == null)
            {
                error = "找不到所選檢測參數。";
                return false;
            }
            EnsureObjectDetectionDefectCores(parameter);
            var missing = new List<string>();
            IEnumerable<ObjectDetectionDefectCoreSettings> selectedCores =
                parameter.DefectDetectionCores.Take(ObjectDetectionDefectCoreKeys.Length);
            if (!string.IsNullOrWhiteSpace(singleCoreKey))
            {
                selectedCores = selectedCores.Where(core => string.Equals(
                    core.CoreKey,
                    singleCoreKey,
                    StringComparison.Ordinal));
            }
            else if (includeEnabledCores)
            {
                selectedCores = selectedCores.Where(core => core.Enabled);
            }
            else
            {
                selectedCores = Enumerable.Empty<ObjectDetectionDefectCoreSettings>();
            }
            List<ObjectDetectionDefectCoreSettings> coreList = selectedCores.ToList();
            foreach (ObjectDetectionDefectCoreSettings core in coreList)
            {
                int index = GetObjectDetectionDefectCoreIndex(core.CoreKey);
                if (!IsValidObjectDetectionRoiGroupAssignment(parameter, core.RoiGroupId))
                {
                    missing.Add(GetObjectDetectionDefectCoreLabel(index));
                }
            }
            if (includeFrequency1 && parameter.DefectFrequencyEnabled &&
                !IsValidObjectDetectionRoiGroupAssignment(parameter, parameter.DefectFrequencyRoiGroupId))
            {
                missing.Add("頻域異常一");
            }
            ObjectDetectionFrequencySettings frequency2 =
                parameter.DefectFrequency2Settings ?? new ObjectDetectionFrequencySettings();
            if (includeFrequency2 && frequency2.Enabled &&
                !IsValidObjectDetectionRoiGroupAssignment(parameter, frequency2.RoiGroupId))
            {
                missing.Add("頻域異常二");
            }
            if (missing.Count == 0)
            {
                ObjectDefinitionSettings definition = string.IsNullOrWhiteSpace(parameter.ObjectDefinitionId)
                    ? null
                    : FindObjectDefinition(parameter.ObjectDefinitionId);
                if (definition != null)
                {
                    string definitionSignature = CreateObjectDefinitionProcessingSignature(definition);
                    if (HasCompletedObjectDefinitionResult(definition, definitionSignature))
                    {
                        Dictionary<string, List<ObjectDetectionInspectionRegionWorkItem>> resolvedMembers;
                        string memberError;
                        if (!TryValidateObjectDetectionDefectRoiGroupMembers(
                            parameter,
                            coreList,
                            includeFrequency1,
                            includeFrequency2,
                            SnapshotCompletedObjectDefinitionObjects(definition, definitionSignature),
                            out resolvedMembers,
                            out memberError))
                        {
                            error = memberError;
                            return false;
                        }
                    }
                }
                return true;
            }
            error = "以下啟用的檢測條件尚未指定有效 ROI 組，因此沒有開始運算：" +
                string.Join("、", missing) + "。請在各條件的「使用 ROI 組」選擇組別。";
            return false;
        }

        private bool IsValidObjectDetectionRoiGroupAssignment(
            ObjectDetectionParameterSettings parameter,
            string roiGroupId)
        {
            ObjectDetectionRoiGroupSettings roiGroup =
                FindObjectDetectionRoiGroup(parameter, roiGroupId);
            if (parameter == null || roiGroup == null ||
                !string.Equals(roiGroup.ObjectDefinitionId, parameter.ObjectDefinitionId,
                    StringComparison.Ordinal) || roiGroup.RoiIds == null || roiGroup.RoiIds.Count == 0)
            {
                return false;
            }
            var regionsById = (parameter.DefectInspectionRegions ??
                new List<ObjectDetectionInspectionRegionSettings>())
                .Where(region => region != null && !string.IsNullOrWhiteSpace(region.Id))
                .ToDictionary(region => region.Id, StringComparer.Ordinal);
            return roiGroup.RoiIds.All(id =>
            {
                ObjectDetectionInspectionRegionSettings region;
                return regionsById.TryGetValue(id, out region) &&
                    string.Equals(region.ObjectDefinitionId, parameter.ObjectDefinitionId,
                        StringComparison.Ordinal) &&
                    region.Right > region.Left && region.Bottom > region.Top;
            });
        }

        private bool TryResolveObjectDetectionRoiGroupMembers(
            ObjectDetectionParameterSettings parameter,
            string roiGroupId,
            IList<ObjectDefinitionDetectedObject> objects,
            out List<ObjectDetectionInspectionRegionWorkItem> workItems,
            out string error)
        {
            workItems = new List<ObjectDetectionInspectionRegionWorkItem>();
            error = null;
            ObjectDetectionRoiGroupSettings roiGroup = FindObjectDetectionRoiGroup(
                parameter,
                roiGroupId);
            if (!IsValidObjectDetectionRoiGroupAssignment(parameter, roiGroupId))
            {
                error = "缺少有效的 ROI 組指定，沒有開始運算。";
                return false;
            }
            if (!string.Equals(roiGroup.ObjectDefinitionId, parameter.ObjectDefinitionId,
                StringComparison.Ordinal))
            {
                error = "ROI 組「" + roiGroup.DisplayName + "」所屬的物件定義與目前參數不一致。";
                return false;
            }
            Dictionary<string, ObjectDetectionInspectionRegionSettings> regionsById =
                (parameter.DefectInspectionRegions ??
                    new List<ObjectDetectionInspectionRegionSettings>())
                .Where(region => region != null && !string.IsNullOrWhiteSpace(region.Id))
                .GroupBy(region => region.Id, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            var selectedRegions = new List<ObjectDetectionInspectionRegionSettings>();
            foreach (string roiId in roiGroup.RoiIds ?? new List<string>())
            {
                ObjectDetectionInspectionRegionSettings region;
                if (!regionsById.TryGetValue(roiId, out region))
                {
                    error = "ROI 組「" + roiGroup.DisplayName + "」包含不存在的 ROI；請重新選擇成員。";
                    return false;
                }
                if (!string.Equals(region.ObjectDefinitionId, parameter.ObjectDefinitionId,
                    StringComparison.Ordinal))
                {
                    error = "ROI「" + region.DisplayName + "」所屬物件定義與目前參數不一致。";
                    return false;
                }
                RectangleF normalized = RectangleF.FromLTRB(
                    ClampUnit((float)region.Left),
                    ClampUnit((float)region.Top),
                    ClampUnit((float)region.Right),
                    ClampUnit((float)region.Bottom));
                if (normalized.Width <= 0 || normalized.Height <= 0)
                {
                    error = "ROI「" + region.DisplayName + "」範圍無效，請重新編輯。";
                    return false;
                }
                selectedRegions.Add(region);
            }
            if (selectedRegions.Count == 0)
            {
                error = "ROI 組「" + roiGroup.DisplayName + "」沒有指定共用 ROI，沒有開始運算。";
                return false;
            }

            foreach (ObjectDefinitionDetectedObject detectedObject in (objects ??
                new List<ObjectDefinitionDetectedObject>()).Where(item => item != null)
                .GroupBy(item => item.Number)
                .Select(group => group.First()))
            {
                List<RectangleF> normalizedRegions = selectedRegions
                    .Select(region => RectangleF.FromLTRB(
                        ClampUnit((float)region.Left),
                        ClampUnit((float)region.Top),
                        ClampUnit((float)region.Right),
                        ClampUnit((float)region.Bottom)))
                    .Where(region => region.Width > 0 && region.Height > 0)
                    .ToList();
                if (normalizedRegions.Count == 0)
                {
                    continue;
                }
                workItems.Add(new ObjectDetectionInspectionRegionWorkItem
                {
                    GroupId = roiGroup.Id,
                    Regions = selectedRegions,
                    DetectedObject = detectedObject,
                    NormalizedRegions = normalizedRegions
                });
            }
            if (workItems.Count == 0)
            {
                error = "沒有已找到的物件可供套用 ROI 組「" + roiGroup.DisplayName + "」。";
                return false;
            }
            return true;
        }

        private bool TryValidateObjectDetectionDefectRoiGroupMembers(
            ObjectDetectionParameterSettings parameter,
            IEnumerable<ObjectDetectionDefectCoreSettings> cores,
            bool includeFrequency1,
            bool includeFrequency2,
            IList<ObjectDefinitionDetectedObject> objects,
            out Dictionary<string, List<ObjectDetectionInspectionRegionWorkItem>> workItemsByGroupId,
            out string error)
        {
            workItemsByGroupId = new Dictionary<string, List<ObjectDetectionInspectionRegionWorkItem>>(
                StringComparer.Ordinal);
            error = null;
            var groups = new List<ObjectDetectionRoiGroupSettings>();
            foreach (ObjectDetectionDefectCoreSettings core in cores ??
                Enumerable.Empty<ObjectDetectionDefectCoreSettings>())
            {
                AddObjectDetectionRoiGroupToList(
                    groups,
                    FindObjectDetectionRoiGroup(parameter, core.RoiGroupId));
            }
            ObjectDetectionFrequencySettings frequency2 =
                parameter.DefectFrequency2Settings ?? new ObjectDetectionFrequencySettings();
            if (includeFrequency1 && parameter.DefectFrequencyEnabled)
            {
                AddObjectDetectionRoiGroupToList(
                    groups,
                    FindObjectDetectionRoiGroup(parameter, parameter.DefectFrequencyRoiGroupId));
            }
            if (includeFrequency2 && frequency2.Enabled)
            {
                AddObjectDetectionRoiGroupToList(
                    groups,
                    FindObjectDetectionRoiGroup(parameter, frequency2.RoiGroupId));
            }

            foreach (ObjectDetectionRoiGroupSettings roiGroup in groups)
            {
                if (!string.Equals(roiGroup.ObjectDefinitionId, parameter.ObjectDefinitionId,
                    StringComparison.Ordinal))
                {
                    error = "ROI 組「" + roiGroup.DisplayName + "」所屬的物件定義與目前參數不一致。";
                    return false;
                }
                if (!TryResolveObjectDetectionRoiGroupMembers(
                    parameter,
                    roiGroup.Id,
                    objects,
                    out List<ObjectDetectionInspectionRegionWorkItem> groupWorkItems,
                    out error))
                {
                    return false;
                }
                workItemsByGroupId[roiGroup.Id] = groupWorkItems;
            }
            return true;
        }

        private static void AddObjectDetectionRoiGroupToList(
            IList<ObjectDetectionRoiGroupSettings> groups,
            ObjectDetectionRoiGroupSettings roiGroup)
        {
            if (groups != null && roiGroup != null && !groups.Contains(roiGroup))
            {
                groups.Add(roiGroup);
            }
        }

        private static string CreateObjectDetectionRoiGroupObjectKey(
            string roiGroupId,
            int objectNumber)
        {
            return (roiGroupId ?? string.Empty) + ":" +
                objectNumber.ToString(CultureInfo.InvariantCulture);
        }

        private static string CreateObjectDetectionRoiGroupSignature(
            ObjectDetectionParameterSettings parameter,
            string roiGroupId)
        {
            ObjectDetectionRoiGroupSettings roiGroup =
                FindObjectDetectionRoiGroup(parameter, roiGroupId);
            return roiGroup == null
                ? string.Empty
                : string.Join(":", new[]
                {
                    roiGroup.Id ?? string.Empty,
                    roiGroup.ObjectDefinitionId ?? string.Empty,
                    string.Join(",", (roiGroup.RoiIds ?? new List<string>())
                        .Where(id => !string.IsNullOrWhiteSpace(id))
                        .Distinct(StringComparer.Ordinal)
                        .OrderBy(id => id, StringComparer.Ordinal)
                        .Select(id =>
                        {
                            ObjectDetectionInspectionRegionSettings region =
                                (parameter.DefectInspectionRegions ??
                                    new List<ObjectDetectionInspectionRegionSettings>())
                                .FirstOrDefault(item => item != null &&
                                    string.Equals(item.Id, id, StringComparison.Ordinal));
                            return region == null
                                ? id + ":missing"
                                : string.Join(":", new[]
                                {
                                    id,
                                    region.Left.ToString("R", CultureInfo.InvariantCulture),
                                    region.Top.ToString("R", CultureInfo.InvariantCulture),
                                    region.Right.ToString("R", CultureInfo.InvariantCulture),
                                    region.Bottom.ToString("R", CultureInfo.InvariantCulture)
                                });
                        }))
                });
        }

        private Control BuildObjectDetectionDefectInspectionRegionPanel(
            ObjectDetectionParameterSettings parameter)
        {
            if (!string.Equals(
                    objectDetectionDefectRegionDraftParameterId,
                    parameter.Id,
                    StringComparison.Ordinal))
            {
                ResetObjectDetectionDefectRegionDraft();
                objectDetectionDefectRegionDraftParameterId = parameter.Id;
            }

            var group = new GroupBox
            {
                Dock = DockStyle.Top,
                Height = 214,
                Text = "檢測範圍",
                Padding = new Padding(8, 18, 8, 6)
            };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            objectDetectionDefectRegionRoiSelector = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Margin = new Padding(0, 0, 0, 2)
            };
            objectDetectionDefectRegionRoiSelector.SelectedIndexChanged += delegate
            {
                if (isRefreshingObjectDetectionInspectionRegionSelector)
                {
                    return;
                }
                LoadObjectDetectionInspectionRegionForEditing(parameter);
            };

            var nameRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            nameRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));
            nameRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var nameLabel = new Label
            {
                Dock = DockStyle.Fill,
                Text = "ROI 名稱",
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = Padding.Empty
            };
            objectDetectionDefectRegionNameTextBox = new TextBox
            {
                Dock = DockStyle.Fill,
                MaxLength = 64,
                Margin = new Padding(0, 1, 0, 1)
            };
            nameRow.Controls.Add(nameLabel, 0, 0);
            nameRow.Controls.Add(objectDetectionDefectRegionNameTextBox, 1, 0);
            var instruction = new Label
            {
                Dock = DockStyle.Fill,
                Text = "名稱需唯一；ROI 會依各物件框的位置與比例套用到所有物件。",
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.FromArgb(75, 83, 95)
            };
            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            objectDetectionDefectRegionDrawButton = new Button
            {
                AutoSize = false,
                Width = 104,
                Height = 27,
                Text = "框選 ROI",
                UseVisualStyleBackColor = true
            };
            objectDetectionDefectRegionApplyButton = new Button
            {
                AutoSize = false,
                Width = 62,
                Height = 27,
                Text = "套用",
                UseVisualStyleBackColor = true
            };
            objectDetectionDefectRegionCancelButton = new Button
            {
                AutoSize = false,
                Width = 62,
                Height = 27,
                Text = "取消",
                UseVisualStyleBackColor = true
            };
            objectDetectionDefectRegionClearButton = new Button
            {
                AutoSize = false,
                Width = 62,
                Height = 27,
                Text = "清除",
                UseVisualStyleBackColor = true
            };
            objectDetectionDefectRegionDrawButton.Click +=
                ObjectDetectionDefectRegionDrawButton_Click;
            objectDetectionDefectRegionApplyButton.Click +=
                ObjectDetectionDefectRegionApplyButton_Click;
            objectDetectionDefectRegionCancelButton.Click +=
                ObjectDetectionDefectRegionCancelButton_Click;
            objectDetectionDefectRegionClearButton.Click +=
                ObjectDetectionDefectRegionClearButton_Click;
            buttons.Controls.Add(objectDetectionDefectRegionDrawButton);
            buttons.Controls.Add(objectDetectionDefectRegionApplyButton);
            buttons.Controls.Add(objectDetectionDefectRegionCancelButton);
            buttons.Controls.Add(objectDetectionDefectRegionClearButton);

            objectDetectionDefectRegionStatusLabel = new Label
            {
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.FromArgb(75, 83, 95)
            };
            layout.Controls.Add(objectDetectionDefectRegionRoiSelector, 0, 0);
            layout.Controls.Add(nameRow, 0, 1);
            layout.Controls.Add(instruction, 0, 2);
            layout.Controls.Add(buttons, 0, 3);
            layout.Controls.Add(objectDetectionDefectRegionStatusLabel, 0, 4);
            group.Controls.Add(layout);

            RefreshObjectDetectionInspectionRegionSelector(parameter, string.Empty);
            UpdateObjectDetectionDefectInspectionRegionControls(parameter);
            return group;
        }

        private void RefreshObjectDetectionInspectionRegionSelector(
            ObjectDetectionParameterSettings parameter,
            string selectedRoiId)
        {
            if (objectDetectionDefectRegionRoiSelector == null ||
                objectDetectionDefectRegionRoiSelector.IsDisposed)
            {
                return;
            }

            isRefreshingObjectDetectionInspectionRegionSelector = true;
            try
            {
                ComboBox selector = objectDetectionDefectRegionRoiSelector;
                selector.BeginUpdate();
                selector.Items.Clear();
                selector.Items.Add(new ObjectDetectionInspectionRegionChoice(
                    string.Empty,
                    "（新增 ROI）"));
                if (parameter != null)
                {
                    foreach (ObjectDetectionInspectionRegionSettings region in
                        (parameter.DefectInspectionRegions ??
                            new List<ObjectDetectionInspectionRegionSettings>())
                        .Where(region => region != null &&
                            string.Equals(region.ObjectDefinitionId,
                                parameter.ObjectDefinitionId, StringComparison.Ordinal))
                        .OrderBy(region => region.DisplayName, StringComparer.CurrentCulture))
                    {
                        selector.Items.Add(new ObjectDetectionInspectionRegionChoice(
                            region.Id,
                            region.DisplayName));
                    }
                }
                ObjectDetectionInspectionRegionChoice selected = selector.Items
                    .Cast<ObjectDetectionInspectionRegionChoice>()
                    .FirstOrDefault(item => string.Equals(
                        item.RoiId,
                        selectedRoiId ?? string.Empty,
                        StringComparison.Ordinal));
                selector.SelectedItem = selected ?? selector.Items[0];
                selector.EndUpdate();
            }
            finally
            {
                isRefreshingObjectDetectionInspectionRegionSelector = false;
            }
        }

        private ObjectDetectionInspectionRegionSettings GetSelectedObjectDetectionInspectionRegion(
            ObjectDetectionParameterSettings parameter)
        {
            ObjectDetectionInspectionRegionChoice choice =
                objectDetectionDefectRegionRoiSelector == null
                    ? null
                    : objectDetectionDefectRegionRoiSelector.SelectedItem
                        as ObjectDetectionInspectionRegionChoice;
            return parameter == null || choice == null || string.IsNullOrWhiteSpace(choice.RoiId)
                ? null
                : (parameter.DefectInspectionRegions ??
                    new List<ObjectDetectionInspectionRegionSettings>())
                    .FirstOrDefault(region => region != null &&
                        string.Equals(region.Id, choice.RoiId, StringComparison.Ordinal));
        }

        private void LoadObjectDetectionInspectionRegionForEditing(
            ObjectDetectionParameterSettings parameter)
        {
            if (objectDetectionDefectRegionDrawMode || objectDetectionDefectRegionIsDrawing ||
                objectDetectionDefectRegionIsResizing)
            {
                ResetObjectDetectionDefectRegionDraft();
            }
            ObjectDetectionInspectionRegionSettings selectedRegion =
                GetSelectedObjectDetectionInspectionRegion(parameter);
            if (selectedRegion == null)
            {
                objectDetectionDefectRegionDraftRoiId = string.Empty;
                objectDetectionDefectRegionDraftConfigured = false;
                if (objectDetectionDefectRegionNameTextBox != null)
                {
                    objectDetectionDefectRegionNameTextBox.Text =
                        GetNextObjectDetectionInspectionRegionName(parameter);
                }
                UpdateObjectDetectionDefectInspectionRegionControls(parameter);
                InvalidateObjectDetectionDefectRegionDisplay();
                return;
            }

            ObjectDefinitionDetectedObject owner;
            if (!TryGetSelectedObjectDetectionObject(out owner) &&
                !TryGetObjectDetectionObjectByNumber(
                    parameter,
                    selectedRegion.ReferenceObjectNumber,
                    out owner) &&
                !TryGetFirstObjectDetectionObject(parameter, out owner))
            {
                SetObjectDetectionDefectRegionStatus("目前沒有已找到的物件可供編輯共用 ROI。 ");
                return;
            }
            objectDetectionDefectRegionDraftParameterId = parameter.Id;
            objectDetectionDefectRegionDraftRoiId = selectedRegion.Id;
            objectDetectionDefectRegionDraftObjectNumber = owner.Number;
            objectDetectionDefectRegionDraft = RectangleF.FromLTRB(
                ClampUnit((float)selectedRegion.Left),
                ClampUnit((float)selectedRegion.Top),
                ClampUnit((float)selectedRegion.Right),
                ClampUnit((float)selectedRegion.Bottom));
            objectDetectionDefectRegionDraftConfigured = true;
            if (objectDetectionDefectRegionNameTextBox != null)
            {
                objectDetectionDefectRegionNameTextBox.Text = selectedRegion.DisplayName;
            }
            FocusObjectDetectionImage(owner.Bounds);
            UpdateObjectDetectionDefectInspectionRegionControls(parameter);
            InvalidateObjectDetectionDefectRegionDisplay();
        }

        private bool TryGetObjectDetectionObjectByNumber(
            ObjectDetectionParameterSettings parameter,
            int objectNumber,
            out ObjectDefinitionDetectedObject detectedObject)
        {
            detectedObject = null;
            if (parameter == null || objectNumber <= 0 ||
                string.IsNullOrWhiteSpace(parameter.ObjectDefinitionId))
            {
                return false;
            }
            ObjectDefinitionSettings definition = FindObjectDefinition(parameter.ObjectDefinitionId);
            if (definition == null)
            {
                return false;
            }
            string signature = CreateObjectDefinitionProcessingSignature(definition);
            if (!HasCompletedObjectDefinitionResult(definition, signature))
            {
                return false;
            }
            detectedObject = SnapshotCompletedObjectDefinitionObjects(definition, signature)
                .FirstOrDefault(item => item != null && item.Number == objectNumber);
            return detectedObject != null;
        }

        private bool TryGetFirstObjectDetectionObject(
            ObjectDetectionParameterSettings parameter,
            out ObjectDefinitionDetectedObject detectedObject)
        {
            detectedObject = GetObjectDetectionObjectsForParameter(parameter)
                .FirstOrDefault(item => item != null);
            return detectedObject != null;
        }

        private List<ObjectDefinitionDetectedObject> GetObjectDetectionObjectsForParameter(
            ObjectDetectionParameterSettings parameter)
        {
            if (parameter == null || string.IsNullOrWhiteSpace(parameter.ObjectDefinitionId))
            {
                return new List<ObjectDefinitionDetectedObject>();
            }
            ObjectDefinitionSettings definition = FindObjectDefinition(parameter.ObjectDefinitionId);
            if (definition == null)
            {
                return new List<ObjectDefinitionDetectedObject>();
            }
            string signature = CreateObjectDefinitionProcessingSignature(definition);
            return !HasCompletedObjectDefinitionResult(definition, signature)
                ? new List<ObjectDefinitionDetectedObject>()
                : SnapshotCompletedObjectDefinitionObjects(definition, signature)
                    .Where(item => item != null)
                    .ToList();
        }

        private static string GetNextObjectDetectionInspectionRegionName(
            ObjectDetectionParameterSettings parameter)
        {
            List<ObjectDetectionInspectionRegionSettings> regions = parameter == null
                ? new List<ObjectDetectionInspectionRegionSettings>()
                : parameter.DefectInspectionRegions ??
                    new List<ObjectDetectionInspectionRegionSettings>();
            int suffix = 1;
            string name;
            do
            {
                name = "ROI " + suffix.ToString(CultureInfo.InvariantCulture);
                suffix++;
            }
            while (regions.Any(region => region != null && string.Equals(
                region.DisplayName,
                name,
                StringComparison.OrdinalIgnoreCase)));
            return name;
        }

        private bool TryGetObjectDetectionDefectRegionInteractionObject(
            out ObjectDefinitionDetectedObject detectedObject)
        {
            ObjectDetectionParameterSettings parameter =
                FindObjectDetectionParameter(activeObjectDetectionParameterId);
            if (!string.IsNullOrWhiteSpace(objectDetectionDefectRegionDraftRoiId) &&
                TryGetObjectDetectionObjectByNumber(
                    parameter,
                    objectDetectionDefectRegionDraftObjectNumber,
                    out detectedObject))
            {
                return true;
            }
            if ((objectDetectionDefectRegionDrawMode || objectDetectionDefectRegionIsDrawing ||
                objectDetectionDefectRegionIsResizing) &&
                objectDetectionDefectRegionDraftObjectNumber > 0 &&
                TryGetObjectDetectionObjectByNumber(
                    parameter,
                    objectDetectionDefectRegionDraftObjectNumber,
                    out detectedObject))
            {
                return true;
            }
            return TryGetSelectedObjectDetectionObject(out detectedObject);
        }

        private Control BuildObjectDetectionDefectExecutionPanel(
            ObjectDetectionParameterSettings parameter)
        {
            var panel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 38,
                Padding = new Padding(8, 4, 8, 2)
            };
            var executionOptions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                FlowDirection = FlowDirection.LeftToRight
            };
            objectDetectionDefectParallelExecutionCheckBox = new CheckBox
            {
                AutoSize = true,
                Text = "平行運算（物件 x 啟用項目）",
                Checked = parameter.DefectParallelExecutionEnabled,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 6, 8, 0)
            };
            objectDetectionDefectParallelExecutionCheckBox.CheckedChanged += delegate
            {
                ObjectDetectionParameterSettings current = FindObjectDetectionParameter(parameter.Id);
                if (current == null)
                {
                    return;
                }
                current.DefectParallelExecutionEnabled =
                    objectDetectionDefectParallelExecutionCheckBox.Checked;
                SaveSystemParameters();
            };
            objectDetectionDefectRunButton = new Button
            {
                AutoSize = false,
                Width = 128,
                Height = 27,
                Text = "執行缺陷檢測",
                UseVisualStyleBackColor = true,
                Margin = new Padding(0, 2, 0, 0)
            };
            objectDetectionDefectRunButton.Click += async delegate
            {
                ObjectDetectionParameterSettings current =
                    FindObjectDetectionParameter(parameter.Id);
                if (current != null)
                {
                    await RunObjectDetectionDefectProcessingAsync(current.Id, null);
                }
            };
            executionOptions.Controls.Add(objectDetectionDefectParallelExecutionCheckBox);
            executionOptions.Controls.Add(objectDetectionDefectRunButton);
            panel.Controls.Add(executionOptions);
            return panel;
        }

        private void ObjectDetectionDefectRegionDrawButton_Click(object sender, EventArgs e)
        {
            if (objectDetectionDefectRegionDrawMode)
            {
                objectDetectionDefectRegionDrawMode = false;
                objectDetectionDefectRegionIsDrawing = false;
                objectDetectionDefectRegionIsResizing = false;
                objectDetectionDefectRegionDrawStart = Point.Empty;
                if (objectDetectionDefectDisplayControl != null)
                {
                    objectDetectionDefectDisplayControl.ReleaseViewerPointer();
                }
                objectDetectionDefectRegionDrawButton.Text = "框選 ROI";
                SetObjectDetectionDefectRegionStatus("已停止編輯；尚未套用的範圍仍可套用或取消。");
                InvalidateObjectDetectionDefectRegionDisplay();
                return;
            }

            ObjectDetectionParameterSettings parameter = GetObjectDetectionParameterForDisplay();
            if (parameter == null)
            {
                SetObjectDetectionDefectRegionStatus("找不到目前檢測參數。");
                return;
            }

            ObjectDetectionInspectionRegionSettings selectedRegion =
                GetSelectedObjectDetectionInspectionRegion(parameter);
            ObjectDefinitionDetectedObject selectedObject = null;
            if (selectedRegion != null)
            {
                if (!TryGetSelectedObjectDetectionObject(out selectedObject) &&
                    !TryGetObjectDetectionObjectByNumber(
                        parameter,
                        selectedRegion.ReferenceObjectNumber,
                        out selectedObject) &&
                    !TryGetFirstObjectDetectionObject(parameter, out selectedObject))
                {
                    SetObjectDetectionDefectRegionStatus(
                        "目前沒有已找到的物件可供編輯共用 ROI。 ");
                    return;
                }
                objectDetectionDefectRegionDraftParameterId = parameter.Id;
                objectDetectionDefectRegionDraftRoiId = selectedRegion.Id;
                objectDetectionDefectRegionDraftObjectNumber = selectedObject.Number;
                objectDetectionDefectRegionDraft = RectangleF.FromLTRB(
                    ClampUnit((float)selectedRegion.Left),
                    ClampUnit((float)selectedRegion.Top),
                    ClampUnit((float)selectedRegion.Right),
                    ClampUnit((float)selectedRegion.Bottom));
                objectDetectionDefectRegionDraftConfigured = true;
                if (objectDetectionDefectRegionNameTextBox != null)
                {
                    objectDetectionDefectRegionNameTextBox.Text = selectedRegion.DisplayName;
                }
            }
            else
            {
                if (!TryGetSelectedObjectDetectionObject(out selectedObject))
                {
                    SetObjectDetectionDefectRegionStatus("請先選擇已找到的物件序號。");
                    return;
                }
                objectDetectionDefectRegionDraftRoiId = string.Empty;
                objectDetectionDefectRegionDraftConfigured = false;
                objectDetectionDefectRegionDraftParameterId = parameter.Id;
                objectDetectionDefectRegionDraftObjectNumber = selectedObject.Number;
                objectDetectionDefectRegionDraft = RectangleF.Empty;
                if (objectDetectionDefectRegionNameTextBox != null)
                {
                    objectDetectionDefectRegionNameTextBox.Text =
                        GetNextObjectDetectionInspectionRegionName(parameter);
                }
            }

            if (IsImageDisplayUpdateSuppressed)
            {
                SetObjectDetectionDefectRegionStatus("目前勾選了不顯示畫面，請先取消勾選再框選。");
                return;
            }

            if (leftImageTabControl == null || objectDetectionDefectDisplayTabPage == null)
            {
                SetObjectDetectionDefectRegionStatus("缺陷顯示畫面尚未準備完成。");
                return;
            }

            leftImageTabControl.SelectedTab = objectDetectionDefectDisplayTabPage;
            RefreshObjectDetectionDefectDisplay();
            if (objectDetectionDefectDisplayControl == null ||
                !objectDetectionDefectDisplayControl.HasImage ||
                !string.Equals(
                    objectDetectionDefectDisplayParameterId,
                    parameter.Id,
                    StringComparison.Ordinal) ||
                objectDetectionDefectDisplayImageGeneration != imageSourceGeneration)
            {
                SetObjectDetectionDefectRegionStatus(
                    "平場校正後的缺陷顯示影像尚未就緒；請確認校正結果後再試。 ");
                return;
            }

            FocusObjectDetectionImage(selectedObject.Bounds);
            objectDetectionDefectRegionDrawMode = true;
            objectDetectionDefectRegionIsDrawing = false;
            objectDetectionDefectRegionIsResizing = false;
            objectDetectionDefectRegionDrawButton.Text = "停止框選";
            UpdateObjectDetectionDefectInspectionRegionControls(parameter);
            SetObjectDetectionDefectRegionStatus(selectedRegion == null
                ? "以物件 " + selectedObject.Number.ToString(CultureInfo.InvariantCulture) +
                    " 為參考：Ctrl 拖曳新增共用 ROI；放開後命名並套用。"
                : selectedRegion.DisplayName + "：Ctrl 拖曳可調整位置或框線；放開後按「套用」。");
            InvalidateObjectDetectionDefectRegionDisplay();
        }

        private void ObjectDetectionDefectRegionApplyButton_Click(object sender, EventArgs e)
        {
            ObjectDetectionParameterSettings parameter =
                FindObjectDetectionParameter(activeObjectDetectionParameterId);
            if (parameter == null || !objectDetectionDefectRegionDraftConfigured ||
                !string.Equals(
                    objectDetectionDefectRegionDraftParameterId,
                    parameter.Id,
                    StringComparison.Ordinal))
            {
                SetObjectDetectionDefectRegionStatus("請先完成框選，再套用檢測範圍。");
                return;
            }

            if (string.IsNullOrWhiteSpace(parameter.ObjectDefinitionId))
            {
                SetObjectDetectionDefectRegionStatus("目前檢測參數尚未指定物件定義來源。");
                return;
            }

            string displayName = objectDetectionDefectRegionNameTextBox == null
                ? string.Empty
                : objectDetectionDefectRegionNameTextBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(displayName))
            {
                SetObjectDetectionDefectRegionStatus("請輸入檢測 ROI 名稱；名稱不可空白。 ");
                objectDetectionDefectRegionNameTextBox?.Focus();
                return;
            }

            parameter.DefectInspectionRegions = parameter.DefectInspectionRegions ??
                new List<ObjectDetectionInspectionRegionSettings>();
            ObjectDetectionInspectionRegionSettings region = parameter.DefectInspectionRegions
                .FirstOrDefault(item => item != null &&
                    !string.IsNullOrWhiteSpace(objectDetectionDefectRegionDraftRoiId) &&
                    string.Equals(item.Id, objectDetectionDefectRegionDraftRoiId,
                        StringComparison.Ordinal));
            bool geometryChanged = region != null &&
                (!string.Equals(region.ObjectDefinitionId, parameter.ObjectDefinitionId,
                    StringComparison.Ordinal) ||
                region.Left != objectDetectionDefectRegionDraft.Left ||
                region.Top != objectDetectionDefectRegionDraft.Top ||
                region.Right != objectDetectionDefectRegionDraft.Right ||
                region.Bottom != objectDetectionDefectRegionDraft.Bottom);
            if (parameter.DefectInspectionRegions.Any(item => item != null &&
                (region == null || !string.Equals(item.Id, region.Id, StringComparison.Ordinal)) &&
                string.Equals(item.DisplayName?.Trim(), displayName,
                    StringComparison.OrdinalIgnoreCase)))
            {
                SetObjectDetectionDefectRegionStatus(
                    "檢測 ROI 名稱「" + displayName + "」已存在；請使用唯一名稱。 ");
                objectDetectionDefectRegionNameTextBox?.Focus();
                objectDetectionDefectRegionNameTextBox?.SelectAll();
                return;
            }
            if (region == null)
            {
                region = new ObjectDetectionInspectionRegionSettings
                {
                    DisplayName = displayName
                };
                parameter.DefectInspectionRegions.Add(region);
            }
            region.DisplayName = displayName;
            region.ObjectDefinitionId = parameter.ObjectDefinitionId;
            region.ObjectNumber = objectDetectionDefectRegionDraftObjectNumber;
            region.ReferenceObjectNumber = objectDetectionDefectRegionDraftObjectNumber;
            region.SharedAcrossObjects = true;
            region.Left = objectDetectionDefectRegionDraft.Left;
            region.Top = objectDetectionDefectRegionDraft.Top;
            region.Right = objectDetectionDefectRegionDraft.Right;
            region.Bottom = objectDetectionDefectRegionDraft.Bottom;
            parameter.DefectInspectionRegionConfigured = parameter.DefectInspectionRegions.Count > 0;
            parameter.DefectInspectionRegionObjectDefinitionId = parameter.ObjectDefinitionId;
            parameter.DefectInspectionRegionReferenceObjectNumber = region.ObjectNumber;
            parameter.DefectInspectionRegionLeft = region.Left;
            parameter.DefectInspectionRegionTop = region.Top;
            parameter.DefectInspectionRegionRight = region.Right;
            parameter.DefectInspectionRegionBottom = region.Bottom;
            objectDetectionDefectRegionDraftRoiId = region.Id;

            SaveSystemParameters();
            objectDetectionDefectRegionDrawMode = false;
            objectDetectionDefectRegionIsDrawing = false;
            objectDetectionDefectRegionIsResizing = false;
            objectDetectionDefectRegionResizeEdges = ObjectDetectionDefectRegionEdges.None;
            objectDetectionDefectRegionDraftConfigured = false;
            objectDetectionDefectRegionDrawStart = Point.Empty;
            if (objectDetectionDefectDisplayControl != null)
            {
                objectDetectionDefectDisplayControl.ReleaseViewerPointer();
            }
            objectDetectionDefectRegionDrawButton.Text = "框選 ROI";
            RefreshObjectDetectionInspectionRegionSelector(parameter, region.Id);
            RefreshObjectDetectionDefectRoiGroupManager(
                parameter,
                GetSelectedObjectDetectionRoiGroup(parameter)?.Id);
            if (geometryChanged)
            {
                foreach (ObjectDetectionRoiGroupSettings affectedGroup in
                    (parameter.DefectInspectionRoiGroups ??
                        new List<ObjectDetectionRoiGroupSettings>())
                    .Where(group => group != null && group.RoiIds != null &&
                        group.RoiIds.Contains(region.Id, StringComparer.Ordinal))
                    .ToList())
                {
                    InvalidateObjectDetectionDefectRoiGroupResults(parameter, affectedGroup.Id);
                }
            }
            SetObjectDetectionDefectRegionStatus(
                "已保存共用 ROI「" + region.DisplayName + "」；會套用到所有已找到物件，並可加入 ROI 組。 ");
            UpdateObjectDetectionDefectInspectionRegionControls(parameter);
            InvalidateObjectDetectionDefectRegionDisplay();
            if (statusLabel != null)
            {
                statusLabel.Text = parameter.DisplayName + "：檢測範圍已套用並保存";
            }
        }

        private void ObjectDetectionDefectRegionCancelButton_Click(object sender, EventArgs e)
        {
            ResetObjectDetectionDefectRegionDraft();
            ObjectDetectionParameterSettings parameter =
                FindObjectDetectionParameter(activeObjectDetectionParameterId);
            UpdateObjectDetectionDefectInspectionRegionControls(parameter);
            SetObjectDetectionDefectRegionStatus("已取消尚未套用的檢測範圍。");
            InvalidateObjectDetectionDefectRegionDisplay();
        }

        private void ObjectDetectionDefectRegionClearButton_Click(object sender, EventArgs e)
        {
            ObjectDetectionParameterSettings parameter =
                FindObjectDetectionParameter(activeObjectDetectionParameterId);
            if (parameter == null)
            {
                return;
            }

            ObjectDetectionInspectionRegionSettings selectedRegion =
                GetSelectedObjectDetectionInspectionRegion(parameter);
            if (selectedRegion != null &&
                MessageBox.Show(
                    this,
                    "確定刪除共用 ROI「" + selectedRegion.DisplayName + "」嗎？它也會從所有範圍組中移除。",
                    "刪除檢測 ROI",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            ResetObjectDetectionDefectRegionDraft();
            if (selectedRegion != null)
            {
                parameter.DefectInspectionRegions.Remove(selectedRegion);
                foreach (ObjectDetectionRoiGroupSettings group in
                    parameter.DefectInspectionRoiGroups ?? new List<ObjectDetectionRoiGroupSettings>())
                {
                    if (group != null && group.RoiIds != null)
                    {
                        group.RoiIds.RemoveAll(id => string.Equals(
                            id, selectedRegion.Id, StringComparison.Ordinal));
                    }
                }
            }
            parameter.DefectInspectionRegionConfigured =
                parameter.DefectInspectionRegions != null &&
                parameter.DefectInspectionRegions.Count > 0;
            SaveSystemParameters();
            RefreshObjectDetectionInspectionRegionSelector(parameter, string.Empty);
            RefreshObjectDetectionDefectRoiGroupManager(
                parameter,
                GetSelectedObjectDetectionRoiGroup(parameter)?.Id);
            InvalidateObjectDetectionDefectRegionResults(parameter);
            UpdateObjectDetectionDefectInspectionRegionControls(parameter);
            SetObjectDetectionDefectRegionStatus(selectedRegion == null
                ? "目前沒有選取 ROI。"
                : "已刪除共用 ROI，並從相關範圍組移除。");
            InvalidateObjectDetectionDefectRegionDisplay();
        }

        private void ObjectDetectionDefectDisplayControl_ImageMouseDown(
            object sender,
            ImageMouseEventArgs e)
        {
            if (!objectDetectionDefectRegionDrawMode || e == null ||
                e.Button != MouseButtons.Left ||
                (e.Modifiers & Keys.Control) == 0 ||
                !e.IsInsideImage)
            {
                return;
            }

            ObjectDefinitionDetectedObject selectedObject;
            if (!TryGetObjectDetectionDefectRegionInteractionObject(out selectedObject))
            {
                SetObjectDetectionDefectRegionStatus("目前 ROI 所屬物件不存在；請重新執行物件定義。");
                return;
            }

            ObjectDetectionMeasurementFrame frame =
                CreateObjectDetectionMeasurementFrame(selectedObject);
            PointF local = frame.ToNormalizedLocal(
                e.ImageLocation.X,
                e.ImageLocation.Y);
            e.Handled = true;
            if (!IsObjectDetectionDefectRegionPointInsideRoi(local))
            {
                SetObjectDetectionDefectRegionStatus("請從綠色 ROI 框內開始拖曳。");
                return;
            }

            ObjectDetectionParameterSettings parameter =
                FindObjectDetectionParameter(activeObjectDetectionParameterId);
            RectangleF currentRegion;
            if (TryGetObjectDetectionDefectRegionForEditing(
                    parameter,
                    selectedObject,
                    out currentRegion))
            {
                ObjectDetectionDefectRegionEdges resizeEdges =
                    FindObjectDetectionDefectRegionResizeEdges(
                        local,
                        currentRegion,
                        frame,
                        objectDetectionDefectDisplayControl.ViewState.Zoom);
                if (resizeEdges != ObjectDetectionDefectRegionEdges.None)
                {
                    objectDetectionDefectRegionDraft = currentRegion;
                    objectDetectionDefectRegionDraftConfigured = true;
                    objectDetectionDefectRegionDraftParameterId = activeObjectDetectionParameterId;
                    objectDetectionDefectRegionDraftObjectNumber = selectedObject.Number;
                    objectDetectionDefectRegionResizeEdges = resizeEdges;
                    objectDetectionDefectRegionIsResizing = true;
                    objectDetectionDefectDisplayControl.CaptureViewerPointer();
                    objectDetectionDefectDisplayControl.SetViewerCursor(
                        GetObjectDetectionDefectRegionResizeCursor(resizeEdges));
                    SetObjectDetectionDefectRegionStatus(
                        "調整中：拖曳框線或角落，放開後按「套用」保存。");
                    InvalidateObjectDetectionDefectRegionDisplay();
                    return;
                }
            }

            objectDetectionDefectRegionDraftConfigured = false;
            objectDetectionDefectRegionResizeEdges = ObjectDetectionDefectRegionEdges.None;
            objectDetectionDefectRegionIsDrawing = true;
            objectDetectionDefectRegionDrawStart = e.ImageLocation;
            objectDetectionDefectRegionDrawCurrent = e.ImageLocation;
            objectDetectionDefectDisplayControl.CaptureViewerPointer();
            objectDetectionDefectDisplayControl.SetViewerCursor(Cursors.Cross);
            InvalidateObjectDetectionDefectRegionDisplay();
        }

        private void ObjectDetectionDefectDisplayControl_ImageMouseMove(
            object sender,
            ImageMouseEventArgs e)
        {
            if (e == null)
            {
                return;
            }

            if (objectDetectionDefectRegionIsResizing)
            {
                e.Handled = true;
                ObjectDefinitionDetectedObject selectedObject;
                if (TryGetObjectDetectionDefectRegionInteractionObject(out selectedObject))
                {
                    ObjectDetectionMeasurementFrame frame =
                        CreateObjectDetectionMeasurementFrame(selectedObject);
                    PointF local = frame.ToNormalizedLocal(
                        e.ImageLocation.X,
                        e.ImageLocation.Y);
                    UpdateObjectDetectionDefectRegionResize(local, frame);
                    e.Handled = true;
                    InvalidateObjectDetectionDefectRegionDisplay();
                }

                return;
            }

            if (objectDetectionDefectRegionIsDrawing)
            {
                objectDetectionDefectRegionDrawCurrent = e.ImageLocation;
                e.Handled = true;
                InvalidateObjectDetectionDefectRegionDisplay();
                return;
            }

            UpdateObjectDetectionDefectRegionHoverCursor(e);
        }

        private void ObjectDetectionDefectDisplayControl_ImageMouseUp(
            object sender,
            ImageMouseEventArgs e)
        {
            if ((!objectDetectionDefectRegionIsDrawing &&
                !objectDetectionDefectRegionIsResizing) || e == null ||
                e.Button != MouseButtons.Left)
            {
                return;
            }

            e.Handled = true;
            objectDetectionDefectDisplayControl.ReleaseViewerPointer();
            if (objectDetectionDefectRegionIsResizing)
            {
                ObjectDefinitionDetectedObject resizedObject;
                if (TryGetObjectDetectionDefectRegionInteractionObject(out resizedObject))
                {
                    ObjectDetectionMeasurementFrame resizedFrame =
                        CreateObjectDetectionMeasurementFrame(resizedObject);
                    PointF local = resizedFrame.ToNormalizedLocal(
                        e.ImageLocation.X,
                        e.ImageLocation.Y);
                    UpdateObjectDetectionDefectRegionResize(local, resizedFrame);
                }

                objectDetectionDefectRegionIsResizing = false;
                objectDetectionDefectRegionResizeEdges = ObjectDetectionDefectRegionEdges.None;
                SetObjectDetectionDefectRegionDraftStatus("範圍已調整");
                UpdateObjectDetectionDefectInspectionRegionControls(
                    FindObjectDetectionParameter(activeObjectDetectionParameterId));
                InvalidateObjectDetectionDefectRegionDisplay();
                return;
            }

            objectDetectionDefectRegionDrawCurrent = e.ImageLocation;
            objectDetectionDefectRegionIsDrawing = false;
            ObjectDefinitionDetectedObject selectedObject;
            if (!TryGetObjectDetectionDefectRegionInteractionObject(out selectedObject))
            {
                objectDetectionDefectRegionIsResizing = false;
                objectDetectionDefectDisplayControl.ReleaseViewerPointer();
                SetObjectDetectionDefectRegionStatus("ROI 所屬物件已失效，請重新執行物件定義。");
                InvalidateObjectDetectionDefectRegionDisplay();
                return;
            }

            ObjectDetectionMeasurementFrame frame =
                CreateObjectDetectionMeasurementFrame(selectedObject);
            PointF start = frame.ToNormalizedLocal(
                objectDetectionDefectRegionDrawStart.X,
                objectDetectionDefectRegionDrawStart.Y);
            PointF end = frame.ToNormalizedLocal(
                objectDetectionDefectRegionDrawCurrent.X,
                objectDetectionDefectRegionDrawCurrent.Y);
            float left = ClampUnit(Math.Min(start.X, end.X));
            float top = ClampUnit(Math.Min(start.Y, end.Y));
            float right = ClampUnit(Math.Max(start.X, end.X));
            float bottom = ClampUnit(Math.Max(start.Y, end.Y));
            if ((right - left) * frame.Width < 1f ||
                (bottom - top) * frame.Height < 1f)
            {
                SetObjectDetectionDefectRegionStatus("框選範圍太小，請重新拖曳。");
                InvalidateObjectDetectionDefectRegionDisplay();
                return;
            }

            objectDetectionDefectRegionDraft = RectangleF.FromLTRB(
                left,
                top,
                right,
                bottom);
            objectDetectionDefectRegionDraftConfigured = true;
            objectDetectionDefectRegionDraftParameterId = activeObjectDetectionParameterId;
            objectDetectionDefectRegionDraftObjectNumber = selectedObject.Number;
            objectDetectionDefectRegionDrawButton.Text = "停止框選";
            SetObjectDetectionDefectRegionDraftStatus("框選完成");
            UpdateObjectDetectionDefectInspectionRegionControls(
                FindObjectDetectionParameter(activeObjectDetectionParameterId));
            InvalidateObjectDetectionDefectRegionDisplay();
        }

        private void ObjectDetectionDefectDisplayControl_ImageOverlayPaint(
            object sender,
            ImageOverlayPaintEventArgs e)
        {
            ImageDisplayControl display = sender as ImageDisplayControl;
            int displayIndex = GetObjectDetectionDefectDisplayIndex(display);
            if (e == null || !isObjectDetectionParameterImageLayout ||
                leftImageTabControl == null ||
                displayIndex < 0 ||
                leftImageTabControl.SelectedTab != GetObjectDetectionDefectDisplayTabPage(displayIndex))
            {
                return;
            }

            bool deferCoreDetailOverlay =
                (displayIndex < ObjectDetectionDefectCoreKeys.Length ||
                    displayIndex == ObjectDetectionDefectFrequencyDisplayIndex ||
                    displayIndex == ObjectDetectionDefectFrequency2DisplayIndex) &&
                display.IsPanOverlaySettling;
            if (!display.IsViewInteractionInProgress && !deferCoreDetailOverlay)
            {
                if (displayIndex == ObjectDetectionDefectIntegratedDisplayIndex)
                {
                    DrawObjectDetectionDefectCompositeCoreFrames(
                        e.Graphics,
                        e.Zoom,
                        e.Offset,
                        e.VisibleSourceRect);
                }
                else if (displayIndex == ObjectDetectionDefectFrequencyDisplayIndex ||
                    displayIndex == ObjectDetectionDefectFrequency2DisplayIndex)
                {
                    DrawObjectDetectionFrequencyAnomalies(
                        e.Graphics,
                        e.Zoom,
                        e.Offset,
                        e.VisibleSourceRect,
                        displayIndex == ObjectDetectionDefectFrequency2DisplayIndex ? 1 : 0);
                }
                else
                {
                    DrawObjectDetectionDefectCoreResult(
                        e.Graphics,
                        e.Zoom,
                        e.Offset,
                        e.VisibleSourceRect,
                        GetObjectDetectionDefectDisplayCoreKey(displayIndex));
                }
            }

            ObjectDetectionParameterSettings parameter =
                GetObjectDetectionParameterForDisplay();
            if (parameter == null)
            {
                return;
            }

            ObjectDefinitionDetectedObject selectedObject;
            bool hasSelectedObject = TryGetSelectedObjectDetectionObject(out selectedObject);
            if (hasSelectedObject)
            {
                using (var roiPen = new Pen(Color.LimeGreen, 2f))
                {
                    DrawObjectDetectionObjectOutline(
                        e.Graphics,
                        selectedObject,
                        roiPen,
                        e.Zoom,
                        e.Offset);
                }
            }

            string draftRoiId = objectDetectionDefectRegionDraftRoiId ?? string.Empty;
            List<ObjectDefinitionDetectedObject> inspectionObjects =
                GetObjectDetectionObjectsForParameter(parameter);
            IEnumerable<ObjectDetectionInspectionRegionSettings> regionsToDraw =
                parameter.DefectInspectionRegions ??
                    new List<ObjectDetectionInspectionRegionSettings>();
            bool selectedGroupPreview = hasSelectedObject &&
                selectedObjectDetectionNumber > 0 &&
                objectDetectionParameterTabControl != null &&
                !isObjectDetectionResultReviewMode &&
                objectDetectionParameterTabControl.SelectedIndex == 4 &&
                displayIndex >= 0 && displayIndex < ObjectDetectionDefectCoreKeys.Length;
            bool inspectionRegionVisibilityOptionApplies =
                !isObjectDetectionResultReviewMode &&
                objectDetectionParameterTabControl != null &&
                objectDetectionParameterTabControl.SelectedIndex == 4;
            bool showInspectionRegionFrames = !inspectionRegionVisibilityOptionApplies ||
                objectDetectionDefectInspectionRegionVisibleCheckBox == null ||
                objectDetectionDefectInspectionRegionVisibleCheckBox.Checked;
            if (selectedGroupPreview)
            {
                regionsToDraw = Enumerable.Empty<ObjectDetectionInspectionRegionSettings>();
                inspectionObjects = new List<ObjectDefinitionDetectedObject>
                {
                    selectedObject
                };
                string roiGroupId = GetObjectDetectionDefectRoiGroupIdForDisplay(
                    parameter,
                    displayIndex);
                if (!string.IsNullOrWhiteSpace(roiGroupId) &&
                    TryResolveObjectDetectionRoiGroupMembers(
                        parameter,
                        roiGroupId,
                        new[] { selectedObject },
                        out List<ObjectDetectionInspectionRegionWorkItem> selectedGroupItems,
                        out _))
                {
                    ObjectDetectionInspectionRegionWorkItem selectedGroupItem =
                        selectedGroupItems.FirstOrDefault();
                    if (selectedGroupItem != null)
                    {
                        regionsToDraw = selectedGroupItem.Regions;
                    }
                }
            }
            else if (isObjectDetectionResultReviewMode)
            {
                if (hasSelectedObject && selectedObjectDetectionNumber > 0)
                {
                    inspectionObjects = new List<ObjectDefinitionDetectedObject>
                    {
                        selectedObject
                    };
                }
                else
                {
                    regionsToDraw = Enumerable.Empty<ObjectDetectionInspectionRegionSettings>();
                    inspectionObjects = new List<ObjectDefinitionDetectedObject>();
                }
            }

            if (showInspectionRegionFrames)
            {
                foreach (ObjectDetectionInspectionRegionSettings region in regionsToDraw)
                {
                    if (region == null || string.Equals(region.Id, draftRoiId, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    RectangleF savedRegion = RectangleF.FromLTRB(
                        ClampUnit((float)region.Left),
                        ClampUnit((float)region.Top),
                        ClampUnit((float)region.Right),
                        ClampUnit((float)region.Bottom));
                    foreach (ObjectDefinitionDetectedObject inspectionObject in inspectionObjects)
                    {
                        DrawObjectDetectionInspectionRegion(
                            e.Graphics,
                            inspectionObject,
                            savedRegion,
                            e.Zoom,
                            e.Offset,
                            Color.FromArgb(42, 0, 150, 220),
                            Color.DeepSkyBlue);
                    }
                }
            }

            ObjectDefinitionDetectedObject draftObject;
            if (!showInspectionRegionFrames ||
                !TryGetObjectDetectionDefectRegionInteractionObject(out draftObject))
            {
                return;
            }
            RectangleF normalizedRegion;
            if (objectDetectionDefectRegionIsDrawing)
            {
                ObjectDetectionMeasurementFrame frame =
                    CreateObjectDetectionMeasurementFrame(draftObject);
                PointF start = frame.ToNormalizedLocal(
                    objectDetectionDefectRegionDrawStart.X,
                    objectDetectionDefectRegionDrawStart.Y);
                PointF current = frame.ToNormalizedLocal(
                    objectDetectionDefectRegionDrawCurrent.X,
                    objectDetectionDefectRegionDrawCurrent.Y);
                normalizedRegion = RectangleF.FromLTRB(
                    ClampUnit(Math.Min(start.X, current.X)),
                    ClampUnit(Math.Min(start.Y, current.Y)),
                    ClampUnit(Math.Max(start.X, current.X)),
                    ClampUnit(Math.Max(start.Y, current.Y)));
            }
            else if (objectDetectionDefectRegionDraftConfigured &&
                string.Equals(
                    objectDetectionDefectRegionDraftParameterId,
                    activeObjectDetectionParameterId,
                    StringComparison.Ordinal))
            {
                normalizedRegion = objectDetectionDefectRegionDraft;
            }
            else
            {
                return;
            }

            if (normalizedRegion.Width <= 0 || normalizedRegion.Height <= 0)
            {
                return;
            }

            foreach (ObjectDefinitionDetectedObject inspectionObject in inspectionObjects)
            {
                DrawObjectDetectionInspectionRegion(
                    e.Graphics,
                    inspectionObject,
                    normalizedRegion,
                    e.Zoom,
                    e.Offset,
                    Color.FromArgb(48, 255, 166, 0),
                    Color.DarkOrange);
            }
        }

        private string GetObjectDetectionDefectRoiGroupIdForDisplay(
            ObjectDetectionParameterSettings parameter,
            int displayIndex)
        {
            if (parameter == null || displayIndex < 0 ||
                displayIndex >= ObjectDetectionDefectCoreKeys.Length)
            {
                return string.Empty;
            }

            if (objectDetectionDefectCoreDrafts != null &&
                string.Equals(objectDetectionDefectDraftParameterId, parameter.Id,
                    StringComparison.Ordinal) &&
                displayIndex < objectDetectionDefectCoreDrafts.Count)
            {
                return objectDetectionDefectCoreDrafts[displayIndex].RoiGroupId ?? string.Empty;
            }

            EnsureObjectDetectionDefectCores(parameter);
            return parameter.DefectDetectionCores[displayIndex].RoiGroupId ?? string.Empty;
        }

        private static void DrawObjectDetectionInspectionRegion(
            Graphics graphics,
            ObjectDefinitionDetectedObject detectedObject,
            RectangleF normalizedRegion,
            float zoom,
            PointF offset,
            Color fillColor,
            Color lineColor)
        {
            if (graphics == null || detectedObject == null ||
                normalizedRegion.Width <= 0 || normalizedRegion.Height <= 0)
            {
                return;
            }
            DrawObjectDetectionInspectionRegionPolygon(
                graphics,
                CreateObjectDetectionDefectRegionImageCorners(detectedObject, normalizedRegion),
                zoom,
                offset,
                fillColor,
                lineColor);
        }

        private static void DrawObjectDetectionInspectionRegionPolygon(
            Graphics graphics,
            PointF[] imageCorners,
            float zoom,
            PointF offset,
            Color fillColor,
            Color lineColor)
        {
            if (graphics == null || imageCorners == null || imageCorners.Length < 3 || zoom <= 0)
            {
                return;
            }
            PointF[] screenCorners = new PointF[imageCorners.Length];
            for (int index = 0; index < imageCorners.Length; index++)
            {
                screenCorners[index] = new PointF(offset.X + imageCorners[index].X * zoom,
                    offset.Y + imageCorners[index].Y * zoom);
            }
            using (var fill = new SolidBrush(fillColor))
            using (var outline = new Pen(lineColor, 2f))
            {
                graphics.FillPolygon(fill, screenCorners);
                graphics.DrawPolygon(outline, screenCorners);
            }
        }

        private static PointF[] CreateObjectDetectionDefectRegionImageCorners(
            ObjectDefinitionDetectedObject selectedObject,
            RectangleF normalizedRegion)
        {
            ObjectDetectionMeasurementFrame frame =
                CreateObjectDetectionMeasurementFrame(selectedObject);
            return new[]
            {
                frame.ToImage((double)normalizedRegion.Left, (double)normalizedRegion.Top),
                frame.ToImage((double)normalizedRegion.Right, (double)normalizedRegion.Top),
                frame.ToImage((double)normalizedRegion.Right, (double)normalizedRegion.Bottom),
                frame.ToImage((double)normalizedRegion.Left, (double)normalizedRegion.Bottom)
            };
        }

        private bool TryGetObjectDetectionDefectRegionForEditing(
            ObjectDetectionParameterSettings parameter,
            ObjectDefinitionDetectedObject selectedObject,
            out RectangleF region)
        {
            region = RectangleF.Empty;
            if (parameter == null || selectedObject == null)
            {
                return false;
            }

            if (objectDetectionDefectRegionDraftConfigured &&
                string.Equals(
                    objectDetectionDefectRegionDraftParameterId,
                    parameter.Id,
                    StringComparison.Ordinal) &&
                objectDetectionDefectRegionDraftObjectNumber == selectedObject.Number)
            {
                region = objectDetectionDefectRegionDraft;
                return region.Width > 0 && region.Height > 0;
            }

            ObjectDetectionInspectionRegionSettings selectedRegion =
                GetSelectedObjectDetectionInspectionRegion(parameter);
            if (selectedRegion == null || !string.Equals(selectedRegion.ObjectDefinitionId,
                    parameter.ObjectDefinitionId, StringComparison.Ordinal))
            {
                return false;
            }

            region = RectangleF.FromLTRB(
                ClampUnit((float)selectedRegion.Left),
                ClampUnit((float)selectedRegion.Top),
                ClampUnit((float)selectedRegion.Right),
                ClampUnit((float)selectedRegion.Bottom));
            return region.Width > 0 && region.Height > 0;
        }

        private static ObjectDetectionDefectRegionEdges FindObjectDetectionDefectRegionResizeEdges(
            PointF normalizedPoint,
            RectangleF region,
            ObjectDetectionMeasurementFrame frame,
            float zoom)
        {
            const float hitTolerancePixels = 8f;
            if (zoom <= 0)
            {
                return ObjectDetectionDefectRegionEdges.None;
            }

            float toleranceX = hitTolerancePixels / Math.Max(1f, frame.Width * zoom);
            float toleranceY = hitTolerancePixels / Math.Max(1f, frame.Height * zoom);
            bool withinVerticalEdge = normalizedPoint.Y >= region.Top - toleranceY &&
                normalizedPoint.Y <= region.Bottom + toleranceY;
            bool withinHorizontalEdge = normalizedPoint.X >= region.Left - toleranceX &&
                normalizedPoint.X <= region.Right + toleranceX;
            bool nearLeft = withinVerticalEdge &&
                Math.Abs(normalizedPoint.X - region.Left) <= toleranceX;
            bool nearRight = withinVerticalEdge &&
                Math.Abs(normalizedPoint.X - region.Right) <= toleranceX;
            bool nearTop = withinHorizontalEdge &&
                Math.Abs(normalizedPoint.Y - region.Top) <= toleranceY;
            bool nearBottom = withinHorizontalEdge &&
                Math.Abs(normalizedPoint.Y - region.Bottom) <= toleranceY;

            if (nearLeft && nearRight)
            {
                if (Math.Abs(normalizedPoint.X - region.Left) <=
                    Math.Abs(normalizedPoint.X - region.Right))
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
                if (Math.Abs(normalizedPoint.Y - region.Top) <=
                    Math.Abs(normalizedPoint.Y - region.Bottom))
                {
                    nearBottom = false;
                }
                else
                {
                    nearTop = false;
                }
            }

            ObjectDetectionDefectRegionEdges edges = ObjectDetectionDefectRegionEdges.None;
            if (nearLeft)
            {
                edges |= ObjectDetectionDefectRegionEdges.Left;
            }

            if (nearTop)
            {
                edges |= ObjectDetectionDefectRegionEdges.Top;
            }

            if (nearRight)
            {
                edges |= ObjectDetectionDefectRegionEdges.Right;
            }

            if (nearBottom)
            {
                edges |= ObjectDetectionDefectRegionEdges.Bottom;
            }

            return edges;
        }

        private void UpdateObjectDetectionDefectRegionResize(
            PointF normalizedPoint,
            ObjectDetectionMeasurementFrame frame)
        {
            RectangleF region = objectDetectionDefectRegionDraft;
            float minimumWidth = 1f / Math.Max(1f, frame.Width);
            float minimumHeight = 1f / Math.Max(1f, frame.Height);
            float x = ClampUnit(normalizedPoint.X);
            float y = ClampUnit(normalizedPoint.Y);

            if ((objectDetectionDefectRegionResizeEdges & ObjectDetectionDefectRegionEdges.Left) != 0)
            {
                float fixedRight = region.Right;
                region.X = Math.Min(x, fixedRight - minimumWidth);
                region.Width = fixedRight - region.Left;
            }
            else if ((objectDetectionDefectRegionResizeEdges & ObjectDetectionDefectRegionEdges.Right) != 0)
            {
                region.Width = Math.Max(x, region.Left + minimumWidth) - region.Left;
            }

            if ((objectDetectionDefectRegionResizeEdges & ObjectDetectionDefectRegionEdges.Top) != 0)
            {
                float fixedBottom = region.Bottom;
                region.Y = Math.Min(y, fixedBottom - minimumHeight);
                region.Height = fixedBottom - region.Top;
            }
            else if ((objectDetectionDefectRegionResizeEdges & ObjectDetectionDefectRegionEdges.Bottom) != 0)
            {
                region.Height = Math.Max(y, region.Top + minimumHeight) - region.Top;
            }

            objectDetectionDefectRegionDraft = region;
            objectDetectionDefectRegionDraftConfigured = true;
        }

        private void UpdateObjectDetectionDefectRegionHoverCursor(ImageMouseEventArgs e)
        {
            if (objectDetectionDefectDisplayControl == null)
            {
                return;
            }

            ObjectDetectionDefectRegionEdges edges = ObjectDetectionDefectRegionEdges.None;
            ObjectDefinitionDetectedObject selectedObject;
            ObjectDetectionParameterSettings parameter =
                FindObjectDetectionParameter(activeObjectDetectionParameterId);
            if (objectDetectionDefectRegionDrawMode && e.IsInsideImage &&
                (e.Modifiers & Keys.Control) != 0 &&
                TryGetSelectedObjectDetectionObject(out selectedObject))
            {
                RectangleF region;
                if (TryGetObjectDetectionDefectRegionForEditing(
                        parameter,
                        selectedObject,
                        out region))
                {
                    ObjectDetectionMeasurementFrame frame =
                        CreateObjectDetectionMeasurementFrame(selectedObject);
                    PointF local = frame.ToNormalizedLocal(
                        e.ImageLocation.X,
                        e.ImageLocation.Y);
                    edges = FindObjectDetectionDefectRegionResizeEdges(
                        local,
                        region,
                        frame,
                        objectDetectionDefectDisplayControl.ViewState.Zoom);
                }
            }

            objectDetectionDefectDisplayControl.SetViewerCursor(
                edges == ObjectDetectionDefectRegionEdges.None
                    ? Cursors.Default
                    : GetObjectDetectionDefectRegionResizeCursor(edges));
        }

        private void ObjectDetectionDefectDisplayControl_ImagePointerMoved(
            object sender,
            ImagePointerMovedEventArgs e)
        {
            if (e != null && !e.IsInsideViewer &&
                !objectDetectionDefectRegionIsDrawing &&
                !objectDetectionDefectRegionIsResizing &&
                objectDetectionDefectDisplayControl != null)
            {
                objectDetectionDefectDisplayControl.SetViewerCursor(Cursors.Default);
            }
        }

        private static Cursor GetObjectDetectionDefectRegionResizeCursor(
            ObjectDetectionDefectRegionEdges edges)
        {
            bool horizontal =
                (edges & (ObjectDetectionDefectRegionEdges.Left | ObjectDetectionDefectRegionEdges.Right)) != 0;
            bool vertical =
                (edges & (ObjectDetectionDefectRegionEdges.Top | ObjectDetectionDefectRegionEdges.Bottom)) != 0;
            if (horizontal && vertical)
            {
                bool sameDiagonal =
                    ((edges & ObjectDetectionDefectRegionEdges.Left) != 0) ==
                    ((edges & ObjectDetectionDefectRegionEdges.Top) != 0);
                return sameDiagonal ? Cursors.SizeNWSE : Cursors.SizeNESW;
            }

            return horizontal ? Cursors.SizeWE : Cursors.SizeNS;
        }

        private void SetObjectDetectionDefectRegionDraftStatus(string prefix)
        {
            RectangleF region = objectDetectionDefectRegionDraft;
            SetObjectDetectionDefectRegionStatus(
                prefix + "：X " + (region.Left * 100f).ToString("0.0", CultureInfo.CurrentCulture) +
                "%，Y " + (region.Top * 100f).ToString("0.0", CultureInfo.CurrentCulture) +
                "%，寬 " + (region.Width * 100f).ToString("0.0", CultureInfo.CurrentCulture) +
                "%，高 " + (region.Height * 100f).ToString("0.0", CultureInfo.CurrentCulture) +
                "%；按「套用」保存。");
        }

        private static bool IsObjectDetectionDefectRegionPointInsideRoi(PointF normalizedPoint)
        {
            const float tolerance = 0.0001f;
            return normalizedPoint.X >= -tolerance && normalizedPoint.X <= 1f + tolerance &&
                normalizedPoint.Y >= -tolerance && normalizedPoint.Y <= 1f + tolerance;
        }

        private static float ClampUnit(float value)
        {
            return Math.Max(0f, Math.Min(1f, value));
        }

        private void UpdateObjectDetectionDefectInspectionRegionControls(
            ObjectDetectionParameterSettings parameter)
        {
            if (objectDetectionDefectRegionStatusLabel == null ||
                objectDetectionDefectRegionStatusLabel.IsDisposed)
            {
                return;
            }

            bool hasSelectedObject = TryGetSelectedObjectDetectionObject(
                out ObjectDefinitionDetectedObject selectedObject);
            ObjectDetectionInspectionRegionSettings selectedRegion =
                GetSelectedObjectDetectionInspectionRegion(parameter);
            bool hasAnyObjects = GetObjectDetectionObjectsForParameter(parameter).Count > 0;
            bool sourceMatches = parameter != null && !string.IsNullOrWhiteSpace(
                parameter.ObjectDefinitionId);
            int regionCount = parameter == null || parameter.DefectInspectionRegions == null
                ? 0
                : parameter.DefectInspectionRegions.Count(region => region != null &&
                    string.Equals(region.ObjectDefinitionId, parameter.ObjectDefinitionId,
                        StringComparison.Ordinal));
            if (objectDetectionDefectRegionDrawButton != null)
            {
                objectDetectionDefectRegionDrawButton.Enabled = parameter != null &&
                    (hasSelectedObject || hasAnyObjects);
                objectDetectionDefectRegionDrawButton.Text = objectDetectionDefectRegionDrawMode
                    ? "停止框選"
                    : "框選 ROI";
            }

            if (objectDetectionDefectRegionApplyButton != null)
            {
                objectDetectionDefectRegionApplyButton.Enabled =
                    parameter != null && objectDetectionDefectRegionDraftConfigured;
            }

            if (objectDetectionDefectRegionCancelButton != null)
            {
                objectDetectionDefectRegionCancelButton.Enabled =
                    objectDetectionDefectRegionDrawMode ||
                    objectDetectionDefectRegionIsDrawing ||
                    objectDetectionDefectRegionDraftConfigured;
            }

            if (objectDetectionDefectRegionClearButton != null)
            {
                objectDetectionDefectRegionClearButton.Enabled = parameter != null &&
                    (selectedRegion != null ||
                    objectDetectionDefectRegionDraftConfigured);
            }

            if (objectDetectionDefectParallelExecutionCheckBox != null)
            {
                objectDetectionDefectParallelExecutionCheckBox.Enabled =
                    parameter != null && !objectDetectionDefectProcessingRequested;
            }

            if (objectDetectionDefectRunButton != null)
            {
                objectDetectionDefectRunButton.Enabled = parameter != null &&
                    regionCount > 0 && sourceMatches &&
                    !objectDetectionDefectProcessingRequested;
            }

            if (objectDetectionDefectRegionDraftConfigured)
            {
                RectangleF region = objectDetectionDefectRegionDraft;
                objectDetectionDefectRegionStatusLabel.Text =
                    (string.IsNullOrWhiteSpace(objectDetectionDefectRegionDraftRoiId)
                        ? "新增共用 ROI／參考物件 "
                        : "編輯共用 ROI／參考物件 ") +
                    objectDetectionDefectRegionDraftObjectNumber.ToString(CultureInfo.InvariantCulture) +
                    "；X " + (region.Left * 100f).ToString("0.0", CultureInfo.CurrentCulture) +
                    "%，Y " + (region.Top * 100f).ToString("0.0", CultureInfo.CurrentCulture) +
                    "%，寬 " + (region.Width * 100f).ToString("0.0", CultureInfo.CurrentCulture) +
                    "%，高 " + (region.Height * 100f).ToString("0.0", CultureInfo.CurrentCulture) + "%。";
            }
            else if (selectedRegion != null)
            {
                objectDetectionDefectRegionStatusLabel.Text =
                    "已選取共用 ROI「" + selectedRegion.DisplayName +
                    "」，套用於所有已找到物件；可編輯後按套用，或在範圍組中勾選使用。";
            }
            else if (!hasSelectedObject && !hasAnyObjects)
            {
                objectDetectionDefectRegionStatusLabel.Text = "請先完成物件定義，找出可套用 ROI 的物件。";
            }
            else if (regionCount > 0)
            {
                objectDetectionDefectRegionStatusLabel.Text = "已建立 " +
                    regionCount.ToString(CultureInfo.CurrentCulture) +
                    " 個共用 ROI；每個定義會套用到所有已找到物件。";
            }
            else
            {
                objectDetectionDefectRegionStatusLabel.Text = "尚未建立檢測 ROI。";
            }
        }

        private void CancelObjectDetectionDefectInspectionRegionDraftForObjectChange(
            int newObjectNumber)
        {
            if ((objectDetectionDefectRegionDrawMode || objectDetectionDefectRegionIsDrawing ||
                objectDetectionDefectRegionDraftConfigured) &&
                objectDetectionDefectRegionDraftObjectNumber > 0 &&
                objectDetectionDefectRegionDraftObjectNumber != newObjectNumber)
            {
                ResetObjectDetectionDefectRegionDraft();
                SetObjectDetectionDefectRegionStatus("序號已變更，未套用的框選草稿已取消。");
                InvalidateObjectDetectionDefectRegionDisplay();
            }
        }

        private void ResetObjectDetectionDefectRegionDraft()
        {
            if (objectDetectionDefectDisplayControl != null)
            {
                objectDetectionDefectDisplayControl.ReleaseViewerPointer();
            }

            objectDetectionDefectRegionDrawMode = false;
            objectDetectionDefectRegionIsDrawing = false;
            objectDetectionDefectRegionIsResizing = false;
            objectDetectionDefectRegionDraftConfigured = false;
            objectDetectionDefectRegionResizeEdges = ObjectDetectionDefectRegionEdges.None;
            objectDetectionDefectRegionDrawStart = Point.Empty;
            objectDetectionDefectRegionDrawCurrent = Point.Empty;
            objectDetectionDefectRegionDraft = RectangleF.Empty;
            objectDetectionDefectRegionDraftObjectNumber = 0;
            objectDetectionDefectRegionDraftRoiId = string.Empty;
            if (objectDetectionDefectRegionDrawButton != null &&
                !objectDetectionDefectRegionDrawButton.IsDisposed)
            {
                objectDetectionDefectRegionDrawButton.Text = "框選 ROI";
            }
        }

        private void SetObjectDetectionDefectRegionStatus(string text)
        {
            if (objectDetectionDefectRegionStatusLabel != null &&
                !objectDetectionDefectRegionStatusLabel.IsDisposed)
            {
                objectDetectionDefectRegionStatusLabel.Text = text ?? string.Empty;
            }
        }

        private void InvalidateObjectDetectionDefectRegionDisplay()
        {
            if (objectDetectionDefectDisplayControl != null &&
                !objectDetectionDefectDisplayControl.IsDisposed)
            {
                objectDetectionDefectDisplayControl.InvalidateImageView();
            }
        }
    }
}
