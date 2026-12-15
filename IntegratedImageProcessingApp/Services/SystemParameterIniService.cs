using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.IO;
using System.Linq;

namespace IntegratedImageProcessingApp.Services
{
    public class SystemParameterIniService
    {
        private const string SectionSystem = "System";
        private const string SectionPassword = "Password";
        private const string SectionRoi = "ROI";
        private const string SectionRois = "ROIs";
        private const string SectionImageProcessing = "ImageProcessing";
        private const string SectionImagePreprocessing = "ImagePreprocessing";
        private const string SectionImageRelations = "ImageRelations";
        private const string SectionObjectJudgement = "ObjectJudgement";
        private const string SectionObjectJudgementGroups = "ObjectJudgementGroups";
        private const string SectionObjectDefinition = "ObjectDefinition";
        private const string SectionObjectDetection = "ObjectDetection";
        private readonly string filePath;

        public SystemParameterIniService(string filePath)
        {
            this.filePath = filePath;
        }

        public SystemParameterSettings Load()
        {
            var settings = new SystemParameterSettings();
            Dictionary<string, Dictionary<string, string>> sections = ReadSections();

            settings.LastImagePath = GetValue(sections, SectionSystem, "LastImagePath", string.Empty);
            settings.ActiveDetectionRecipeId = GetValue(
                sections,
                SectionSystem,
                "ActiveDetectionRecipeId",
                string.Empty);
            settings.RoiEnabled = GetBool(sections, SectionRoi, "Enabled", false);
            settings.Roi = new Rectangle(
                GetInt(sections, SectionRoi, "X", 0),
                GetInt(sections, SectionRoi, "Y", 0),
                GetInt(sections, SectionRoi, "Width", 0),
                GetInt(sections, SectionRoi, "Height", 0));

            if (settings.Roi.Width <= 0 || settings.Roi.Height <= 0)
            {
                settings.RoiEnabled = false;
            }

            int roiCount = GetInt(sections, SectionRois, "Count", 0);
            for (int index = 1; index <= roiCount; index++)
            {
                var roi = new Rectangle(
                    GetInt(sections, SectionRois, "Roi" + index + ".X", 0),
                    GetInt(sections, SectionRois, "Roi" + index + ".Y", 0),
                    GetInt(sections, SectionRois, "Roi" + index + ".Width", 0),
                    GetInt(sections, SectionRois, "Roi" + index + ".Height", 0));
                if (roi.Width > 0 && roi.Height > 0)
                {
                    settings.RoiRegions.Add(new RoiRegionSettings
                    {
                        Id = GetValue(sections, SectionRois, "Roi" + index + ".Id", string.Empty),
                        Bounds = roi
                    });
                }
            }

            if (settings.RoiRegions.Count == 0 && settings.RoiEnabled)
            {
                settings.RoiRegions.Add(new RoiRegionSettings { Bounds = settings.Roi });
            }
            else if (settings.RoiRegions.Count > 0)
            {
                settings.RoiEnabled = true;
                settings.Roi = settings.RoiRegions[0].Bounds;
            }

            int imageProcessingStepCount = GetInt(sections, SectionImageProcessing, "Count", 0);
            for (int index = 1; index <= imageProcessingStepCount; index++)
            {
                settings.ImageProcessingSteps.Add(new ImageProcessingStepSettings
                {
                    Id = GetValue(sections, SectionImageProcessing, "Step" + index + ".Id", string.Empty),
                    DisplayName = GetValue(sections, SectionImageProcessing, "Step" + index + ".DisplayName", string.Empty),
                    GroupId = GetValue(sections, SectionImageProcessing, "Step" + index + ".GroupId", string.Empty),
                    Method = GetValue(sections, SectionImageProcessing, "Step" + index + ".Method", string.Empty),
                    Parameters = GetValue(sections, SectionImageProcessing, "Step" + index + ".Parameters", string.Empty)
                });
            }

            int imagePreprocessingStepCount = GetInt(sections, SectionImagePreprocessing, "Count", 0);
            for (int index = 1; index <= imagePreprocessingStepCount; index++)
            {
                settings.ImagePreprocessingSteps.Add(new ImageProcessingStepSettings
                {
                    Id = GetValue(sections, SectionImagePreprocessing, "Step" + index + ".Id", string.Empty),
                    DisplayName = GetValue(sections, SectionImagePreprocessing, "Step" + index + ".DisplayName", string.Empty),
                    GroupId = GetValue(sections, SectionImagePreprocessing, "Step" + index + ".GroupId", string.Empty),
                    Method = GetValue(sections, SectionImagePreprocessing, "Step" + index + ".Method", string.Empty),
                    Parameters = GetValue(sections, SectionImagePreprocessing, "Step" + index + ".Parameters", string.Empty)
                });
            }

            EnsureStepIds(settings.ImageProcessingSteps);
            EnsureStepIds(settings.ImagePreprocessingSteps);

            int relationGroupCount = GetInt(sections, SectionImageRelations, "GroupCount", 0);
            for (int index = 1; index <= relationGroupCount; index++)
            {
                string prefix = "Group" + index;
                string id = GetValue(sections, SectionImageRelations, prefix + ".Id", string.Empty);
                settings.ImageRelationGroups.Add(new ImageRelationGroupSettings
                {
                    Id = id,
                    ParentGroupId = GetValue(sections, SectionImageRelations, prefix + ".ParentGroupId", string.Empty),
                    DisplayName = GetValue(sections, SectionImageRelations, prefix + ".DisplayName", string.Empty)
                });
            }

            int relationCount = GetInt(sections, SectionImageRelations, "Count", 0);
            for (int index = 1; index <= relationCount; index++)
            {
                string prefix = "Relation" + index;
                string id = GetValue(sections, SectionImageRelations, prefix + ".Id", string.Empty);
                settings.ImageRelations.Add(new ImageRelationSettings
                {
                    Id = id,
                    DisplayName = GetValue(sections, SectionImageRelations, prefix + ".DisplayName", string.Empty),
                    SourceType = GetValue(sections, SectionImageRelations, prefix + ".SourceType", string.Empty),
                    SourceId = GetValue(sections, SectionImageRelations, prefix + ".SourceId", string.Empty),
                    ProcessingType = GetValue(sections, SectionImageRelations, prefix + ".ProcessingType", string.Empty),
                    ProcessingId = GetValue(sections, SectionImageRelations, prefix + ".ProcessingId", string.Empty),
                    GroupId = GetValue(sections, SectionImageRelations, prefix + ".GroupId", string.Empty)
                });
            }

            int objectJudgementGroupCount = GetInt(sections, SectionObjectJudgementGroups, "Count", 0);
            for (int index = 1; index <= objectJudgementGroupCount; index++)
            {
                string prefix = "Group" + index;
                string id = GetValue(sections, SectionObjectJudgementGroups, prefix + ".Id", string.Empty);
                settings.ObjectJudgementGroups.Add(new ObjectJudgementGroupSettings
                {
                    Id = id,
                    ParentGroupId = GetValue(
                        sections,
                        SectionObjectJudgementGroups,
                        prefix + ".ParentGroupId",
                        string.Empty),
                    DisplayName = GetValue(
                        sections,
                        SectionObjectJudgementGroups,
                        prefix + ".DisplayName",
                        string.Empty)
                });
            }

            int objectJudgementCount = GetInt(sections, SectionObjectJudgement, "Count", 0);
            for (int index = 1; index <= objectJudgementCount; index++)
            {
                string prefix = "Object" + index;
                string id = GetValue(sections, SectionObjectJudgement, prefix + ".Id", string.Empty);
                settings.ObjectJudgements.Add(new ObjectJudgementSettings
                {
                    Id = id,
                    DisplayName = GetValue(sections, SectionObjectJudgement, prefix + ".DisplayName", string.Empty),
                    RelationType = GetValue(sections, SectionObjectJudgement, prefix + ".RelationType", string.Empty),
                    RelationId = GetValue(sections, SectionObjectJudgement, prefix + ".RelationId", string.Empty),
                    GroupId = GetValue(sections, SectionObjectJudgement, prefix + ".GroupId", string.Empty)
                });

                ObjectJudgementSettings objectJudgement = settings.ObjectJudgements[settings.ObjectJudgements.Count - 1];
                int processingCount = GetInt(sections, SectionObjectJudgement, prefix + ".ProcessingCount", 0);
                for (int processingIndex = 1; processingIndex <= processingCount; processingIndex++)
                {
                    string processingPrefix = prefix + ".Processing" + processingIndex;
                    objectJudgement.ProcessingSteps.Add(new ObjectJudgementProcessingSettings
                    {
                        Id = GetValue(sections, SectionObjectJudgement, processingPrefix + ".Id", string.Empty),
                        DisplayName = GetValue(sections, SectionObjectJudgement, processingPrefix + ".DisplayName", string.Empty),
                        Method = GetValue(sections, SectionObjectJudgement, processingPrefix + ".Method", string.Empty),
                        Parameters = GetValue(sections, SectionObjectJudgement, processingPrefix + ".Parameters", string.Empty)
                    });
                }
            }

            int objectDefinitionCount = GetInt(sections, SectionObjectDefinition, "Count", 0);
            for (int index = 1; index <= objectDefinitionCount; index++)
            {
                string prefix = "Definition" + index;
                string id = GetValue(sections, SectionObjectDefinition, prefix + ".Id", string.Empty);
                var definition = new ObjectDefinitionSettings
                {
                    Id = id,
                    DisplayName = GetValue(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".DisplayName",
                        string.Empty),
                    SourceType = GetValue(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".SourceType",
                        "ObjectJudgement"),
                    SourceId = GetValue(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".SourceId",
                        string.Empty),
                    SourceRelationType = GetValue(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".SourceRelationType",
                        string.Empty),
                    SourceRelationId = GetValue(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".SourceRelationId",
                        string.Empty),
                    SourceMaskMode = GetValue(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".SourceMaskMode",
                        "Legacy"),
                    SourceMaskPrimaryType = GetValue(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".SourceMaskPrimaryType",
                        string.Empty),
                    SourceMaskPrimaryId = GetValue(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".SourceMaskPrimaryId",
                        string.Empty),
                    SourceMaskOperation = GetValue(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".SourceMaskOperation",
                        "None"),
                    SourceMaskSecondaryType = GetValue(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".SourceMaskSecondaryType",
                        string.Empty),
                    SourceMaskSecondaryId = GetValue(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".SourceMaskSecondaryId",
                        string.Empty),
                    Connectivity = GetInt(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".Connectivity",
                        8),
                    MinArea = GetDouble(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".MinArea",
                        0),
                    MaxArea = GetDouble(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".MaxArea",
                        0),
                    NumberingOrder = GetValue(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".NumberingOrder",
                        "TopToBottomLeftToRight"),
                    MergeMethod = GetValue(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".MergeMethod",
                        "None"),
                    MaxMergeDistance = GetInt(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".MaxMergeDistance",
                        0),
                    GroupMinArea = GetDouble(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".GroupMinArea",
                        0),
                    GroupMaxArea = GetDouble(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".GroupMaxArea",
                        0),
                    ResultBoxLineWidth = GetInt(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".ResultBoxLineWidth",
                        2),
                    ResultNumberFontSize = GetInt(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".ResultNumberFontSize",
                        10),
                    EnableRotationAnalysis = GetBool(
                        sections,
                        SectionObjectDefinition,
                        prefix + ".EnableRotationAnalysis",
                        false)
                };
                string memberIds = GetValue(
                    sections,
                    SectionObjectDefinition,
                    prefix + ".ObjectJudgementIds",
                    string.Empty);
                foreach (string memberId in memberIds.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    definition.ObjectJudgementIds.Add(memberId);
                }

                int processingCount = GetInt(
                    sections,
                    SectionObjectDefinition,
                    prefix + ".ProcessingCount",
                    0);
                for (int processingIndex = 1; processingIndex <= processingCount; processingIndex++)
                {
                    string processingPrefix = prefix + ".Processing" + processingIndex;
                    definition.ProcessingSteps.Add(new ObjectDefinitionProcessingSettings
                    {
                        Id = GetValue(
                            sections,
                            SectionObjectDefinition,
                            processingPrefix + ".Id",
                            string.Empty),
                        DisplayName = GetValue(
                            sections,
                            SectionObjectDefinition,
                            processingPrefix + ".DisplayName",
                            string.Empty),
                        Method = GetValue(
                            sections,
                            SectionObjectDefinition,
                            processingPrefix + ".Method",
                            string.Empty),
                        Parameters = GetValue(
                            sections,
                            SectionObjectDefinition,
                            processingPrefix + ".Parameters",
                            string.Empty)
                    });
                }

                settings.ObjectDefinitions.Add(definition);
            }

            int objectDetectionParameterCount = GetInt(
                sections,
                SectionObjectDetection,
                "Count",
                0);
            for (int index = 1; index <= objectDetectionParameterCount; index++)
            {
                string prefix = "Parameter" + index.ToString(CultureInfo.InvariantCulture);
                settings.ObjectDetectionParameters.Add(new ObjectDetectionParameterSettings
                {
                    Id = GetValue(sections, SectionObjectDetection, prefix + ".Id", string.Empty),
                    DisplayName = GetValue(sections, SectionObjectDetection, prefix + ".DisplayName", string.Empty),
                    GroupName = GetValue(sections, SectionObjectDetection, prefix + ".GroupName", string.Empty),
                    Parameters = GetValue(sections, SectionObjectDetection, prefix + ".Parameters", string.Empty),
                    ObjectDefinitionId = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".ObjectDefinitionId",
                        string.Empty),
                    ColumnCount = GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".ColumnCount",
                        0),
                    RowCount = GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".RowCount",
                        0),
                    SourceMaskMode = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".SourceMaskMode",
                        "ObjectDefinition"),
                    SourceMaskPrimaryType = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".SourceMaskPrimaryType",
                        "ObjectDefinition"),
                    SourceMaskPrimaryId = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".SourceMaskPrimaryId",
                        string.Empty),
                    SourceMaskPrimaryNamespace = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".SourceMaskPrimaryNamespace",
                        string.Empty),
                    SourceMaskOperation = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".SourceMaskOperation",
                        "None"),
                    SourceMaskSecondaryType = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".SourceMaskSecondaryType",
                        string.Empty),
                    SourceMaskSecondaryId = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".SourceMaskSecondaryId",
                        string.Empty),
                    SourceMaskSecondaryNamespace = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".SourceMaskSecondaryNamespace",
                        string.Empty),
                    FlatFieldMaskMode = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldMaskMode",
                        "Direct"),
                    FlatFieldMaskPrimaryType = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldMaskPrimaryType",
                        string.Empty),
                    FlatFieldMaskPrimaryId = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldMaskPrimaryId",
                        string.Empty),
                    FlatFieldMaskPrimaryNamespace = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldMaskPrimaryNamespace",
                        string.Empty),
                    FlatFieldMaskOperation = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldMaskOperation",
                        "None"),
                    FlatFieldMaskSecondaryType = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldMaskSecondaryType",
                        string.Empty),
                    FlatFieldMaskSecondaryId = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldMaskSecondaryId",
                        string.Empty),
                    FlatFieldMaskSecondaryNamespace = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldMaskSecondaryNamespace",
                        string.Empty),
                    FlatFieldMaskDisplayName = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldMaskDisplayName",
                        "未指定來源 MASK"),
                    FlatFieldUseMaskMode = GetValue(sections, SectionObjectDetection,
                        prefix + ".FlatFieldUseMaskMode", "Direct"),
                    FlatFieldUseMaskPrimaryType = GetValue(sections, SectionObjectDetection,
                        prefix + ".FlatFieldUseMaskPrimaryType", string.Empty),
                    FlatFieldUseMaskPrimaryId = GetValue(sections, SectionObjectDetection,
                        prefix + ".FlatFieldUseMaskPrimaryId", string.Empty),
                    FlatFieldUseMaskPrimaryNamespace = GetValue(sections, SectionObjectDetection,
                        prefix + ".FlatFieldUseMaskPrimaryNamespace", string.Empty),
                    FlatFieldUseMaskOperation = GetValue(sections, SectionObjectDetection,
                        prefix + ".FlatFieldUseMaskOperation", "None"),
                    FlatFieldUseMaskSecondaryType = GetValue(sections, SectionObjectDetection,
                        prefix + ".FlatFieldUseMaskSecondaryType", string.Empty),
                    FlatFieldUseMaskSecondaryId = GetValue(sections, SectionObjectDetection,
                        prefix + ".FlatFieldUseMaskSecondaryId", string.Empty),
                    FlatFieldUseMaskSecondaryNamespace = GetValue(sections, SectionObjectDetection,
                        prefix + ".FlatFieldUseMaskSecondaryNamespace", string.Empty),
                    FlatFieldUseMaskDisplayName = GetValue(sections, SectionObjectDetection,
                        prefix + ".FlatFieldUseMaskDisplayName", "沿用平場校正來源 MASK"),
                    FlatFieldSamplePositionConfigured = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldSamplePositionConfigured",
                        false),
                    FlatFieldSampleYRatio = GetDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldSampleYRatio",
                        0.5),
                    FlatFieldSamplingHeight = GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldSamplingHeight",
                        100),
                    FlatFieldTargetGray = GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldTargetGray",
                        128),
                    FlatFieldSmoothingMode = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldSmoothingMode",
                        "MovingAverage"),
                    FlatFieldSmoothingWindow = GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldSmoothingWindow",
                        51),
                    FlatFieldSavedImageWidth = GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldSavedImageWidth",
                        0),
                    FlatFieldSavedTargetGray = GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldSavedTargetGray",
                        0),
                    FlatFieldSavedProfileData = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldSavedProfileData",
                        string.Empty),
                    FlatFieldSavedSettingsSignature = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".FlatFieldSavedSettingsSignature",
                        string.Empty),
                    MeasurementMode = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementMode",
                        "Single"),
                    MeasurementDirection = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementDirection",
                        "Horizontal"),
                    MeasurementLineCount = GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementLineCount",
                        1),
                    MeasurementLengthMode = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementLengthMode",
                        "FirstContinuous"),
                    MeasurementClipLinesToMask = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementClipLinesToMask",
                        false),
                    MeasurementLineConfigured = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementLineConfigured",
                        false),
                    MeasurementStartX = GetDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementStartX",
                        0),
                    MeasurementStartY = GetDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementStartY",
                        0),
                    MeasurementEndX = GetDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementEndX",
                        1),
                    MeasurementEndY = GetDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementEndY",
                        0),
                    MeasurementSecondStartX = GetDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementSecondStartX",
                        0),
                    MeasurementSecondStartY = GetDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementSecondStartY",
                        0),
                    MeasurementSecondEndX = GetDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementSecondEndX",
                        1),
                    MeasurementSecondEndY = GetDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementSecondEndY",
                        0),
                    MeasurementName = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementName",
                        "量測線1"),
                    MeasurementLineOrder = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementLineOrder",
                        "LeftToRight"),
                    MeasurementSecondLineOrder = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementSecondLineOrder",
                        "LeftToRight"),
                    MeasurementStartOutsideRoi = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementStartOutsideRoi",
                        false),
                    MeasurementEndOutsideRoi = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementEndOutsideRoi",
                        false),
                    MeasurementSecondStartOutsideRoi = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementSecondStartOutsideRoi",
                        false),
                    MeasurementSecondEndOutsideRoi = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementSecondEndOutsideRoi",
                        false),
                    MeasurementSourceMaskDisplayName = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".MeasurementSourceMaskDisplayName",
                        "未指定來源 MASK"),
                    MeasurementRecords = ReadObjectDetectionMeasurementRecords(
                        sections,
                        prefix),
                    GoodJudgementRules = ReadObjectDetectionGoodJudgementRules(
                        sections,
                        prefix),
                    DefectInspectionRegionId = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectInspectionRegionId",
                        string.Empty),
                    DefectInspectionRegionObjectDefinitionId = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectInspectionRegionObjectDefinitionId",
                        string.Empty),
                    DefectInspectionRegionReferenceObjectNumber = GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectInspectionRegionReferenceObjectNumber",
                        0),
                    DefectInspectionRegionConfigured = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectInspectionRegionConfigured",
                        false),
                    DefectInspectionRegionLeft = GetDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectInspectionRegionLeft",
                        0),
                    DefectInspectionRegionTop = GetDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectInspectionRegionTop",
                        0),
                    DefectInspectionRegionRight = GetDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectInspectionRegionRight",
                        1),
                    DefectInspectionRegionBottom = GetDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectInspectionRegionBottom",
                        1),
                    DefectInspectionRegions = ReadObjectDetectionInspectionRegions(
                        sections,
                        prefix),
                    DefectInspectionRoiGroups = ReadObjectDetectionRoiGroups(
                        sections,
                        prefix),
                    DefectFrequencyRoiGroupId = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyRoiGroupId",
                        string.Empty),
                    DefectParallelExecutionEnabled = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectParallelExecutionEnabled",
                        false),
                    DefectIntegrationMergeDark = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectIntegrationMergeDark",
                        false),
                    DefectIntegrationMergeBright = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectIntegrationMergeBright",
                        false),
                    DefectIntegrationMergeDarkBright = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectIntegrationMergeDarkBright",
                        false),
                    DefectIntegrationIncludeFrequency = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectIntegrationIncludeFrequency",
                        false),
                    DefectIntegrationIncludeFrequency2 = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectIntegrationIncludeFrequency2",
                        false),
                    DefectIntegrationMergeDistancePixels = GetClampedFiniteDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectIntegrationMergeDistancePixels",
                        0,
                        0,
                        1000000),
                    DefectIntegrationIncludeVisionAuto = GetBool(sections, SectionObjectDetection, prefix + ".DefectIntegrationIncludeVisionAuto", true),
                    VisionAutoEnabled = GetBool(sections, SectionObjectDetection, prefix + ".VisionAutoEnabled", false),
                    VisionAutoRecipePath = GetValue(sections, SectionObjectDetection, prefix + ".VisionAutoRecipePath", string.Empty),
                    VisionAutoRecipeHash = GetValue(sections, SectionObjectDetection, prefix + ".VisionAutoRecipeHash", string.Empty),
                    VisionAutoRegionId = GetValue(sections, SectionObjectDetection, prefix + ".VisionAutoRegionId", string.Empty),
                    DefectFrequencyEnabled = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyEnabled",
                        true),
                    DefectFrequencyScanHeight = Math.Max(8, Math.Min(1000, GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyScanHeight",
                        50))),
                    DefectFrequencyVerticalStretchPercent = ReadObjectDetectionFrequencyVerticalStretchPercent(
                        sections,
                        prefix),
                    DefectFrequencySensitivity = GetClampedFiniteDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencySensitivity",
                        3.0,
                        1.0,
                        10.0),
                    DefectFrequencyContrastEnabled = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyContrastEnabled",
                        true),
                    DefectFrequencyContrastGain = GetClampedFiniteDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyContrastGain",
                        1.0,
                        0.1,
                        5.0),
                    DefectFrequencyPreprocessMethod = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyPreprocessMethod",
                        "None"),
                    DefectFrequencyGaussianKernelWidth = NormalizeOddKernelSize(GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyGaussianKernelWidth",
                        3), 1),
                    DefectFrequencyGaussianKernelHeight = NormalizeOddKernelSize(GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyGaussianKernelHeight",
                        3), 1),
                    DefectFrequencyGaussianSigmaX = GetClampedFiniteDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyGaussianSigmaX",
                        0,
                        0,
                        100),
                    DefectFrequencyGaussianSigmaY = GetClampedFiniteDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyGaussianSigmaY",
                        0,
                        0,
                        100),
                    DefectFrequencyMedianKernelSize = NormalizeOddKernelSize(GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyMedianKernelSize",
                        3), 3),
                    DefectFrequencyNeighborComparisonEnabled = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyNeighborComparisonEnabled",
                        false),
                    DefectFrequencyNeighborReferenceRadius = Math.Max(2, Math.Min(20, GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyNeighborReferenceRadius",
                        8))),
                    DefectFrequencyNeighborSensitivity = GetClampedFiniteDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyNeighborSensitivity",
                        3.0,
                        1.0,
                        10.0),
                    DefectFrequencyEnhancementMethod = GetValue(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyEnhancementMethod",
                        "None"),
                    DefectFrequencyLocalBackgroundKernelSize = NormalizeOddKernelSize(GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyLocalBackgroundKernelSize",
                        31), 3),
                    DefectFrequencyLocalBackgroundGain = GetClampedFiniteDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyLocalBackgroundGain",
                        1.5,
                        0.1,
                        10.0),
                    DefectFrequencyClaheClipLimit = GetClampedFiniteDouble(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyClaheClipLimit",
                        2.0,
                        0.1,
                        40.0),
                    DefectFrequencyClaheTileGridSize = Math.Max(2, Math.Min(32, GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyClaheTileGridSize",
                        8))),
                    DefectFrequencyShowHeatmap = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyShowHeatmap",
                        true),
                    DefectFrequencyShowAnomalyBoxes = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyShowAnomalyBoxes",
                        true),
                    DefectFrequencyShowNeighborHeatmap = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyShowNeighborHeatmap",
                        true),
                    DefectFrequencyShowNeighborAnomalyBoxes = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyShowNeighborAnomalyBoxes",
                        true),
                    DefectFrequencyShowHealthyReferenceCells = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".DefectFrequencyShowHealthyReferenceCells",
                        false),
                    DefectDetectionCores = ReadObjectDetectionDefectCores(
                        sections,
                        prefix),
                    DefectFrequency2Settings = ReadObjectDetectionFrequencySettings(
                        sections,
                        prefix + ".DefectFrequency2")
                });
            }

            int imagePreprocessingGroupCount = GetInt(sections, SectionImagePreprocessing, "GroupCount", 0);
            for (int index = 1; index <= imagePreprocessingGroupCount; index++)
            {
                string keyPrefix = "Group" + index;
                string id = GetValue(sections, SectionImagePreprocessing, keyPrefix + ".Id", string.Empty);
                settings.ImagePreprocessingGroups.Add(new ImageProcessingGroupSettings
                {
                    Id = id,
                    ParentGroupId = GetValue(sections, SectionImagePreprocessing, keyPrefix + ".ParentGroupId", string.Empty),
                    DisplayName = GetValue(sections, SectionImagePreprocessing, keyPrefix + ".DisplayName", string.Empty)
                });
            }

            int imageProcessingGroupCount = GetInt(sections, SectionImageProcessing, "GroupCount", 0);
            for (int index = 1; index <= imageProcessingGroupCount; index++)
            {
                string keyPrefix = "Group" + index;
                string id = GetValue(sections, SectionImageProcessing, keyPrefix + ".Id", string.Empty);
                settings.ImageProcessingGroups.Add(new ImageProcessingGroupSettings
                {
                    Id = id,
                    ParentGroupId = GetValue(sections, SectionImageProcessing, keyPrefix + ".ParentGroupId", string.Empty),
                    DisplayName = GetValue(sections, SectionImageProcessing, keyPrefix + ".DisplayName", string.Empty)
                });
            }

            EnsureAllEntityIds(settings);
            return settings;
        }

        public void Save(SystemParameterSettings settings)
        {
            string passwordSourcePath = filePath;
            string canonicalSettingsPath = Path.Combine(
                Path.GetDirectoryName(filePath) ?? string.Empty,
                "SystemParameters.ini");
            if (!string.Equals(
                    Path.GetFullPath(filePath),
                    Path.GetFullPath(canonicalSettingsPath),
                    StringComparison.OrdinalIgnoreCase) &&
                File.Exists(canonicalSettingsPath))
            {
                passwordSourcePath = canonicalSettingsPath;
            }

            Dictionary<string, Dictionary<string, string>> existingSections =
                new SystemParameterIniService(passwordSourcePath).ReadSections();
            string operatorPassword = GetValue(existingSections, SectionPassword, "operator", "op0000");
            string engineerPassword = GetValue(existingSections, SectionPassword, "Engineer", "engineer0000");
            string adminPassword = GetValue(existingSections, SectionPassword, "Admin", "admin0000");
            string monitorPassword = GetValue(existingSections, SectionPassword, "Monitor", "monitor0000");

            string directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            AtomicFileWriter.Write(filePath, delegate(TextWriter writer)
            {
                writer.WriteLine("[System]");
                writer.WriteLine("LastImagePath={0}", Escape(settings.LastImagePath));
                writer.WriteLine("ActiveDetectionRecipeId={0}", Escape(settings.ActiveDetectionRecipeId));
                writer.WriteLine();
                writer.WriteLine("[ROI]");
                writer.WriteLine("Enabled={0}", settings.RoiEnabled ? "true" : "false");
                writer.WriteLine("X={0}", settings.Roi.X.ToString(CultureInfo.InvariantCulture));
                writer.WriteLine("Y={0}", settings.Roi.Y.ToString(CultureInfo.InvariantCulture));
                writer.WriteLine("Width={0}", settings.Roi.Width.ToString(CultureInfo.InvariantCulture));
                writer.WriteLine("Height={0}", settings.Roi.Height.ToString(CultureInfo.InvariantCulture));
                writer.WriteLine();
                writer.WriteLine("[ROIs]");
                writer.WriteLine("Count={0}", settings.RoiRegions.Count.ToString(CultureInfo.InvariantCulture));
                for (int index = 0; index < settings.RoiRegions.Count; index++)
                {
                    Rectangle roi = settings.RoiRegions[index].Bounds;
                    string keyPrefix = "Roi" + (index + 1).ToString(CultureInfo.InvariantCulture);
                    writer.WriteLine("{0}.Id={1}", keyPrefix, Escape(settings.RoiRegions[index].Id));
                    writer.WriteLine("{0}.X={1}", keyPrefix, roi.X.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.Y={1}", keyPrefix, roi.Y.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.Width={1}", keyPrefix, roi.Width.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.Height={1}", keyPrefix, roi.Height.ToString(CultureInfo.InvariantCulture));
                }

                writer.WriteLine();
                writer.WriteLine("[ImageProcessing]");
                writer.WriteLine("Count={0}", settings.ImageProcessingSteps.Count.ToString(CultureInfo.InvariantCulture));
                writer.WriteLine("GroupCount={0}", settings.ImageProcessingGroups.Count.ToString(CultureInfo.InvariantCulture));
                for (int index = 0; index < settings.ImageProcessingGroups.Count; index++)
                {
                    ImageProcessingGroupSettings group = settings.ImageProcessingGroups[index];
                    string keyPrefix = "Group" + (index + 1).ToString(CultureInfo.InvariantCulture);
                    writer.WriteLine("{0}.Id={1}", keyPrefix, Escape(group.Id));
                    writer.WriteLine("{0}.ParentGroupId={1}", keyPrefix, Escape(group.ParentGroupId));
                    writer.WriteLine("{0}.DisplayName={1}", keyPrefix, Escape(group.DisplayName));
                }
                for (int index = 0; index < settings.ImageProcessingSteps.Count; index++)
                {
                    ImageProcessingStepSettings step = settings.ImageProcessingSteps[index];
                    string keyPrefix = "Step" + (index + 1).ToString(CultureInfo.InvariantCulture);
                    writer.WriteLine("{0}.Id={1}", keyPrefix, Escape(step.Id));
                    writer.WriteLine("{0}.DisplayName={1}", keyPrefix, Escape(step.DisplayName));
                    writer.WriteLine("{0}.GroupId={1}", keyPrefix, Escape(step.GroupId));
                    writer.WriteLine("{0}.Method={1}", keyPrefix, Escape(step.Method));
                    writer.WriteLine("{0}.Parameters={1}", keyPrefix, Escape(step.Parameters));
                }

                writer.WriteLine();
                writer.WriteLine("[ImagePreprocessing]");
                writer.WriteLine("Count={0}", settings.ImagePreprocessingSteps.Count.ToString(CultureInfo.InvariantCulture));
                writer.WriteLine("GroupCount={0}", settings.ImagePreprocessingGroups.Count.ToString(CultureInfo.InvariantCulture));
                for (int index = 0; index < settings.ImagePreprocessingGroups.Count; index++)
                {
                    ImageProcessingGroupSettings group = settings.ImagePreprocessingGroups[index];
                    string keyPrefix = "Group" + (index + 1).ToString(CultureInfo.InvariantCulture);
                    writer.WriteLine("{0}.Id={1}", keyPrefix, Escape(group.Id));
                    writer.WriteLine("{0}.ParentGroupId={1}", keyPrefix, Escape(group.ParentGroupId));
                    writer.WriteLine("{0}.DisplayName={1}", keyPrefix, Escape(group.DisplayName));
                }
                for (int index = 0; index < settings.ImagePreprocessingSteps.Count; index++)
                {
                    ImageProcessingStepSettings step = settings.ImagePreprocessingSteps[index];
                    string keyPrefix = "Step" + (index + 1).ToString(CultureInfo.InvariantCulture);
                    writer.WriteLine("{0}.Id={1}", keyPrefix, Escape(step.Id));
                    writer.WriteLine("{0}.DisplayName={1}", keyPrefix, Escape(step.DisplayName));
                    writer.WriteLine("{0}.GroupId={1}", keyPrefix, Escape(step.GroupId));
                    writer.WriteLine("{0}.Method={1}", keyPrefix, Escape(step.Method));
                    writer.WriteLine("{0}.Parameters={1}", keyPrefix, Escape(step.Parameters));
                }

                writer.WriteLine();
                writer.WriteLine("[ImageRelations]");
                writer.WriteLine("GroupCount={0}", settings.ImageRelationGroups.Count.ToString(CultureInfo.InvariantCulture));
                for (int index = 0; index < settings.ImageRelationGroups.Count; index++)
                {
                    ImageRelationGroupSettings group = settings.ImageRelationGroups[index];
                    string prefix = "Group" + (index + 1).ToString(CultureInfo.InvariantCulture);
                    writer.WriteLine("{0}.Id={1}", prefix, Escape(group.Id));
                    writer.WriteLine("{0}.ParentGroupId={1}", prefix, Escape(group.ParentGroupId));
                    writer.WriteLine("{0}.DisplayName={1}", prefix, Escape(group.DisplayName));
                }
                writer.WriteLine("Count={0}", settings.ImageRelations.Count.ToString(CultureInfo.InvariantCulture));
                for (int index = 0; index < settings.ImageRelations.Count; index++)
                {
                    ImageRelationSettings relation = settings.ImageRelations[index];
                    string prefix = "Relation" + (index + 1).ToString(CultureInfo.InvariantCulture);
                    writer.WriteLine("{0}.Id={1}", prefix, Escape(relation.Id));
                    writer.WriteLine("{0}.DisplayName={1}", prefix, Escape(relation.DisplayName));
                    writer.WriteLine("{0}.SourceType={1}", prefix, Escape(relation.SourceType));
                    writer.WriteLine("{0}.SourceId={1}", prefix, Escape(relation.SourceId));
                    writer.WriteLine("{0}.ProcessingType={1}", prefix, Escape(relation.ProcessingType));
                    writer.WriteLine("{0}.ProcessingId={1}", prefix, Escape(relation.ProcessingId));
                    writer.WriteLine("{0}.GroupId={1}", prefix, Escape(relation.GroupId));
                }

                writer.WriteLine();
                writer.WriteLine("[ObjectJudgement]");
                writer.WriteLine("Count={0}", settings.ObjectJudgements.Count.ToString(CultureInfo.InvariantCulture));
                for (int index = 0; index < settings.ObjectJudgements.Count; index++)
                {
                    ObjectJudgementSettings objectJudgement = settings.ObjectJudgements[index];
                    string prefix = "Object" + (index + 1).ToString(CultureInfo.InvariantCulture);
                    writer.WriteLine("{0}.Id={1}", prefix, Escape(objectJudgement.Id));
                    writer.WriteLine("{0}.DisplayName={1}", prefix, Escape(objectJudgement.DisplayName));
                    writer.WriteLine("{0}.RelationType={1}", prefix, Escape(objectJudgement.RelationType));
                    writer.WriteLine("{0}.RelationId={1}", prefix, Escape(objectJudgement.RelationId));
                    writer.WriteLine("{0}.GroupId={1}", prefix, Escape(objectJudgement.GroupId));
                    writer.WriteLine("{0}.ProcessingCount={1}", prefix, objectJudgement.ProcessingSteps.Count.ToString(CultureInfo.InvariantCulture));
                    for (int processingIndex = 0; processingIndex < objectJudgement.ProcessingSteps.Count; processingIndex++)
                    {
                        ObjectJudgementProcessingSettings processing = objectJudgement.ProcessingSteps[processingIndex];
                        string processingPrefix = prefix + ".Processing" + (processingIndex + 1).ToString(CultureInfo.InvariantCulture);
                        writer.WriteLine("{0}.Id={1}", processingPrefix, Escape(processing.Id));
                        writer.WriteLine("{0}.DisplayName={1}", processingPrefix, Escape(processing.DisplayName));
                        writer.WriteLine("{0}.Method={1}", processingPrefix, Escape(processing.Method));
                        writer.WriteLine("{0}.Parameters={1}", processingPrefix, Escape(processing.Parameters));
                    }
                }

                writer.WriteLine();
                writer.WriteLine("[ObjectJudgementGroups]");
                writer.WriteLine("Count={0}", settings.ObjectJudgementGroups.Count.ToString(CultureInfo.InvariantCulture));
                for (int index = 0; index < settings.ObjectJudgementGroups.Count; index++)
                {
                    ObjectJudgementGroupSettings group = settings.ObjectJudgementGroups[index];
                    string prefix = "Group" + (index + 1).ToString(CultureInfo.InvariantCulture);
                    writer.WriteLine("{0}.Id={1}", prefix, Escape(group.Id));
                    writer.WriteLine("{0}.ParentGroupId={1}", prefix, Escape(group.ParentGroupId));
                    writer.WriteLine("{0}.DisplayName={1}", prefix, Escape(group.DisplayName));
                }

                writer.WriteLine();
                writer.WriteLine("[ObjectDefinition]");
                writer.WriteLine("Count={0}", settings.ObjectDefinitions.Count.ToString(CultureInfo.InvariantCulture));
                for (int index = 0; index < settings.ObjectDefinitions.Count; index++)
                {
                    ObjectDefinitionSettings definition = settings.ObjectDefinitions[index];
                    string prefix = "Definition" + (index + 1).ToString(CultureInfo.InvariantCulture);
                    writer.WriteLine("{0}.Id={1}", prefix, Escape(definition.Id));
                    writer.WriteLine("{0}.DisplayName={1}", prefix, Escape(definition.DisplayName));
                    writer.WriteLine("{0}.SourceType={1}", prefix, Escape(definition.SourceType));
                    writer.WriteLine("{0}.SourceId={1}", prefix, Escape(definition.SourceId));
                    writer.WriteLine("{0}.SourceRelationType={1}", prefix, Escape(definition.SourceRelationType));
                    writer.WriteLine("{0}.SourceRelationId={1}", prefix, Escape(definition.SourceRelationId));
                    writer.WriteLine("{0}.SourceMaskMode={1}", prefix, Escape(definition.SourceMaskMode));
                    writer.WriteLine("{0}.SourceMaskPrimaryType={1}", prefix, Escape(definition.SourceMaskPrimaryType));
                    writer.WriteLine("{0}.SourceMaskPrimaryId={1}", prefix, Escape(definition.SourceMaskPrimaryId));
                    writer.WriteLine("{0}.SourceMaskOperation={1}", prefix, Escape(definition.SourceMaskOperation));
                    writer.WriteLine("{0}.SourceMaskSecondaryType={1}", prefix, Escape(definition.SourceMaskSecondaryType));
                    writer.WriteLine("{0}.SourceMaskSecondaryId={1}", prefix, Escape(definition.SourceMaskSecondaryId));
                    writer.WriteLine("{0}.Connectivity={1}", prefix, definition.Connectivity.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.MinArea={1}", prefix, definition.MinArea.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.MaxArea={1}", prefix, definition.MaxArea.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.NumberingOrder={1}", prefix, Escape(definition.NumberingOrder));
                    writer.WriteLine("{0}.MergeMethod={1}", prefix, Escape(definition.MergeMethod));
                    writer.WriteLine("{0}.MaxMergeDistance={1}", prefix, definition.MaxMergeDistance.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.GroupMinArea={1}", prefix, definition.GroupMinArea.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.GroupMaxArea={1}", prefix, definition.GroupMaxArea.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.ResultBoxLineWidth={1}", prefix, definition.ResultBoxLineWidth.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.ResultNumberFontSize={1}", prefix, definition.ResultNumberFontSize.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.EnableRotationAnalysis={1}", prefix, definition.EnableRotationAnalysis ? "true" : "false");
                    writer.WriteLine(
                        "{0}.ObjectJudgementIds={1}",
                        prefix,
                        Escape(string.Join("|", definition.ObjectJudgementIds.ToArray())));
                    writer.WriteLine(
                        "{0}.ProcessingCount={1}",
                        prefix,
                        definition.ProcessingSteps.Count.ToString(CultureInfo.InvariantCulture));
                    for (int processingIndex = 0; processingIndex < definition.ProcessingSteps.Count; processingIndex++)
                    {
                        ObjectDefinitionProcessingSettings processing = definition.ProcessingSteps[processingIndex];
                        string processingPrefix = prefix + ".Processing" +
                            (processingIndex + 1).ToString(CultureInfo.InvariantCulture);
                        writer.WriteLine("{0}.Id={1}", processingPrefix, Escape(processing.Id));
                        writer.WriteLine("{0}.DisplayName={1}", processingPrefix, Escape(processing.DisplayName));
                        writer.WriteLine("{0}.Method={1}", processingPrefix, Escape(processing.Method));
                        writer.WriteLine("{0}.Parameters={1}", processingPrefix, Escape(processing.Parameters));
                    }
                }

                writer.WriteLine();
                writer.WriteLine("[ObjectDetection]");
                writer.WriteLine(
                    "Count={0}",
                    settings.ObjectDetectionParameters.Count.ToString(CultureInfo.InvariantCulture));
                for (int index = 0; index < settings.ObjectDetectionParameters.Count; index++)
                {
                    ObjectDetectionParameterSettings parameter = settings.ObjectDetectionParameters[index];
                    string prefix = "Parameter" + (index + 1).ToString(CultureInfo.InvariantCulture);
                    writer.WriteLine("{0}.Id={1}", prefix, Escape(parameter.Id));
                    writer.WriteLine("{0}.DisplayName={1}", prefix, Escape(parameter.DisplayName));
                    writer.WriteLine("{0}.GroupName={1}", prefix, Escape(parameter.GroupName));
                    writer.WriteLine("{0}.Parameters={1}", prefix, Escape(parameter.Parameters));
                    writer.WriteLine(
                        "{0}.ObjectDefinitionId={1}",
                        prefix,
                        Escape(parameter.ObjectDefinitionId));
                    writer.WriteLine(
                        "{0}.ColumnCount={1}",
                        prefix,
                        parameter.ColumnCount.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine(
                        "{0}.RowCount={1}",
                        prefix,
                        parameter.RowCount.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.SourceMaskMode={1}", prefix, Escape(parameter.SourceMaskMode));
                    writer.WriteLine("{0}.SourceMaskPrimaryType={1}", prefix, Escape(parameter.SourceMaskPrimaryType));
                    writer.WriteLine("{0}.SourceMaskPrimaryId={1}", prefix, Escape(parameter.SourceMaskPrimaryId));
                    writer.WriteLine("{0}.SourceMaskPrimaryNamespace={1}", prefix, Escape(parameter.SourceMaskPrimaryNamespace));
                    writer.WriteLine("{0}.SourceMaskOperation={1}", prefix, Escape(parameter.SourceMaskOperation));
                    writer.WriteLine("{0}.SourceMaskSecondaryType={1}", prefix, Escape(parameter.SourceMaskSecondaryType));
                    writer.WriteLine("{0}.SourceMaskSecondaryId={1}", prefix, Escape(parameter.SourceMaskSecondaryId));
                    writer.WriteLine("{0}.SourceMaskSecondaryNamespace={1}", prefix, Escape(parameter.SourceMaskSecondaryNamespace));
                    writer.WriteLine("{0}.FlatFieldMaskMode={1}", prefix, Escape(parameter.FlatFieldMaskMode));
                    writer.WriteLine("{0}.FlatFieldMaskPrimaryType={1}", prefix, Escape(parameter.FlatFieldMaskPrimaryType));
                    writer.WriteLine("{0}.FlatFieldMaskPrimaryId={1}", prefix, Escape(parameter.FlatFieldMaskPrimaryId));
                    writer.WriteLine("{0}.FlatFieldMaskPrimaryNamespace={1}", prefix, Escape(parameter.FlatFieldMaskPrimaryNamespace));
                    writer.WriteLine("{0}.FlatFieldMaskOperation={1}", prefix, Escape(parameter.FlatFieldMaskOperation));
                    writer.WriteLine("{0}.FlatFieldMaskSecondaryType={1}", prefix, Escape(parameter.FlatFieldMaskSecondaryType));
                    writer.WriteLine("{0}.FlatFieldMaskSecondaryId={1}", prefix, Escape(parameter.FlatFieldMaskSecondaryId));
                    writer.WriteLine("{0}.FlatFieldMaskSecondaryNamespace={1}", prefix, Escape(parameter.FlatFieldMaskSecondaryNamespace));
                    writer.WriteLine("{0}.FlatFieldMaskDisplayName={1}", prefix, Escape(parameter.FlatFieldMaskDisplayName));
                    writer.WriteLine("{0}.FlatFieldUseMaskMode={1}", prefix, Escape(parameter.FlatFieldUseMaskMode));
                    writer.WriteLine("{0}.FlatFieldUseMaskPrimaryType={1}", prefix, Escape(parameter.FlatFieldUseMaskPrimaryType));
                    writer.WriteLine("{0}.FlatFieldUseMaskPrimaryId={1}", prefix, Escape(parameter.FlatFieldUseMaskPrimaryId));
                    writer.WriteLine("{0}.FlatFieldUseMaskPrimaryNamespace={1}", prefix, Escape(parameter.FlatFieldUseMaskPrimaryNamespace));
                    writer.WriteLine("{0}.FlatFieldUseMaskOperation={1}", prefix, Escape(parameter.FlatFieldUseMaskOperation));
                    writer.WriteLine("{0}.FlatFieldUseMaskSecondaryType={1}", prefix, Escape(parameter.FlatFieldUseMaskSecondaryType));
                    writer.WriteLine("{0}.FlatFieldUseMaskSecondaryId={1}", prefix, Escape(parameter.FlatFieldUseMaskSecondaryId));
                    writer.WriteLine("{0}.FlatFieldUseMaskSecondaryNamespace={1}", prefix, Escape(parameter.FlatFieldUseMaskSecondaryNamespace));
                    writer.WriteLine("{0}.FlatFieldUseMaskDisplayName={1}", prefix, Escape(parameter.FlatFieldUseMaskDisplayName));
                    writer.WriteLine(
                        "{0}.FlatFieldSamplePositionConfigured={1}",
                        prefix,
                        parameter.FlatFieldSamplePositionConfigured ? "1" : "0");
                    writer.WriteLine(
                        "{0}.FlatFieldSampleYRatio={1}",
                        prefix,
                        parameter.FlatFieldSampleYRatio.ToString("R", CultureInfo.InvariantCulture));
                    writer.WriteLine(
                        "{0}.FlatFieldSamplingHeight={1}",
                        prefix,
                        parameter.FlatFieldSamplingHeight.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine(
                        "{0}.FlatFieldTargetGray={1}",
                        prefix,
                        parameter.FlatFieldTargetGray.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine(
                        "{0}.FlatFieldSmoothingMode={1}",
                        prefix,
                        Escape(parameter.FlatFieldSmoothingMode));
                    writer.WriteLine(
                        "{0}.FlatFieldSmoothingWindow={1}",
                        prefix,
                        parameter.FlatFieldSmoothingWindow.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine(
                        "{0}.FlatFieldSavedImageWidth={1}",
                        prefix,
                        parameter.FlatFieldSavedImageWidth.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine(
                        "{0}.FlatFieldSavedTargetGray={1}",
                        prefix,
                        parameter.FlatFieldSavedTargetGray.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine(
                        "{0}.FlatFieldSavedProfileData={1}",
                        prefix,
                        Escape(parameter.FlatFieldSavedProfileData));
                    writer.WriteLine(
                        "{0}.FlatFieldSavedSettingsSignature={1}",
                        prefix,
                        Escape(parameter.FlatFieldSavedSettingsSignature));
                    writer.WriteLine("{0}.MeasurementMode={1}", prefix, Escape(parameter.MeasurementMode));
                    writer.WriteLine("{0}.MeasurementDirection={1}", prefix, Escape(parameter.MeasurementDirection));
                    writer.WriteLine(
                        "{0}.MeasurementLineCount={1}",
                        prefix,
                        parameter.MeasurementLineCount.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine(
                        "{0}.MeasurementLengthMode={1}",
                        prefix,
                        Escape(parameter.MeasurementLengthMode));
                    writer.WriteLine(
                        "{0}.MeasurementClipLinesToMask={1}",
                        prefix,
                        parameter.MeasurementClipLinesToMask ? "1" : "0");
                    writer.WriteLine(
                        "{0}.MeasurementLineConfigured={1}",
                        prefix,
                        parameter.MeasurementLineConfigured ? "1" : "0");
                    writer.WriteLine("{0}.MeasurementStartX={1}", prefix, parameter.MeasurementStartX.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.MeasurementStartY={1}", prefix, parameter.MeasurementStartY.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.MeasurementEndX={1}", prefix, parameter.MeasurementEndX.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.MeasurementEndY={1}", prefix, parameter.MeasurementEndY.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.MeasurementSecondStartX={1}", prefix, parameter.MeasurementSecondStartX.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.MeasurementSecondStartY={1}", prefix, parameter.MeasurementSecondStartY.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.MeasurementSecondEndX={1}", prefix, parameter.MeasurementSecondEndX.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.MeasurementSecondEndY={1}", prefix, parameter.MeasurementSecondEndY.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.MeasurementName={1}", prefix, Escape(parameter.MeasurementName));
                    writer.WriteLine("{0}.MeasurementLineOrder={1}", prefix, Escape(parameter.MeasurementLineOrder));
                    writer.WriteLine("{0}.MeasurementSecondLineOrder={1}", prefix, Escape(parameter.MeasurementSecondLineOrder));
                    writer.WriteLine("{0}.MeasurementStartOutsideRoi={1}", prefix, parameter.MeasurementStartOutsideRoi ? "1" : "0");
                    writer.WriteLine("{0}.MeasurementEndOutsideRoi={1}", prefix, parameter.MeasurementEndOutsideRoi ? "1" : "0");
                    writer.WriteLine("{0}.MeasurementSecondStartOutsideRoi={1}", prefix, parameter.MeasurementSecondStartOutsideRoi ? "1" : "0");
                    writer.WriteLine("{0}.MeasurementSecondEndOutsideRoi={1}", prefix, parameter.MeasurementSecondEndOutsideRoi ? "1" : "0");
                    writer.WriteLine("{0}.MeasurementSourceMaskDisplayName={1}", prefix, Escape(parameter.MeasurementSourceMaskDisplayName));
                    writer.WriteLine("{0}.DefectInspectionRegionId={1}", prefix, Escape(parameter.DefectInspectionRegionId));
                    writer.WriteLine("{0}.DefectInspectionRegionObjectDefinitionId={1}", prefix, Escape(parameter.DefectInspectionRegionObjectDefinitionId));
                    writer.WriteLine("{0}.DefectInspectionRegionReferenceObjectNumber={1}", prefix, parameter.DefectInspectionRegionReferenceObjectNumber.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectInspectionRegionConfigured={1}", prefix, parameter.DefectInspectionRegionConfigured ? "1" : "0");
                    writer.WriteLine("{0}.DefectInspectionRegionLeft={1}", prefix, parameter.DefectInspectionRegionLeft.ToString("R", CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectInspectionRegionTop={1}", prefix, parameter.DefectInspectionRegionTop.ToString("R", CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectInspectionRegionRight={1}", prefix, parameter.DefectInspectionRegionRight.ToString("R", CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectInspectionRegionBottom={1}", prefix, parameter.DefectInspectionRegionBottom.ToString("R", CultureInfo.InvariantCulture));
                    WriteObjectDetectionInspectionRegions(
                        writer,
                        prefix,
                        parameter.DefectInspectionRegions);
                    WriteObjectDetectionRoiGroups(writer, prefix, parameter.DefectInspectionRoiGroups);
                    writer.WriteLine("{0}.DefectFrequencyRoiGroupId={1}", prefix, Escape(parameter.DefectFrequencyRoiGroupId));
                    writer.WriteLine("{0}.DefectParallelExecutionEnabled={1}", prefix, parameter.DefectParallelExecutionEnabled ? "1" : "0");
                    writer.WriteLine("{0}.DefectIntegrationMergeDark={1}", prefix, parameter.DefectIntegrationMergeDark ? "1" : "0");
                    writer.WriteLine("{0}.DefectIntegrationMergeBright={1}", prefix, parameter.DefectIntegrationMergeBright ? "1" : "0");
                    writer.WriteLine("{0}.DefectIntegrationMergeDarkBright={1}", prefix, parameter.DefectIntegrationMergeDarkBright ? "1" : "0");
                    writer.WriteLine("{0}.DefectIntegrationIncludeFrequency={1}", prefix, parameter.DefectIntegrationIncludeFrequency ? "1" : "0");
                    writer.WriteLine("{0}.DefectIntegrationIncludeFrequency2={1}", prefix, parameter.DefectIntegrationIncludeFrequency2 ? "1" : "0");
                    writer.WriteLine("{0}.DefectIntegrationIncludeVisionAuto={1}", prefix, parameter.DefectIntegrationIncludeVisionAuto ? "1" : "0");
                    writer.WriteLine("{0}.DefectIntegrationMergeDistancePixels={1}", prefix, parameter.DefectIntegrationMergeDistancePixels.ToString("R", CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectFrequencyEnabled={1}", prefix, parameter.DefectFrequencyEnabled ? "1" : "0");
                    writer.WriteLine("{0}.VisionAutoEnabled={1}", prefix, parameter.VisionAutoEnabled ? "1" : "0");
                    writer.WriteLine("{0}.VisionAutoRecipePath={1}", prefix, Escape(parameter.VisionAutoRecipePath));
                    writer.WriteLine("{0}.VisionAutoRecipeHash={1}", prefix, Escape(parameter.VisionAutoRecipeHash));
                    writer.WriteLine("{0}.VisionAutoRegionId={1}", prefix, Escape(parameter.VisionAutoRegionId));
                    writer.WriteLine("{0}.DefectFrequencyScanHeight={1}", prefix, parameter.DefectFrequencyScanHeight.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectFrequencyVerticalStretchPercent={1}", prefix, parameter.DefectFrequencyVerticalStretchPercent.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectFrequencySensitivity={1}", prefix, parameter.DefectFrequencySensitivity.ToString("R", CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectFrequencyContrastEnabled={1}", prefix, parameter.DefectFrequencyContrastEnabled ? "1" : "0");
                    writer.WriteLine("{0}.DefectFrequencyContrastGain={1}", prefix, parameter.DefectFrequencyContrastGain.ToString("R", CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectFrequencyPreprocessMethod={1}", prefix, Escape(parameter.DefectFrequencyPreprocessMethod));
                    writer.WriteLine("{0}.DefectFrequencyGaussianKernelWidth={1}", prefix, parameter.DefectFrequencyGaussianKernelWidth.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectFrequencyGaussianKernelHeight={1}", prefix, parameter.DefectFrequencyGaussianKernelHeight.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectFrequencyGaussianSigmaX={1}", prefix, parameter.DefectFrequencyGaussianSigmaX.ToString("R", CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectFrequencyGaussianSigmaY={1}", prefix, parameter.DefectFrequencyGaussianSigmaY.ToString("R", CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectFrequencyMedianKernelSize={1}", prefix, parameter.DefectFrequencyMedianKernelSize.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectFrequencyNeighborComparisonEnabled={1}", prefix, parameter.DefectFrequencyNeighborComparisonEnabled ? "1" : "0");
                    writer.WriteLine("{0}.DefectFrequencyNeighborReferenceRadius={1}", prefix, parameter.DefectFrequencyNeighborReferenceRadius.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectFrequencyNeighborSensitivity={1}", prefix, parameter.DefectFrequencyNeighborSensitivity.ToString("R", CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectFrequencyEnhancementMethod={1}", prefix, Escape(parameter.DefectFrequencyEnhancementMethod));
                    writer.WriteLine("{0}.DefectFrequencyLocalBackgroundKernelSize={1}", prefix, parameter.DefectFrequencyLocalBackgroundKernelSize.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectFrequencyLocalBackgroundGain={1}", prefix, parameter.DefectFrequencyLocalBackgroundGain.ToString("R", CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectFrequencyClaheClipLimit={1}", prefix, parameter.DefectFrequencyClaheClipLimit.ToString("R", CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectFrequencyClaheTileGridSize={1}", prefix, parameter.DefectFrequencyClaheTileGridSize.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine("{0}.DefectFrequencyShowHeatmap={1}", prefix, parameter.DefectFrequencyShowHeatmap ? "1" : "0");
                    writer.WriteLine("{0}.DefectFrequencyShowAnomalyBoxes={1}", prefix, parameter.DefectFrequencyShowAnomalyBoxes ? "1" : "0");
                    writer.WriteLine("{0}.DefectFrequencyShowNeighborHeatmap={1}", prefix, parameter.DefectFrequencyShowNeighborHeatmap ? "1" : "0");
                    writer.WriteLine("{0}.DefectFrequencyShowNeighborAnomalyBoxes={1}", prefix, parameter.DefectFrequencyShowNeighborAnomalyBoxes ? "1" : "0");
                    writer.WriteLine("{0}.DefectFrequencyShowHealthyReferenceCells={1}", prefix, parameter.DefectFrequencyShowHealthyReferenceCells ? "1" : "0");
                    WriteObjectDetectionFrequencySettings(
                        writer,
                        prefix + ".DefectFrequency2",
                        parameter.DefectFrequency2Settings);
                    List<ObjectDetectionDefectCoreSettings> defectCores =
                        parameter.DefectDetectionCores ?? new List<ObjectDetectionDefectCoreSettings>();
                    writer.WriteLine(
                        "{0}.DefectDetectionCoreCount={1}",
                        prefix,
                        defectCores.Count.ToString(CultureInfo.InvariantCulture));
                    for (int coreIndex = 0; coreIndex < defectCores.Count; coreIndex++)
                    {
                        ObjectDetectionDefectCoreSettings core = defectCores[coreIndex];
                        if (core == null)
                        {
                            continue;
                        }

                        string corePrefix = prefix + ".DefectCore" +
                            (coreIndex + 1).ToString(CultureInfo.InvariantCulture);
                        writer.WriteLine("{0}.Id={1}", corePrefix, Escape(core.Id));
                        writer.WriteLine("{0}.CoreKey={1}", corePrefix, Escape(core.CoreKey));
                        writer.WriteLine("{0}.InspectionPurpose={1}", corePrefix, Escape(core.InspectionPurpose));
                        writer.WriteLine("{0}.RoiGroupId={1}", corePrefix, Escape(core.RoiGroupId));
                        writer.WriteLine("{0}.ContrastAdjustmentEnabled={1}", corePrefix, core.ContrastAdjustmentEnabled ? "1" : "0");
                        writer.WriteLine("{0}.ContrastGain={1}", corePrefix, core.ContrastGain.ToString("R", CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.PreprocessMethod={1}", corePrefix, Escape(core.PreprocessMethod));
                        writer.WriteLine("{0}.DefectEnhancementMethod={1}", corePrefix, Escape(core.DefectEnhancementMethod));
                        writer.WriteLine("{0}.LocalBackgroundKernelSize={1}", corePrefix, core.LocalBackgroundKernelSize.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.LocalBackgroundGain={1}", corePrefix, core.LocalBackgroundGain.ToString("R", CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.ClaheClipLimit={1}", corePrefix, core.ClaheClipLimit.ToString("R", CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.ClaheTileGridSize={1}", corePrefix, core.ClaheTileGridSize.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.GaussianKernelWidth={1}", corePrefix, core.GaussianKernelWidth.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.GaussianKernelHeight={1}", corePrefix, core.GaussianKernelHeight.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.GaussianSigmaX={1}", corePrefix, core.GaussianSigmaX.ToString("R", CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.GaussianSigmaY={1}", corePrefix, core.GaussianSigmaY.ToString("R", CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.MedianKernelSize={1}", corePrefix, core.MedianKernelSize.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.DarkThresholdEnabled={1}", corePrefix, core.DarkThresholdEnabled ? "1" : "0");
                        writer.WriteLine("{0}.DarkThreshold={1}", corePrefix, core.DarkThreshold.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.BrightThresholdEnabled={1}", corePrefix, core.BrightThresholdEnabled ? "1" : "0");
                        writer.WriteLine("{0}.BrightThreshold={1}", corePrefix, core.BrightThreshold.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.ErodeEnabled={1}", corePrefix, core.ErodeEnabled ? "1" : "0");
                        writer.WriteLine("{0}.ErodeKernelSize={1}", corePrefix, core.ErodeKernelSize.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.ErodeIterations={1}", corePrefix, core.ErodeIterations.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.DilateEnabled={1}", corePrefix, core.DilateEnabled ? "1" : "0");
                        writer.WriteLine("{0}.DilateKernelSize={1}", corePrefix, core.DilateKernelSize.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.DilateIterations={1}", corePrefix, core.DilateIterations.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.MinimumArea={1}", corePrefix, core.MinimumArea.ToString("R", CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.MinimumWidthMillimeters={1}", corePrefix, core.MinimumWidthMillimeters.ToString("R", CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.MaximumWidthMillimeters={1}", corePrefix, core.MaximumWidthMillimeters.ToString("R", CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.MinimumHeightMillimeters={1}", corePrefix, core.MinimumHeightMillimeters.ToString("R", CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.MaximumHeightMillimeters={1}", corePrefix, core.MaximumHeightMillimeters.ToString("R", CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.ShowMask={1}", corePrefix, core.ShowMask ? "1" : "0");
                        writer.WriteLine("{0}.ShowRedBoxes={1}", corePrefix, core.ShowRedBoxes ? "1" : "0");
                        writer.WriteLine("{0}.ShowOrangeBoxes={1}", corePrefix, core.ShowOrangeBoxes ? "1" : "0");
                        writer.WriteLine("{0}.Enabled={1}", corePrefix, core.Enabled ? "1" : "0");
                    }
                    List<ObjectDetectionMeasurementRecordSettings> measurementRecords =
                        parameter.MeasurementRecords ?? new List<ObjectDetectionMeasurementRecordSettings>();
                    writer.WriteLine(
                        "{0}.MeasurementRecordCount={1}",
                        prefix,
                        measurementRecords.Count.ToString(CultureInfo.InvariantCulture));
                    for (int recordIndex = 0; recordIndex < measurementRecords.Count; recordIndex++)
                    {
                        ObjectDetectionMeasurementRecordSettings record = measurementRecords[recordIndex];
                        string recordPrefix = prefix + ".MeasurementRecord" +
                            (recordIndex + 1).ToString(CultureInfo.InvariantCulture);
                        writer.WriteLine("{0}.Id={1}", recordPrefix, Escape(record.Id));
                        writer.WriteLine("{0}.Number={1}", recordPrefix, record.Number.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.Name={1}", recordPrefix, Escape(record.Name));
                        writer.WriteLine("{0}.Mode={1}", recordPrefix, Escape(record.Mode));
                        writer.WriteLine("{0}.Direction={1}", recordPrefix, Escape(record.Direction));
                        writer.WriteLine("{0}.LineCount={1}", recordPrefix, record.LineCount.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.LengthMode={1}", recordPrefix, Escape(record.LengthMode));
                        writer.WriteLine("{0}.LineOrder={1}", recordPrefix, Escape(record.LineOrder));
                        writer.WriteLine("{0}.SecondLineOrder={1}", recordPrefix, Escape(record.SecondLineOrder));
                        writer.WriteLine("{0}.StartOutsideRoi={1}", recordPrefix, record.StartOutsideRoi ? "1" : "0");
                        writer.WriteLine("{0}.EndOutsideRoi={1}", recordPrefix, record.EndOutsideRoi ? "1" : "0");
                        writer.WriteLine("{0}.SecondStartOutsideRoi={1}", recordPrefix, record.SecondStartOutsideRoi ? "1" : "0");
                        writer.WriteLine("{0}.SecondEndOutsideRoi={1}", recordPrefix, record.SecondEndOutsideRoi ? "1" : "0");
                        writer.WriteLine("{0}.SourceMaskDisplayName={1}", recordPrefix, Escape(record.SourceMaskDisplayName));
                        writer.WriteLine("{0}.SourceMaskMode={1}", recordPrefix, Escape(record.SourceMaskMode));
                        writer.WriteLine("{0}.SourceMaskPrimaryType={1}", recordPrefix, Escape(record.SourceMaskPrimaryType));
                        writer.WriteLine("{0}.SourceMaskPrimaryId={1}", recordPrefix, Escape(record.SourceMaskPrimaryId));
                        writer.WriteLine("{0}.SourceMaskPrimaryNamespace={1}", recordPrefix, Escape(record.SourceMaskPrimaryNamespace));
                        writer.WriteLine("{0}.SourceMaskOperation={1}", recordPrefix, Escape(record.SourceMaskOperation));
                        writer.WriteLine("{0}.SourceMaskSecondaryType={1}", recordPrefix, Escape(record.SourceMaskSecondaryType));
                        writer.WriteLine("{0}.SourceMaskSecondaryId={1}", recordPrefix, Escape(record.SourceMaskSecondaryId));
                        writer.WriteLine("{0}.SourceMaskSecondaryNamespace={1}", recordPrefix, Escape(record.SourceMaskSecondaryNamespace));
                        writer.WriteLine("{0}.StartX={1}", recordPrefix, record.StartX.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.StartY={1}", recordPrefix, record.StartY.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.EndX={1}", recordPrefix, record.EndX.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.EndY={1}", recordPrefix, record.EndY.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.SecondStartX={1}", recordPrefix, record.SecondStartX.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.SecondStartY={1}", recordPrefix, record.SecondStartY.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.SecondEndX={1}", recordPrefix, record.SecondEndX.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.SecondEndY={1}", recordPrefix, record.SecondEndY.ToString(CultureInfo.InvariantCulture));
                    }

                    List<ObjectDetectionGoodJudgementRuleSettings> goodJudgementRules =
                        parameter.GoodJudgementRules ?? new List<ObjectDetectionGoodJudgementRuleSettings>();
                    writer.WriteLine(
                        "{0}.GoodJudgementRuleCount={1}",
                        prefix,
                        goodJudgementRules.Count.ToString(CultureInfo.InvariantCulture));
                    for (int ruleIndex = 0; ruleIndex < goodJudgementRules.Count; ruleIndex++)
                    {
                        ObjectDetectionGoodJudgementRuleSettings rule = goodJudgementRules[ruleIndex];
                        string rulePrefix = prefix + ".GoodJudgementRule" +
                            (ruleIndex + 1).ToString(CultureInfo.InvariantCulture);
                        writer.WriteLine("{0}.Id={1}", rulePrefix, Escape(rule.Id));
                        writer.WriteLine("{0}.Number={1}", rulePrefix, rule.Number.ToString(CultureInfo.InvariantCulture));
                        writer.WriteLine("{0}.Name={1}", rulePrefix, Escape(rule.Name));
                        writer.WriteLine("{0}.Enabled={1}", rulePrefix, rule.Enabled ? "1" : "0");
                        writer.WriteLine("{0}.CalculationExpression={1}", rulePrefix, Escape(rule.CalculationExpression));
                        writer.WriteLine("{0}.SpecificationExpression={1}", rulePrefix, Escape(rule.SpecificationExpression));
                        writer.WriteLine("{0}.AlternativeCalculationExpression={1}", rulePrefix, Escape(rule.AlternativeCalculationExpression));
                        writer.WriteLine("{0}.AlternativeSpecificationExpression={1}", rulePrefix, Escape(rule.AlternativeSpecificationExpression));
                    }
                }

                writer.WriteLine();
                writer.WriteLine("[Password]");
                writer.WriteLine("operator={0}", Escape(operatorPassword));
                writer.WriteLine("Engineer={0}", Escape(engineerPassword));
                writer.WriteLine("Admin={0}", Escape(adminPassword));
                writer.WriteLine("Monitor={0}", Escape(monitorPassword));
            });
        }

        private static void EnsureAllEntityIds(SystemParameterSettings settings)
        {
            EnsureRoiIds(settings.RoiRegions);
            EnsureStepIds(settings.ImageProcessingSteps);
            EnsureStepIds(settings.ImagePreprocessingSteps);
            EnsureImageProcessingGroupIds(settings.ImageProcessingGroups);
            EnsureImageProcessingGroupIds(settings.ImagePreprocessingGroups);
            EnsureImageRelationGroupIds(settings.ImageRelationGroups);
            EnsureImageRelationIds(settings.ImageRelations);
            EnsureObjectJudgementGroupIds(settings.ObjectJudgementGroups);

            var objectIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (ObjectJudgementSettings objectJudgement in settings.ObjectJudgements)
            {
                objectJudgement.Id = EnsureUniqueId(objectJudgement.Id, objectIds);
                EnsureObjectJudgementProcessingIds(objectJudgement.ProcessingSteps);
            }

            var definitionIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (ObjectDefinitionSettings definition in settings.ObjectDefinitions)
            {
                definition.Id = EnsureUniqueId(definition.Id, definitionIds);
                EnsureObjectDefinitionProcessingIds(definition.ProcessingSteps);
            }

            var objectDetectionParameterIds = new HashSet<string>(StringComparer.Ordinal);
            var defectInspectionRegionIds = new HashSet<string>(StringComparer.Ordinal);
            var defectInspectionItemIds = new HashSet<string>(StringComparer.Ordinal);
            var defectCoreIds = new HashSet<string>(StringComparer.Ordinal);
            var defectRoiGroupIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (ObjectDetectionParameterSettings parameter in settings.ObjectDetectionParameters)
            {
                parameter.Id = EnsureUniqueId(parameter.Id, objectDetectionParameterIds);
                parameter.DefectInspectionRegionId = EnsureUniqueId(
                    parameter.DefectInspectionRegionId,
                    defectInspectionRegionIds);
                parameter.DefectInspectionRegions = (parameter.DefectInspectionRegions ??
                    new List<ObjectDetectionInspectionRegionSettings>())
                    .Where(region => region != null)
                    .ToList();
                for (int regionIndex = 0;
                    regionIndex < parameter.DefectInspectionRegions.Count;
                    regionIndex++)
                {
                    ObjectDetectionInspectionRegionSettings region =
                        parameter.DefectInspectionRegions[regionIndex];
                    region.Id = EnsureUniqueId(region.Id, defectInspectionItemIds);
                    region.DisplayName = string.IsNullOrWhiteSpace(region.DisplayName)
                        ? "ROI " + (regionIndex + 1).ToString(CultureInfo.InvariantCulture)
                        : region.DisplayName.Trim();
                    region.ObjectDefinitionId = region.ObjectDefinitionId ?? string.Empty;
                    region.ReferenceObjectNumber = Math.Max(0,
                        region.ReferenceObjectNumber > 0
                            ? region.ReferenceObjectNumber
                            : region.ObjectNumber);
                    region.ObjectNumber = region.ReferenceObjectNumber;
                    region.Left = ClampUnit(region.Left);
                    region.Top = ClampUnit(region.Top);
                    region.Right = ClampUnit(region.Right);
                    region.Bottom = ClampUnit(region.Bottom);
                }
                parameter.DefectInspectionRoiGroups = parameter.DefectInspectionRoiGroups ??
                    new List<ObjectDetectionRoiGroupSettings>();
                parameter.DefectFrequencyRoiGroupId = parameter.DefectFrequencyRoiGroupId ?? string.Empty;
                parameter.DefectInspectionRoiGroups = parameter.DefectInspectionRoiGroups
                    .Where(group => group != null)
                    .ToList();
                for (int groupIndex = 0;
                    groupIndex < parameter.DefectInspectionRoiGroups.Count;
                    groupIndex++)
                {
                    ObjectDetectionRoiGroupSettings group =
                        parameter.DefectInspectionRoiGroups[groupIndex];
                    group.Id = EnsureUniqueId(group.Id, defectRoiGroupIds);
                    group.DisplayName = string.IsNullOrWhiteSpace(group.DisplayName)
                        ? "ROI 組 " + (groupIndex + 1).ToString(CultureInfo.InvariantCulture)
                        : group.DisplayName.Trim();
                    group.ObjectDefinitionId = group.ObjectDefinitionId ?? string.Empty;
                    group.RoiObjectNumbers = (group.RoiObjectNumbers ?? new List<int>())
                        .Where(number => number > 0)
                        .Distinct()
                        .OrderBy(number => number)
                        .ToList();
                    group.RoiIds = (group.RoiIds ?? new List<string>())
                        .Where(id => !string.IsNullOrWhiteSpace(id))
                        .Distinct(StringComparer.Ordinal)
                        .ToList();
                }
                MigrateLegacyObjectDetectionInspectionRegions(parameter);
                NormalizeSharedObjectDetectionInspectionRegions(parameter);
                if (parameter.DefectDetectionCores == null)
                {
                    parameter.DefectDetectionCores = new List<ObjectDetectionDefectCoreSettings>();
                }
                string[] defectCoreKeys =
                {
                    "FlatField", "Contrast1", "Contrast2", "Contrast3",
                    "Contrast4", "Contrast5", "Contrast6"
                };
                for (int coreIndex = 0; coreIndex < parameter.DefectDetectionCores.Count; coreIndex++)
                {
                    ObjectDetectionDefectCoreSettings core = parameter.DefectDetectionCores[coreIndex];
                    if (core == null)
                    {
                        continue;
                    }

                    if (coreIndex < defectCoreKeys.Length)
                    {
                        core.CoreKey = defectCoreKeys[coreIndex];
                        core.Id = parameter.Id + ":DefectCore:" + core.CoreKey;
                    }
                }
                foreach (ObjectDetectionDefectCoreSettings core in parameter.DefectDetectionCores)
                {
                    if (core != null)
                    {
                        core.Id = EnsureUniqueId(core.Id, defectCoreIds);
                        core.RoiGroupId = core.RoiGroupId ?? string.Empty;
                    }
                }
                if (parameter.DefectFrequency2Settings != null)
                {
                    parameter.DefectFrequency2Settings.RoiGroupId =
                        parameter.DefectFrequency2Settings.RoiGroupId ?? string.Empty;
                }
                NormalizeObjectDetectionMeasurementRecordMaskSources(parameter);
                EnsureObjectDetectionMeasurementRecordIds(parameter.MeasurementRecords);
                EnsureObjectDetectionMeasurementRecordNumbers(parameter.MeasurementRecords);
                EnsureObjectDetectionGoodJudgementRuleIds(parameter.GoodJudgementRules);
                EnsureObjectDetectionGoodJudgementRuleNumbers(parameter.GoodJudgementRules);
            }

            RepairReferences(settings);
        }

        private static void NormalizeObjectDetectionMeasurementRecordMaskSources(
            ObjectDetectionParameterSettings parameter)
        {
            if (parameter == null || parameter.MeasurementRecords == null)
            {
                return;
            }

            foreach (ObjectDetectionMeasurementRecordSettings record in parameter.MeasurementRecords)
            {
                if (record == null)
                {
                    continue;
                }

                // Measurement records were introduced after the parameter-level
                // MASK settings. Backfill old records once when they are loaded.
                if (string.IsNullOrWhiteSpace(record.SourceMaskPrimaryId) &&
                    !string.IsNullOrWhiteSpace(parameter.SourceMaskPrimaryId))
                {
                    record.SourceMaskMode = parameter.SourceMaskMode;
                    record.SourceMaskPrimaryType = parameter.SourceMaskPrimaryType;
                    record.SourceMaskPrimaryId = parameter.SourceMaskPrimaryId;
                    record.SourceMaskPrimaryNamespace = parameter.SourceMaskPrimaryNamespace;
                    record.SourceMaskOperation = parameter.SourceMaskOperation;
                    record.SourceMaskSecondaryType = parameter.SourceMaskSecondaryType;
                    record.SourceMaskSecondaryId = parameter.SourceMaskSecondaryId;
                    record.SourceMaskSecondaryNamespace = parameter.SourceMaskSecondaryNamespace;
                }

                if (string.IsNullOrWhiteSpace(record.SourceMaskDisplayName) ||
                    string.Equals(record.SourceMaskDisplayName, "未指定來源 MASK", StringComparison.Ordinal))
                {
                    record.SourceMaskDisplayName = string.IsNullOrWhiteSpace(
                        parameter.MeasurementSourceMaskDisplayName)
                        ? "未指定來源 MASK"
                        : parameter.MeasurementSourceMaskDisplayName;
                }
            }
        }

        private static void EnsureObjectDefinitionProcessingIds(
            List<ObjectDefinitionProcessingSettings> processingSteps)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (ObjectDefinitionProcessingSettings processing in processingSteps)
            {
                processing.Id = EnsureUniqueId(processing.Id, ids);
            }
        }

        private static void EnsureObjectDetectionMeasurementRecordIds(
            List<ObjectDetectionMeasurementRecordSettings> records)
        {
            if (records == null)
            {
                return;
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (ObjectDetectionMeasurementRecordSettings record in records)
            {
                if (record != null)
                {
                    record.Id = EnsureUniqueId(record.Id, ids);
                }
            }
        }

        private static void EnsureObjectDetectionMeasurementRecordNumbers(
            List<ObjectDetectionMeasurementRecordSettings> records)
        {
            if (records == null)
            {
                return;
            }

            var usedNumbers = new HashSet<int>();
            int nextNumber = 1;
            foreach (ObjectDetectionMeasurementRecordSettings record in records)
            {
                if (record == null)
                {
                    continue;
                }

                if (record.Number > 0 && usedNumbers.Add(record.Number))
                {
                    if (record.Number < int.MaxValue)
                    {
                        nextNumber = Math.Max(nextNumber, record.Number + 1);
                    }

                    continue;
                }

                while (usedNumbers.Contains(nextNumber))
                {
                    nextNumber++;
                }

                record.Number = nextNumber;
                usedNumbers.Add(nextNumber);
                if (nextNumber < int.MaxValue)
                {
                    nextNumber++;
                }
            }
        }

        private static void EnsureObjectDetectionGoodJudgementRuleIds(
            List<ObjectDetectionGoodJudgementRuleSettings> rules)
        {
            if (rules == null)
            {
                return;
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (ObjectDetectionGoodJudgementRuleSettings rule in rules)
            {
                if (rule != null)
                {
                    rule.Id = EnsureUniqueId(rule.Id, ids);
                }
            }
        }

        private static void EnsureObjectDetectionGoodJudgementRuleNumbers(
            List<ObjectDetectionGoodJudgementRuleSettings> rules)
        {
            if (rules == null)
            {
                return;
            }

            var usedNumbers = new HashSet<int>();
            int nextNumber = 1;
            foreach (ObjectDetectionGoodJudgementRuleSettings rule in rules)
            {
                if (rule == null)
                {
                    continue;
                }

                if (rule.Number > 0 && usedNumbers.Add(rule.Number))
                {
                    if (rule.Number < int.MaxValue)
                    {
                        nextNumber = Math.Max(nextNumber, rule.Number + 1);
                    }

                    continue;
                }

                while (usedNumbers.Contains(nextNumber))
                {
                    nextNumber++;
                }

                rule.Number = nextNumber;
                usedNumbers.Add(nextNumber);
                if (nextNumber < int.MaxValue)
                {
                    nextNumber++;
                }
            }
        }

        private static void EnsureRoiIds(List<RoiRegionSettings> rois)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (RoiRegionSettings roi in rois)
            {
                roi.Id = EnsureUniqueId(roi.Id, ids);
            }
        }

        private static void EnsureStepIds(List<ImageProcessingStepSettings> steps)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (ImageProcessingStepSettings step in steps)
            {
                step.Id = EnsureUniqueId(step.Id, ids);
            }
        }

        private static void EnsureImageProcessingGroupIds(List<ImageProcessingGroupSettings> groups)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (ImageProcessingGroupSettings group in groups)
            {
                group.Id = EnsureUniqueId(group.Id, ids);
            }
        }

        private static void EnsureImageRelationGroupIds(List<ImageRelationGroupSettings> groups)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (ImageRelationGroupSettings group in groups)
            {
                group.Id = EnsureUniqueId(group.Id, ids);
            }
        }

        private static void EnsureImageRelationIds(List<ImageRelationSettings> relations)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (ImageRelationSettings relation in relations)
            {
                relation.Id = EnsureUniqueId(relation.Id, ids);
            }
        }

        private static void EnsureObjectJudgementGroupIds(List<ObjectJudgementGroupSettings> groups)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (ObjectJudgementGroupSettings group in groups)
            {
                group.Id = EnsureUniqueId(group.Id, ids);
            }
        }

        private static void EnsureObjectJudgementProcessingIds(
            List<ObjectJudgementProcessingSettings> processingSteps)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (ObjectJudgementProcessingSettings processing in processingSteps)
            {
                processing.Id = EnsureUniqueId(processing.Id, ids);
            }
        }

        private static string EnsureUniqueId(string id, HashSet<string> usedIds)
        {
            string normalizedId = id == null ? string.Empty : id.Trim();
            if (normalizedId.Length == 0 || usedIds.Contains(normalizedId))
            {
                do
                {
                    normalizedId = Guid.NewGuid().ToString("N");
                }
                while (usedIds.Contains(normalizedId));
            }

            usedIds.Add(normalizedId);
            return normalizedId;
        }

        private static void RepairReferences(SystemParameterSettings settings)
        {
            var preprocessingStepIds = new HashSet<string>(
                settings.ImagePreprocessingSteps.ConvertAll(step => step.Id),
                StringComparer.Ordinal);
            var preprocessingGroupIds = new HashSet<string>(
                settings.ImagePreprocessingGroups.ConvertAll(group => group.Id),
                StringComparer.Ordinal);
            var processingStepIds = new HashSet<string>(
                settings.ImageProcessingSteps.ConvertAll(step => step.Id),
                StringComparer.Ordinal);
            var processingGroupIds = new HashSet<string>(
                settings.ImageProcessingGroups.ConvertAll(group => group.Id),
                StringComparer.Ordinal);
            var relationIds = new HashSet<string>(
                settings.ImageRelations.ConvertAll(relation => relation.Id),
                StringComparer.Ordinal);
            var relationGroupIds = new HashSet<string>(
                settings.ImageRelationGroups.ConvertAll(group => group.Id),
                StringComparer.Ordinal);
            var objectJudgementIds = new HashSet<string>(
                settings.ObjectJudgements.ConvertAll(objectJudgement => objectJudgement.Id),
                StringComparer.Ordinal);
            var objectJudgementGroupIds = new HashSet<string>(
                settings.ObjectJudgementGroups.ConvertAll(group => group.Id),
                StringComparer.Ordinal);

            foreach (ImageProcessingStepSettings step in settings.ImageProcessingSteps)
            {
                if (!string.IsNullOrWhiteSpace(step.GroupId) &&
                    !processingGroupIds.Contains(step.GroupId))
                {
                    step.GroupId = string.Empty;
                }
            }

            foreach (ImageProcessingStepSettings step in settings.ImagePreprocessingSteps)
            {
                if (!string.IsNullOrWhiteSpace(step.GroupId) &&
                    !preprocessingGroupIds.Contains(step.GroupId))
                {
                    step.GroupId = string.Empty;
                }
            }

            foreach (ImageProcessingGroupSettings group in settings.ImageProcessingGroups)
            {
                if (!string.IsNullOrWhiteSpace(group.ParentGroupId) &&
                    !processingGroupIds.Contains(group.ParentGroupId))
                {
                    group.ParentGroupId = string.Empty;
                }
            }

            foreach (ImageProcessingGroupSettings group in settings.ImagePreprocessingGroups)
            {
                if (!string.IsNullOrWhiteSpace(group.ParentGroupId) &&
                    !preprocessingGroupIds.Contains(group.ParentGroupId))
                {
                    group.ParentGroupId = string.Empty;
                }
            }

            foreach (ImageRelationGroupSettings group in settings.ImageRelationGroups)
            {
                if (!string.IsNullOrWhiteSpace(group.ParentGroupId) &&
                    !relationGroupIds.Contains(group.ParentGroupId))
                {
                    group.ParentGroupId = string.Empty;
                }
            }

            foreach (ImageRelationSettings relation in settings.ImageRelations)
            {
                if (string.Equals(relation.SourceType, "Step", StringComparison.Ordinal) &&
                    !preprocessingStepIds.Contains(relation.SourceId))
                {
                    relation.SourceId = string.Empty;
                }
                else if (string.Equals(relation.SourceType, "Group", StringComparison.Ordinal) &&
                    !preprocessingGroupIds.Contains(relation.SourceId))
                {
                    relation.SourceId = string.Empty;
                }
                else if (string.Equals(relation.SourceType, "Original", StringComparison.Ordinal))
                {
                    relation.SourceId = string.Empty;
                }

                if (string.Equals(relation.ProcessingType, "Step", StringComparison.Ordinal) &&
                    !processingStepIds.Contains(relation.ProcessingId))
                {
                    relation.ProcessingId = string.Empty;
                }
                else if (string.Equals(relation.ProcessingType, "Group", StringComparison.Ordinal) &&
                    !processingGroupIds.Contains(relation.ProcessingId))
                {
                    relation.ProcessingId = string.Empty;
                }

                if (!string.IsNullOrWhiteSpace(relation.GroupId) &&
                    !relationGroupIds.Contains(relation.GroupId))
                {
                    relation.GroupId = string.Empty;
                }
            }

            foreach (ObjectJudgementSettings objectJudgement in settings.ObjectJudgements)
            {
                if (string.Equals(objectJudgement.RelationType, "Relation", StringComparison.Ordinal) &&
                    !relationIds.Contains(objectJudgement.RelationId))
                {
                    objectJudgement.RelationType = string.Empty;
                    objectJudgement.RelationId = string.Empty;
                }
                else if (string.Equals(objectJudgement.RelationType, "Group", StringComparison.Ordinal) &&
                    !relationGroupIds.Contains(objectJudgement.RelationId))
                {
                    objectJudgement.RelationType = string.Empty;
                    objectJudgement.RelationId = string.Empty;
                }

                if (!string.IsNullOrWhiteSpace(objectJudgement.GroupId) &&
                    !objectJudgementGroupIds.Contains(objectJudgement.GroupId))
                {
                    objectJudgement.GroupId = string.Empty;
                }
            }

            foreach (ObjectJudgementGroupSettings group in settings.ObjectJudgementGroups)
            {
                if (!string.IsNullOrWhiteSpace(group.ParentGroupId) &&
                    !objectJudgementGroupIds.Contains(group.ParentGroupId))
                {
                    group.ParentGroupId = string.Empty;
                }
            }

            foreach (ObjectDefinitionSettings definition in settings.ObjectDefinitions)
            {
                definition.ObjectJudgementIds.RemoveAll(id => !objectJudgementIds.Contains(id));
                if (string.Equals(definition.SourceType, "ObjectJudgement", StringComparison.Ordinal) &&
                    !string.IsNullOrWhiteSpace(definition.SourceId) &&
                    !objectJudgementIds.Contains(definition.SourceId))
                {
                    definition.SourceId = string.Empty;
                }
                else if (string.Equals(definition.SourceType, "Group", StringComparison.Ordinal) &&
                    !string.IsNullOrWhiteSpace(definition.SourceId) &&
                    !objectJudgementGroupIds.Contains(definition.SourceId))
                {
                    definition.SourceId = string.Empty;
                }

                if (!string.Equals(definition.SourceRelationType, "Relation", StringComparison.Ordinal) &&
                    !string.Equals(definition.SourceRelationType, "Group", StringComparison.Ordinal))
                {
                    definition.SourceRelationType = string.Empty;
                    definition.SourceRelationId = string.Empty;
                }
                else if (string.Equals(definition.SourceRelationType, "Relation", StringComparison.Ordinal) &&
                    !relationIds.Contains(definition.SourceRelationId))
                {
                    definition.SourceRelationType = string.Empty;
                    definition.SourceRelationId = string.Empty;
                }
                else if (string.Equals(definition.SourceRelationType, "Group", StringComparison.Ordinal) &&
                    !relationGroupIds.Contains(definition.SourceRelationId))
                {
                    definition.SourceRelationType = string.Empty;
                    definition.SourceRelationId = string.Empty;
                }

                if (definition.Connectivity != 4 && definition.Connectivity != 8)
                {
                    definition.Connectivity = 8;
                }

                if (definition.MinArea < 0)
                {
                    definition.MinArea = 0;
                }

                if (definition.MaxArea < 0)
                {
                    definition.MaxArea = 0;
                }

                if (definition.MaxMergeDistance < 0)
                {
                    definition.MaxMergeDistance = 0;
                }

                if (definition.GroupMinArea < 0)
                {
                    definition.GroupMinArea = 0;
                }

                if (definition.GroupMaxArea < 0)
                {
                    definition.GroupMaxArea = 0;
                }

                definition.ResultBoxLineWidth = Math.Max(1, Math.Min(20, definition.ResultBoxLineWidth));
                definition.ResultNumberFontSize = Math.Max(6, Math.Min(72, definition.ResultNumberFontSize));
            }
        }

        private Dictionary<string, Dictionary<string, string>> ReadSections()
        {
            var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(filePath))
            {
                return sections;
            }

            string currentSection = string.Empty;
            foreach (string rawLine in File.ReadAllLines(filePath))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith(";", StringComparison.Ordinal) || line.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal))
                {
                    currentSection = line.Substring(1, line.Length - 2).Trim();
                    if (!sections.ContainsKey(currentSection))
                    {
                        sections[currentSection] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    }

                    continue;
                }

                int separator = line.IndexOf('=');
                if (separator <= 0)
                {
                    continue;
                }

                if (!sections.ContainsKey(currentSection))
                {
                    sections[currentSection] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }

                string key = line.Substring(0, separator).Trim();
                string value = line.Substring(separator + 1).Trim();
                sections[currentSection][key] = value;
            }

            return sections;
        }

        private static string GetValue(Dictionary<string, Dictionary<string, string>> sections, string section, string key, string defaultValue)
        {
            Dictionary<string, string> values;
            string value;
            return sections.TryGetValue(section, out values) && values.TryGetValue(key, out value)
                ? Unescape(value)
                : defaultValue;
        }

        private static int GetInt(Dictionary<string, Dictionary<string, string>> sections, string section, string key, int defaultValue)
        {
            int value;
            return int.TryParse(GetValue(sections, section, key, string.Empty), NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                ? value
                : defaultValue;
        }

        private static int ReadObjectDetectionFrequencyVerticalStretchPercent(
            Dictionary<string, Dictionary<string, string>> sections,
            string parameterPrefix)
        {
            int percent = GetInt(
                sections,
                SectionObjectDetection,
                parameterPrefix + ".DefectFrequencyVerticalStretchPercent",
                int.MinValue);
            if (percent == int.MinValue)
            {
                int legacyFactor = GetInt(
                    sections,
                    SectionObjectDetection,
                    parameterPrefix + ".DefectFrequencyVerticalStretchFactor",
                    1);
                percent = legacyFactor >= 1 && legacyFactor <= 3
                    ? legacyFactor * 100
                    : 100;
            }

            switch (percent)
            {
                case 25:
                case 50:
                case 75:
                case 100:
                case 200:
                case 300:
                    return percent;
                default:
                    return 100;
            }
        }

        private static List<ObjectDetectionMeasurementRecordSettings> ReadObjectDetectionMeasurementRecords(
            Dictionary<string, Dictionary<string, string>> sections,
            string parameterPrefix)
        {
            var records = new List<ObjectDetectionMeasurementRecordSettings>();
            int count = GetInt(
                sections,
                SectionObjectDetection,
                parameterPrefix + ".MeasurementRecordCount",
                0);
            for (int index = 1; index <= count; index++)
            {
                string prefix = parameterPrefix + ".MeasurementRecord" +
                    index.ToString(CultureInfo.InvariantCulture);
                records.Add(new ObjectDetectionMeasurementRecordSettings
                {
                    Id = GetValue(sections, SectionObjectDetection, prefix + ".Id", string.Empty),
                    Number = GetInt(sections, SectionObjectDetection, prefix + ".Number", 0),
                    Name = GetValue(sections, SectionObjectDetection, prefix + ".Name", "量測線" + index.ToString(CultureInfo.InvariantCulture)),
                    Mode = GetValue(sections, SectionObjectDetection, prefix + ".Mode", "Single"),
                    Direction = GetValue(sections, SectionObjectDetection, prefix + ".Direction", "Horizontal"),
                    LineCount = GetInt(sections, SectionObjectDetection, prefix + ".LineCount", 1),
                    LengthMode = GetValue(sections, SectionObjectDetection, prefix + ".LengthMode", "FirstContinuous"),
                    LineOrder = GetValue(sections, SectionObjectDetection, prefix + ".LineOrder", "LeftToRight"),
                    SecondLineOrder = GetValue(sections, SectionObjectDetection, prefix + ".SecondLineOrder", "LeftToRight"),
                    StartOutsideRoi = GetBool(sections, SectionObjectDetection, prefix + ".StartOutsideRoi", false),
                    EndOutsideRoi = GetBool(sections, SectionObjectDetection, prefix + ".EndOutsideRoi", false),
                    SecondStartOutsideRoi = GetBool(sections, SectionObjectDetection, prefix + ".SecondStartOutsideRoi", false),
                    SecondEndOutsideRoi = GetBool(sections, SectionObjectDetection, prefix + ".SecondEndOutsideRoi", false),
                    SourceMaskDisplayName = GetValue(sections, SectionObjectDetection, prefix + ".SourceMaskDisplayName", "未指定來源 MASK"),
                    SourceMaskMode = GetValue(sections, SectionObjectDetection, prefix + ".SourceMaskMode", "Direct"),
                    SourceMaskPrimaryType = GetValue(sections, SectionObjectDetection, prefix + ".SourceMaskPrimaryType", string.Empty),
                    SourceMaskPrimaryId = GetValue(sections, SectionObjectDetection, prefix + ".SourceMaskPrimaryId", string.Empty),
                    SourceMaskPrimaryNamespace = GetValue(sections, SectionObjectDetection, prefix + ".SourceMaskPrimaryNamespace", string.Empty),
                    SourceMaskOperation = GetValue(sections, SectionObjectDetection, prefix + ".SourceMaskOperation", "None"),
                    SourceMaskSecondaryType = GetValue(sections, SectionObjectDetection, prefix + ".SourceMaskSecondaryType", string.Empty),
                    SourceMaskSecondaryId = GetValue(sections, SectionObjectDetection, prefix + ".SourceMaskSecondaryId", string.Empty),
                    SourceMaskSecondaryNamespace = GetValue(sections, SectionObjectDetection, prefix + ".SourceMaskSecondaryNamespace", string.Empty),
                    StartX = GetDouble(sections, SectionObjectDetection, prefix + ".StartX", 0),
                    StartY = GetDouble(sections, SectionObjectDetection, prefix + ".StartY", 0),
                    EndX = GetDouble(sections, SectionObjectDetection, prefix + ".EndX", 1),
                    EndY = GetDouble(sections, SectionObjectDetection, prefix + ".EndY", 0),
                    SecondStartX = GetDouble(sections, SectionObjectDetection, prefix + ".SecondStartX", 0),
                    SecondStartY = GetDouble(sections, SectionObjectDetection, prefix + ".SecondStartY", 0),
                    SecondEndX = GetDouble(sections, SectionObjectDetection, prefix + ".SecondEndX", 1),
                    SecondEndY = GetDouble(sections, SectionObjectDetection, prefix + ".SecondEndY", 0)
                });
            }

            return records;
        }

        private static List<ObjectDetectionGoodJudgementRuleSettings> ReadObjectDetectionGoodJudgementRules(
            Dictionary<string, Dictionary<string, string>> sections,
            string parameterPrefix)
        {
            var rules = new List<ObjectDetectionGoodJudgementRuleSettings>();
            int count = GetInt(
                sections,
                SectionObjectDetection,
                parameterPrefix + ".GoodJudgementRuleCount",
                0);
            for (int index = 1; index <= count; index++)
            {
                string prefix = parameterPrefix + ".GoodJudgementRule" +
                    index.ToString(CultureInfo.InvariantCulture);
                rules.Add(new ObjectDetectionGoodJudgementRuleSettings
                {
                    Id = GetValue(sections, SectionObjectDetection, prefix + ".Id", string.Empty),
                    Number = GetInt(sections, SectionObjectDetection, prefix + ".Number", 0),
                    Name = GetValue(sections, SectionObjectDetection, prefix + ".Name", "判定條件" + index.ToString(CultureInfo.InvariantCulture)),
                    Enabled = GetBool(sections, SectionObjectDetection, prefix + ".Enabled", true),
                    CalculationExpression = GetValue(sections, SectionObjectDetection, prefix + ".CalculationExpression", string.Empty),
                    SpecificationExpression = GetValue(sections, SectionObjectDetection, prefix + ".SpecificationExpression", string.Empty),
                    AlternativeCalculationExpression = GetValue(sections, SectionObjectDetection, prefix + ".AlternativeCalculationExpression", string.Empty),
                    AlternativeSpecificationExpression = GetValue(sections, SectionObjectDetection, prefix + ".AlternativeSpecificationExpression", string.Empty)
                });
            }

            return rules;
        }

        private static List<ObjectDetectionRoiGroupSettings> ReadObjectDetectionRoiGroups(
            Dictionary<string, Dictionary<string, string>> sections,
            string parameterPrefix)
        {
            var groups = new List<ObjectDetectionRoiGroupSettings>();
            int count = Math.Max(0, Math.Min(1000, GetInt(
                sections,
                SectionObjectDetection,
                parameterPrefix + ".DefectInspectionRoiGroupCount",
                0)));
            for (int index = 1; index <= count; index++)
            {
                string groupPrefix = parameterPrefix + ".DefectInspectionRoiGroup" +
                    index.ToString(CultureInfo.InvariantCulture);
                int memberCount = Math.Max(0, Math.Min(10000, GetInt(
                    sections,
                    SectionObjectDetection,
                    groupPrefix + ".MemberCount",
                    0)));
                var members = new List<int>();
                for (int memberIndex = 1; memberIndex <= memberCount; memberIndex++)
                {
                    int number = GetInt(
                        sections,
                        SectionObjectDetection,
                        groupPrefix + ".Member" + memberIndex.ToString(CultureInfo.InvariantCulture),
                        0);
                    if (number > 0 && !members.Contains(number))
                    {
                        members.Add(number);
                    }
                }

                groups.Add(new ObjectDetectionRoiGroupSettings
                {
                    Id = GetValue(sections, SectionObjectDetection, groupPrefix + ".Id", string.Empty),
                    DisplayName = GetValue(sections, SectionObjectDetection, groupPrefix + ".DisplayName", string.Empty),
                    ObjectDefinitionId = GetValue(sections, SectionObjectDetection, groupPrefix + ".ObjectDefinitionId", string.Empty),
                    RoiObjectNumbers = members,
                    RoiIds = ReadObjectDetectionStringList(
                        sections,
                        groupPrefix + ".RoiCount",
                        groupPrefix + ".Roi")
                });
            }
            return groups;
        }

        private static List<ObjectDetectionInspectionRegionSettings> ReadObjectDetectionInspectionRegions(
            Dictionary<string, Dictionary<string, string>> sections,
            string parameterPrefix)
        {
            var regions = new List<ObjectDetectionInspectionRegionSettings>();
            int count = Math.Max(0, Math.Min(10000, GetInt(
                sections,
                SectionObjectDetection,
                parameterPrefix + ".DefectInspectionRegionCount",
                0)));
            for (int index = 1; index <= count; index++)
            {
                string prefix = parameterPrefix + ".DefectInspectionRegion" +
                    index.ToString(CultureInfo.InvariantCulture);
                regions.Add(new ObjectDetectionInspectionRegionSettings
                {
                    Id = GetValue(sections, SectionObjectDetection, prefix + ".Id", string.Empty),
                    DisplayName = GetValue(sections, SectionObjectDetection, prefix + ".DisplayName", string.Empty),
                    ObjectDefinitionId = GetValue(sections, SectionObjectDetection, prefix + ".ObjectDefinitionId", string.Empty),
                    ObjectNumber = GetInt(sections, SectionObjectDetection, prefix + ".ObjectNumber", 0),
                    ReferenceObjectNumber = GetInt(
                        sections,
                        SectionObjectDetection,
                        prefix + ".ReferenceObjectNumber",
                        GetInt(sections, SectionObjectDetection, prefix + ".ObjectNumber", 0)),
                    SharedAcrossObjects = GetBool(
                        sections,
                        SectionObjectDetection,
                        prefix + ".SharedAcrossObjects",
                        false),
                    Left = GetDouble(sections, SectionObjectDetection, prefix + ".Left", 0),
                    Top = GetDouble(sections, SectionObjectDetection, prefix + ".Top", 0),
                    Right = GetDouble(sections, SectionObjectDetection, prefix + ".Right", 1),
                    Bottom = GetDouble(sections, SectionObjectDetection, prefix + ".Bottom", 1)
                });
            }
            return regions;
        }

        private static List<string> ReadObjectDetectionStringList(
            Dictionary<string, Dictionary<string, string>> sections,
            string countKey,
            string itemPrefix)
        {
            int count = Math.Max(0, Math.Min(10000, GetInt(
                sections,
                SectionObjectDetection,
                countKey,
                0)));
            var items = new List<string>();
            for (int index = 1; index <= count; index++)
            {
                string value = GetValue(
                    sections,
                    SectionObjectDetection,
                    itemPrefix + index.ToString(CultureInfo.InvariantCulture),
                    string.Empty);
                if (!string.IsNullOrWhiteSpace(value) && !items.Contains(value))
                {
                    items.Add(value);
                }
            }
            return items;
        }

        private static void WriteObjectDetectionInspectionRegions(
            TextWriter writer,
            string parameterPrefix,
            List<ObjectDetectionInspectionRegionSettings> regions)
        {
            regions = (regions ?? new List<ObjectDetectionInspectionRegionSettings>())
                .Where(region => region != null)
                .ToList();
            writer.WriteLine(
                "{0}.DefectInspectionRegionCount={1}",
                parameterPrefix,
                regions.Count.ToString(CultureInfo.InvariantCulture));
            for (int index = 0; index < regions.Count; index++)
            {
                ObjectDetectionInspectionRegionSettings region = regions[index];
                string prefix = parameterPrefix + ".DefectInspectionRegion" +
                    (index + 1).ToString(CultureInfo.InvariantCulture);
                writer.WriteLine("{0}.Id={1}", prefix, Escape(region.Id));
                writer.WriteLine("{0}.DisplayName={1}", prefix, Escape(region.DisplayName));
                writer.WriteLine("{0}.ObjectDefinitionId={1}", prefix, Escape(region.ObjectDefinitionId));
                writer.WriteLine("{0}.ObjectNumber={1}", prefix, region.ReferenceObjectNumber.ToString(CultureInfo.InvariantCulture));
                writer.WriteLine("{0}.ReferenceObjectNumber={1}", prefix, region.ReferenceObjectNumber.ToString(CultureInfo.InvariantCulture));
                writer.WriteLine("{0}.SharedAcrossObjects={1}", prefix, region.SharedAcrossObjects ? "1" : "0");
                writer.WriteLine("{0}.Left={1}", prefix, region.Left.ToString("R", CultureInfo.InvariantCulture));
                writer.WriteLine("{0}.Top={1}", prefix, region.Top.ToString("R", CultureInfo.InvariantCulture));
                writer.WriteLine("{0}.Right={1}", prefix, region.Right.ToString("R", CultureInfo.InvariantCulture));
                writer.WriteLine("{0}.Bottom={1}", prefix, region.Bottom.ToString("R", CultureInfo.InvariantCulture));
            }
        }

        private static void MigrateLegacyObjectDetectionInspectionRegions(
            ObjectDetectionParameterSettings parameter)
        {
            if (parameter == null || parameter.DefectInspectionRegions == null ||
                parameter.DefectInspectionRegions.Count > 0 ||
                !parameter.DefectInspectionRegionConfigured ||
                parameter.DefectInspectionRegionReferenceObjectNumber <= 0)
            {
                return;
            }

            var groups = parameter.DefectInspectionRoiGroups ??
                new List<ObjectDetectionRoiGroupSettings>();
            var legacyMembers = groups
                .Where(group => group != null)
                .SelectMany(group => group.RoiObjectNumbers ?? new List<int>())
                .Where(number => number > 0)
                .Distinct()
                .ToList();
            if (legacyMembers.Count == 0)
            {
                legacyMembers.Add(parameter.DefectInspectionRegionReferenceObjectNumber);
            }

            var region = new ObjectDetectionInspectionRegionSettings
            {
                DisplayName = "ROI 1",
                ObjectDefinitionId = parameter.DefectInspectionRegionObjectDefinitionId ?? string.Empty,
                ObjectNumber = parameter.DefectInspectionRegionReferenceObjectNumber,
                ReferenceObjectNumber = parameter.DefectInspectionRegionReferenceObjectNumber,
                SharedAcrossObjects = true,
                Left = ClampUnit(parameter.DefectInspectionRegionLeft),
                Top = ClampUnit(parameter.DefectInspectionRegionTop),
                Right = ClampUnit(parameter.DefectInspectionRegionRight),
                Bottom = ClampUnit(parameter.DefectInspectionRegionBottom)
            };
            parameter.DefectInspectionRegions.Add(region);
            foreach (ObjectDetectionRoiGroupSettings group in groups.Where(item => item != null))
            {
                bool hadLegacyMembers = (group.RoiObjectNumbers ?? new List<int>())
                    .Any(legacyMembers.Contains);
                if (hadLegacyMembers)
                {
                    group.RoiIds = new List<string> { region.Id };
                }
                group.RoiObjectNumbers = new List<int>();
            }
        }

        private static void NormalizeSharedObjectDetectionInspectionRegions(
            ObjectDetectionParameterSettings parameter)
        {
            if (parameter == null)
            {
                return;
            }

            List<ObjectDetectionInspectionRegionSettings> regions = parameter.DefectInspectionRegions ??
                new List<ObjectDetectionInspectionRegionSettings>();
            var legacyRegionsByGeometry = regions
                .Where(region => region != null && !region.SharedAcrossObjects)
                .GroupBy(region => string.Join("|", new[]
                {
                    region.ObjectDefinitionId ?? string.Empty,
                    region.Left.ToString("R", CultureInfo.InvariantCulture),
                    region.Top.ToString("R", CultureInfo.InvariantCulture),
                    region.Right.ToString("R", CultureInfo.InvariantCulture),
                    region.Bottom.ToString("R", CultureInfo.InvariantCulture)
                }), StringComparer.Ordinal);
            foreach (IGrouping<string, ObjectDetectionInspectionRegionSettings> geometryGroup in
                legacyRegionsByGeometry)
            {
                List<ObjectDetectionInspectionRegionSettings> duplicates = geometryGroup.ToList();
                if (duplicates.Count < 2)
                {
                    continue;
                }

                ObjectDetectionInspectionRegionSettings canonical = duplicates[0];
                var duplicateIds = new HashSet<string>(duplicates.Skip(1)
                    .Select(region => region.Id), StringComparer.Ordinal);
                foreach (ObjectDetectionRoiGroupSettings group in
                    parameter.DefectInspectionRoiGroups ?? new List<ObjectDetectionRoiGroupSettings>())
                {
                    if (group == null)
                    {
                        continue;
                    }
                    group.RoiIds = (group.RoiIds ?? new List<string>())
                        .Select(id => duplicateIds.Contains(id) ? canonical.Id : id)
                        .Distinct(StringComparer.Ordinal)
                        .ToList();
                }
                foreach (ObjectDetectionInspectionRegionSettings duplicate in duplicates.Skip(1))
                {
                    regions.Remove(duplicate);
                }
            }

            var uniqueNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < regions.Count; index++)
            {
                ObjectDetectionInspectionRegionSettings region = regions[index];
                if (region == null)
                {
                    continue;
                }
                string baseName = string.IsNullOrWhiteSpace(region.DisplayName)
                    ? "ROI " + (index + 1).ToString(CultureInfo.InvariantCulture)
                    : region.DisplayName.Trim();
                string name = baseName;
                int suffix = 2;
                while (!uniqueNames.Add(name))
                {
                    name = baseName + " (" + suffix.ToString(CultureInfo.InvariantCulture) + ")";
                    suffix++;
                }
                region.DisplayName = name;
                region.ReferenceObjectNumber = Math.Max(0,
                    region.ReferenceObjectNumber > 0
                        ? region.ReferenceObjectNumber
                        : region.ObjectNumber);
                region.ObjectNumber = region.ReferenceObjectNumber;
                region.SharedAcrossObjects = true;
            }
            parameter.DefectInspectionRegions = regions;
        }

        private static double ClampUnit(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return 0;
            }
            return Math.Max(0, Math.Min(1, value));
        }

        private static void WriteObjectDetectionRoiGroups(
            TextWriter writer,
            string parameterPrefix,
            List<ObjectDetectionRoiGroupSettings> groups)
        {
            groups = groups ?? new List<ObjectDetectionRoiGroupSettings>();
            writer.WriteLine(
                "{0}.DefectInspectionRoiGroupCount={1}",
                parameterPrefix,
                groups.Count.ToString(CultureInfo.InvariantCulture));
            for (int index = 0; index < groups.Count; index++)
            {
                ObjectDetectionRoiGroupSettings group = groups[index];
                if (group == null)
                {
                    continue;
                }
                string groupPrefix = parameterPrefix + ".DefectInspectionRoiGroup" +
                    (index + 1).ToString(CultureInfo.InvariantCulture);
                List<int> members = (group.RoiObjectNumbers ?? new List<int>())
                    .Where(number => number > 0)
                    .Distinct()
                    .ToList();
                List<string> roiIds = (group.RoiIds ?? new List<string>())
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .Distinct(StringComparer.Ordinal)
                    .ToList();
                writer.WriteLine("{0}.Id={1}", groupPrefix, Escape(group.Id));
                writer.WriteLine("{0}.DisplayName={1}", groupPrefix, Escape(group.DisplayName));
                writer.WriteLine("{0}.ObjectDefinitionId={1}", groupPrefix, Escape(group.ObjectDefinitionId));
                writer.WriteLine("{0}.MemberCount={1}", groupPrefix, members.Count.ToString(CultureInfo.InvariantCulture));
                for (int memberIndex = 0; memberIndex < members.Count; memberIndex++)
                {
                    writer.WriteLine(
                        "{0}.Member{1}={2}",
                        groupPrefix,
                        (memberIndex + 1).ToString(CultureInfo.InvariantCulture),
                        members[memberIndex].ToString(CultureInfo.InvariantCulture));
                }
                writer.WriteLine("{0}.RoiCount={1}", groupPrefix, roiIds.Count.ToString(CultureInfo.InvariantCulture));
                for (int roiIndex = 0; roiIndex < roiIds.Count; roiIndex++)
                {
                    writer.WriteLine(
                        "{0}.Roi{1}={2}",
                        groupPrefix,
                        (roiIndex + 1).ToString(CultureInfo.InvariantCulture),
                        Escape(roiIds[roiIndex]));
                }
            }
        }

        private static ObjectDetectionFrequencySettings ReadObjectDetectionFrequencySettings(
            Dictionary<string, Dictionary<string, string>> sections,
            string prefix)
        {
            var defaults = new ObjectDetectionFrequencySettings();
            return new ObjectDetectionFrequencySettings
            {
                Enabled = GetBool(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyEnabled", defaults.Enabled),
                RoiGroupId = GetValue(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyRoiGroupId", defaults.RoiGroupId),
                ScanHeight = Math.Max(8, Math.Min(1000, GetInt(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyScanHeight", defaults.ScanHeight))),
                VerticalStretchPercent = ReadObjectDetectionFrequencyVerticalStretchPercent(
                    sections, prefix),
                Sensitivity = GetClampedFiniteDouble(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencySensitivity", defaults.Sensitivity, 1.0, 10.0),
                ContrastEnabled = GetBool(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyContrastEnabled", defaults.ContrastEnabled),
                ContrastGain = GetClampedFiniteDouble(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyContrastGain", defaults.ContrastGain, 0.1, 5.0),
                PreprocessMethod = GetValue(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyPreprocessMethod", defaults.PreprocessMethod),
                GaussianKernelWidth = NormalizeOddKernelSize(GetInt(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyGaussianKernelWidth", defaults.GaussianKernelWidth), 1),
                GaussianKernelHeight = NormalizeOddKernelSize(GetInt(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyGaussianKernelHeight", defaults.GaussianKernelHeight), 1),
                GaussianSigmaX = GetClampedFiniteDouble(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyGaussianSigmaX", defaults.GaussianSigmaX, 0, 100),
                GaussianSigmaY = GetClampedFiniteDouble(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyGaussianSigmaY", defaults.GaussianSigmaY, 0, 100),
                MedianKernelSize = NormalizeOddKernelSize(GetInt(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyMedianKernelSize", defaults.MedianKernelSize), 3),
                NeighborComparisonEnabled = GetBool(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyNeighborComparisonEnabled", defaults.NeighborComparisonEnabled),
                NeighborReferenceRadius = Math.Max(2, Math.Min(20, GetInt(sections,
                    SectionObjectDetection, prefix + ".DefectFrequencyNeighborReferenceRadius",
                    defaults.NeighborReferenceRadius))),
                NeighborSensitivity = GetClampedFiniteDouble(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyNeighborSensitivity", defaults.NeighborSensitivity, 1.0, 10.0),
                EnhancementMethod = GetValue(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyEnhancementMethod", defaults.EnhancementMethod),
                LocalBackgroundKernelSize = NormalizeOddKernelSize(GetInt(sections,
                    SectionObjectDetection, prefix + ".DefectFrequencyLocalBackgroundKernelSize",
                    defaults.LocalBackgroundKernelSize), 3),
                LocalBackgroundGain = GetClampedFiniteDouble(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyLocalBackgroundGain", defaults.LocalBackgroundGain, 0.1, 10.0),
                ClaheClipLimit = GetClampedFiniteDouble(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyClaheClipLimit", defaults.ClaheClipLimit, 0.1, 40.0),
                ClaheTileGridSize = Math.Max(2, Math.Min(32, GetInt(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyClaheTileGridSize", defaults.ClaheTileGridSize))),
                ShowHeatmap = GetBool(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyShowHeatmap", defaults.ShowHeatmap),
                ShowAnomalyBoxes = GetBool(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyShowAnomalyBoxes", defaults.ShowAnomalyBoxes),
                ShowNeighborHeatmap = GetBool(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyShowNeighborHeatmap", defaults.ShowNeighborHeatmap),
                ShowNeighborAnomalyBoxes = GetBool(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyShowNeighborAnomalyBoxes", defaults.ShowNeighborAnomalyBoxes),
                ShowHealthyReferenceCells = GetBool(sections, SectionObjectDetection,
                    prefix + ".DefectFrequencyShowHealthyReferenceCells", defaults.ShowHealthyReferenceCells)
            };
        }

        private static void WriteObjectDetectionFrequencySettings(
            TextWriter writer,
            string prefix,
            ObjectDetectionFrequencySettings settings)
        {
            settings = settings ?? new ObjectDetectionFrequencySettings();
            writer.WriteLine("{0}.DefectFrequencyEnabled={1}", prefix, settings.Enabled ? "1" : "0");
            writer.WriteLine("{0}.DefectFrequencyRoiGroupId={1}", prefix, Escape(settings.RoiGroupId));
            writer.WriteLine("{0}.DefectFrequencyScanHeight={1}", prefix, settings.ScanHeight.ToString(CultureInfo.InvariantCulture));
            writer.WriteLine("{0}.DefectFrequencyVerticalStretchPercent={1}", prefix, settings.VerticalStretchPercent.ToString(CultureInfo.InvariantCulture));
            writer.WriteLine("{0}.DefectFrequencySensitivity={1}", prefix, settings.Sensitivity.ToString("R", CultureInfo.InvariantCulture));
            writer.WriteLine("{0}.DefectFrequencyContrastEnabled={1}", prefix, settings.ContrastEnabled ? "1" : "0");
            writer.WriteLine("{0}.DefectFrequencyContrastGain={1}", prefix, settings.ContrastGain.ToString("R", CultureInfo.InvariantCulture));
            writer.WriteLine("{0}.DefectFrequencyPreprocessMethod={1}", prefix, Escape(settings.PreprocessMethod));
            writer.WriteLine("{0}.DefectFrequencyGaussianKernelWidth={1}", prefix, settings.GaussianKernelWidth.ToString(CultureInfo.InvariantCulture));
            writer.WriteLine("{0}.DefectFrequencyGaussianKernelHeight={1}", prefix, settings.GaussianKernelHeight.ToString(CultureInfo.InvariantCulture));
            writer.WriteLine("{0}.DefectFrequencyGaussianSigmaX={1}", prefix, settings.GaussianSigmaX.ToString("R", CultureInfo.InvariantCulture));
            writer.WriteLine("{0}.DefectFrequencyGaussianSigmaY={1}", prefix, settings.GaussianSigmaY.ToString("R", CultureInfo.InvariantCulture));
            writer.WriteLine("{0}.DefectFrequencyMedianKernelSize={1}", prefix, settings.MedianKernelSize.ToString(CultureInfo.InvariantCulture));
            writer.WriteLine("{0}.DefectFrequencyNeighborComparisonEnabled={1}", prefix, settings.NeighborComparisonEnabled ? "1" : "0");
            writer.WriteLine("{0}.DefectFrequencyNeighborReferenceRadius={1}", prefix, settings.NeighborReferenceRadius.ToString(CultureInfo.InvariantCulture));
            writer.WriteLine("{0}.DefectFrequencyNeighborSensitivity={1}", prefix, settings.NeighborSensitivity.ToString("R", CultureInfo.InvariantCulture));
            writer.WriteLine("{0}.DefectFrequencyEnhancementMethod={1}", prefix, Escape(settings.EnhancementMethod));
            writer.WriteLine("{0}.DefectFrequencyLocalBackgroundKernelSize={1}", prefix, settings.LocalBackgroundKernelSize.ToString(CultureInfo.InvariantCulture));
            writer.WriteLine("{0}.DefectFrequencyLocalBackgroundGain={1}", prefix, settings.LocalBackgroundGain.ToString("R", CultureInfo.InvariantCulture));
            writer.WriteLine("{0}.DefectFrequencyClaheClipLimit={1}", prefix, settings.ClaheClipLimit.ToString("R", CultureInfo.InvariantCulture));
            writer.WriteLine("{0}.DefectFrequencyClaheTileGridSize={1}", prefix, settings.ClaheTileGridSize.ToString(CultureInfo.InvariantCulture));
            writer.WriteLine("{0}.DefectFrequencyShowHeatmap={1}", prefix, settings.ShowHeatmap ? "1" : "0");
            writer.WriteLine("{0}.DefectFrequencyShowAnomalyBoxes={1}", prefix, settings.ShowAnomalyBoxes ? "1" : "0");
            writer.WriteLine("{0}.DefectFrequencyShowNeighborHeatmap={1}", prefix, settings.ShowNeighborHeatmap ? "1" : "0");
            writer.WriteLine("{0}.DefectFrequencyShowNeighborAnomalyBoxes={1}", prefix, settings.ShowNeighborAnomalyBoxes ? "1" : "0");
            writer.WriteLine("{0}.DefectFrequencyShowHealthyReferenceCells={1}", prefix, settings.ShowHealthyReferenceCells ? "1" : "0");
        }

        private static List<ObjectDetectionDefectCoreSettings> ReadObjectDetectionDefectCores(
            Dictionary<string, Dictionary<string, string>> sections,
            string parameterPrefix)
        {
            string[] keys =
            {
                "FlatField", "Contrast1", "Contrast2", "Contrast3",
                "Contrast4", "Contrast5", "Contrast6"
            };
            double[] defaultGains = { 1.0, 1.25, 1.5, 2.0, 1.0, 1.0, 1.0 };
            var cores = new List<ObjectDetectionDefectCoreSettings>(keys.Length);
            for (int index = 0; index < keys.Length; index++)
            {
                var defaults = new ObjectDetectionDefectCoreSettings
                {
                    CoreKey = keys[index],
                    ContrastGain = defaultGains[index],
                    Enabled = index < 4
                };
                string prefix = parameterPrefix + ".DefectCore" +
                    (index + 1).ToString(CultureInfo.InvariantCulture);
                defaults.Id = GetValue(sections, SectionObjectDetection, prefix + ".Id", defaults.Id);
                defaults.CoreKey = GetValue(sections, SectionObjectDetection, prefix + ".CoreKey", defaults.CoreKey);
                defaults.InspectionPurpose = GetValue(
                    sections,
                    SectionObjectDetection,
                    prefix + ".InspectionPurpose",
                    defaults.InspectionPurpose);
                defaults.RoiGroupId = GetValue(
                    sections,
                    SectionObjectDetection,
                    prefix + ".RoiGroupId",
                    defaults.RoiGroupId);
                defaults.ContrastAdjustmentEnabled = GetBool(
                    sections,
                    SectionObjectDetection,
                    prefix + ".ContrastAdjustmentEnabled",
                    defaults.ContrastAdjustmentEnabled);
                defaults.ContrastGain = Math.Max(0.1, Math.Min(5.0, GetPositiveDouble(
                    sections,
                    SectionObjectDetection,
                    prefix + ".ContrastGain",
                    defaults.ContrastGain)));
                defaults.PreprocessMethod = GetValue(
                    sections,
                    SectionObjectDetection,
                    prefix + ".PreprocessMethod",
                    defaults.PreprocessMethod);
                defaults.DefectEnhancementMethod = GetValue(
                    sections,
                    SectionObjectDetection,
                    prefix + ".DefectEnhancementMethod",
                    defaults.DefectEnhancementMethod);
                defaults.LocalBackgroundKernelSize = NormalizeOddKernelSize(GetInt(
                    sections,
                    SectionObjectDetection,
                    prefix + ".LocalBackgroundKernelSize",
                    defaults.LocalBackgroundKernelSize), 3);
                defaults.LocalBackgroundGain = GetClampedFiniteDouble(
                    sections,
                    SectionObjectDetection,
                    prefix + ".LocalBackgroundGain",
                    defaults.LocalBackgroundGain,
                    0.1,
                    10.0);
                defaults.ClaheClipLimit = GetClampedFiniteDouble(
                    sections,
                    SectionObjectDetection,
                    prefix + ".ClaheClipLimit",
                    defaults.ClaheClipLimit,
                    0.1,
                    40.0);
                defaults.ClaheTileGridSize = Math.Max(2, Math.Min(32, GetInt(
                    sections,
                    SectionObjectDetection,
                    prefix + ".ClaheTileGridSize",
                    defaults.ClaheTileGridSize)));
                defaults.GaussianKernelWidth = NormalizeOddKernelSize(GetInt(
                    sections,
                    SectionObjectDetection,
                    prefix + ".GaussianKernelWidth",
                    defaults.GaussianKernelWidth), 1);
                defaults.GaussianKernelHeight = NormalizeOddKernelSize(GetInt(
                    sections,
                    SectionObjectDetection,
                    prefix + ".GaussianKernelHeight",
                    defaults.GaussianKernelHeight), 1);
                defaults.GaussianSigmaX = GetClampedFiniteDouble(
                    sections,
                    SectionObjectDetection,
                    prefix + ".GaussianSigmaX",
                    defaults.GaussianSigmaX,
                    0,
                    100);
                defaults.GaussianSigmaY = GetClampedFiniteDouble(
                    sections,
                    SectionObjectDetection,
                    prefix + ".GaussianSigmaY",
                    defaults.GaussianSigmaY,
                    0,
                    100);
                defaults.MedianKernelSize = NormalizeOddKernelSize(GetInt(
                    sections,
                    SectionObjectDetection,
                    prefix + ".MedianKernelSize",
                    defaults.MedianKernelSize), 3);
                defaults.DarkThresholdEnabled = GetBool(
                    sections,
                    SectionObjectDetection,
                    prefix + ".DarkThresholdEnabled",
                    defaults.DarkThresholdEnabled);
                defaults.DarkThreshold = Math.Max(0, Math.Min(255, GetInt(
                    sections,
                    SectionObjectDetection,
                    prefix + ".DarkThreshold",
                    defaults.DarkThreshold)));
                defaults.BrightThresholdEnabled = GetBool(
                    sections,
                    SectionObjectDetection,
                    prefix + ".BrightThresholdEnabled",
                    defaults.BrightThresholdEnabled);
                defaults.BrightThreshold = Math.Max(0, Math.Min(255, GetInt(
                    sections,
                    SectionObjectDetection,
                    prefix + ".BrightThreshold",
                    defaults.BrightThreshold)));
                defaults.ErodeKernelSize = NormalizeOddKernelSize(GetInt(
                    sections,
                    SectionObjectDetection,
                    prefix + ".ErodeKernelSize",
                    defaults.ErodeKernelSize), 1);
                defaults.ErodeIterations = Math.Max(0, GetInt(
                    sections,
                    SectionObjectDetection,
                    prefix + ".ErodeIterations",
                    defaults.ErodeIterations));
                defaults.ErodeEnabled = GetBool(
                    sections,
                    SectionObjectDetection,
                    prefix + ".ErodeEnabled",
                    defaults.ErodeIterations > 0);
                defaults.DilateKernelSize = NormalizeOddKernelSize(GetInt(
                    sections,
                    SectionObjectDetection,
                    prefix + ".DilateKernelSize",
                    defaults.DilateKernelSize), 1);
                defaults.DilateIterations = Math.Max(0, GetInt(
                    sections,
                    SectionObjectDetection,
                    prefix + ".DilateIterations",
                    defaults.DilateIterations));
                defaults.DilateEnabled = GetBool(
                    sections,
                    SectionObjectDetection,
                    prefix + ".DilateEnabled",
                    defaults.DilateIterations > 0);
                defaults.MinimumArea = GetClampedFiniteDouble(
                    sections,
                    SectionObjectDetection,
                    prefix + ".MinimumArea",
                    defaults.MinimumArea,
                    0,
                    1000000000);
                defaults.MinimumWidthMillimeters = GetClampedFiniteDouble(
                    sections,
                    SectionObjectDetection,
                    prefix + ".MinimumWidthMillimeters",
                    defaults.MinimumWidthMillimeters,
                    0,
                    1000000);
                defaults.MaximumWidthMillimeters = GetClampedFiniteDouble(
                    sections,
                    SectionObjectDetection,
                    prefix + ".MaximumWidthMillimeters",
                    defaults.MaximumWidthMillimeters,
                    0,
                    1000000);
                defaults.MinimumHeightMillimeters = GetClampedFiniteDouble(
                    sections,
                    SectionObjectDetection,
                    prefix + ".MinimumHeightMillimeters",
                    defaults.MinimumHeightMillimeters,
                    0,
                    1000000);
                defaults.MaximumHeightMillimeters = GetClampedFiniteDouble(
                    sections,
                    SectionObjectDetection,
                    prefix + ".MaximumHeightMillimeters",
                    defaults.MaximumHeightMillimeters,
                    0,
                    1000000);
                defaults.ShowMask = GetBool(
                    sections,
                    SectionObjectDetection,
                    prefix + ".ShowMask",
                    defaults.ShowMask);
                bool showLegacyDefectBoxes = GetBool(
                    sections,
                    SectionObjectDetection,
                    prefix + ".ShowRedBoxes",
                    defaults.ShowRedBoxes);
                defaults.ShowRedBoxes = showLegacyDefectBoxes;
                defaults.ShowOrangeBoxes = GetBool(
                    sections,
                    SectionObjectDetection,
                    prefix + ".ShowOrangeBoxes",
                    showLegacyDefectBoxes);
                defaults.Enabled = GetBool(
                    sections,
                    SectionObjectDetection,
                    prefix + ".Enabled",
                    defaults.Enabled);
                cores.Add(defaults);
            }

            return cores;
        }

        private static int NormalizeOddKernelSize(int value, int minimum)
        {
            value = Math.Min(99, Math.Max(minimum, value));
            if (value % 2 != 0)
            {
                return value;
            }

            return value < 99 ? value + 1 : value - 1;
        }

        private static double GetClampedFiniteDouble(
            Dictionary<string, Dictionary<string, string>> sections,
            string section,
            string key,
            double defaultValue,
            double minimum,
            double maximum)
        {
            double value = GetDouble(sections, section, key, defaultValue);
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return defaultValue;
            }

            return Math.Max(minimum, Math.Min(maximum, value));
        }

        private static double GetDouble(Dictionary<string, Dictionary<string, string>> sections, string section, string key, double defaultValue)
        {
            double value;
            return double.TryParse(GetValue(sections, section, key, string.Empty), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                ? value
                : defaultValue;
        }

        private static double GetPositiveDouble(
            Dictionary<string, Dictionary<string, string>> sections,
            string section,
            string key,
            double defaultValue)
        {
            double value = GetDouble(sections, section, key, defaultValue);
            return value > 0.0 && !double.IsInfinity(value) ? value : defaultValue;
        }

        private static bool GetBool(Dictionary<string, Dictionary<string, string>> sections, string section, string key, bool defaultValue)
        {
            string text = GetValue(sections, section, key, string.Empty);
            if (string.Equals(text, "1", StringComparison.Ordinal))
            {
                return true;
            }
            if (string.Equals(text, "0", StringComparison.Ordinal))
            {
                return false;
            }

            bool value;
            return bool.TryParse(text, out value)
                ? value
                : defaultValue;
        }

        private static string Escape(string value)
        {
            return (value ?? string.Empty).Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n");
        }

        private static string Unescape(string value)
        {
            string text = value ?? string.Empty;
            var decoded = new StringBuilder(text.Length);
            for (int index = 0; index < text.Length; index++)
            {
                char current = text[index];
                if (current == '\\' && index + 1 < text.Length)
                {
                    char escaped = text[index + 1];
                    if (escaped == '\\')
                    {
                        decoded.Append('\\');
                        index++;
                        continue;
                    }
                    if (escaped == 'n')
                    {
                        decoded.Append('\n');
                        index++;
                        continue;
                    }
                    if (escaped == 'r')
                    {
                        decoded.Append('\r');
                        index++;
                        continue;
                    }
                }

                decoded.Append(current);
            }

            return decoded.ToString();
        }
    }
}
