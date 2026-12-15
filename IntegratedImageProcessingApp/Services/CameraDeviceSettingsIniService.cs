using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace IntegratedImageProcessingApp.Services
{
    public sealed class CameraDeviceSettings
    {
        public CameraDeviceSettings()
        {
            MillimeterConversionEnabled = false;
            ProgramName = string.Empty;
            SoftwareId = 1;
            ListenIpAddress = "0.0.0.0";
            ListenPort = 5000;
            AllowConnections = false;
            MaxProcessingWorkers = 0;
            VisionAutoSdkDirectory = string.Empty;
            RequireAuthenticatedCommands = false;
            RemoteCommandSecret = string.Empty;
            RecordResultReviewRuns = false;
            KeepResultReviewImages = true;
            LimitImageYHeightEnabled = false;
            RequiredImageYHeight = 0;
            LastSelectedRole = "Operator";
        }

        public double XMillimetersPerPixel { get; set; }

        public double YMillimetersPerPixel { get; set; }

        internal string InvalidXScaleText { get; set; }
        internal string InvalidYScaleText { get; set; }

        internal static bool IsValidScale(double value)
        {
            return value > 0 && !double.IsInfinity(value);
        }

        public bool MillimeterConversionEnabled { get; set; }

        public string ProgramName { get; set; }

        public int SoftwareId { get; set; }

        public string ListenIpAddress { get; set; }

        public int ListenPort { get; set; }

        public bool AllowConnections { get; set; }

        public int MaxProcessingWorkers { get; set; }

        public string VisionAutoSdkDirectory { get; set; }

        public bool RequireAuthenticatedCommands { get; set; }

        public string RemoteCommandSecret { get; set; }

        public bool RecordResultReviewRuns { get; set; }

        public bool KeepResultReviewImages { get; set; }

        public bool LimitImageYHeightEnabled { get; set; }

        public int RequiredImageYHeight { get; set; }

        public string LastSelectedRole { get; set; }
    }

    public sealed class CameraDeviceSettingsIniService
    {
        private readonly string filePath;

        public CameraDeviceSettingsIniService(string filePath)
        {
            this.filePath = filePath;
        }

        public CameraDeviceSettings Load()
        {
            var settings = new CameraDeviceSettings();
            if (!File.Exists(filePath))
            {
                return settings;
            }

            bool inCameraSection = false;
            bool inApplicationSection = false;
            bool inNetworkSection = false;
            bool inProcessingSection = false;
            bool inHistorySection = false;
            bool inImageSpecificationSection = false;
            bool inAccessControlSection = false;
            foreach (string rawLine in File.ReadAllLines(filePath))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith(";", StringComparison.Ordinal) ||
                    line.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                if (line.StartsWith("[", StringComparison.Ordinal) &&
                    line.EndsWith("]", StringComparison.Ordinal))
                {
                    string sectionName = line.Substring(1, line.Length - 2).Trim();
                    inCameraSection = string.Equals(
                        sectionName, "Camera", StringComparison.OrdinalIgnoreCase);
                    inApplicationSection = string.Equals(
                        sectionName, "Application", StringComparison.OrdinalIgnoreCase);
                    inNetworkSection = string.Equals(
                        sectionName, "Network", StringComparison.OrdinalIgnoreCase);
                    inProcessingSection = string.Equals(
                        sectionName, "Processing", StringComparison.OrdinalIgnoreCase);
                    inHistorySection = string.Equals(
                        sectionName, "History", StringComparison.OrdinalIgnoreCase);
                    inImageSpecificationSection = string.Equals(
                        sectionName, "ImageSpecification", StringComparison.OrdinalIgnoreCase);
                    inAccessControlSection = string.Equals(
                        sectionName, "AccessControl", StringComparison.OrdinalIgnoreCase);
                    continue;
                }

                int separator = line.IndexOf('=');
                if (separator <= 0)
                {
                    continue;
                }

                string key = line.Substring(0, separator).Trim();
                string value = line.Substring(separator + 1).Trim();
                if (inApplicationSection && string.Equals(
                    key, "ProgramName", StringComparison.OrdinalIgnoreCase))
                {
                    settings.ProgramName = value;
                }
                else if (inApplicationSection && string.Equals(
                    key, "SoftwareId", StringComparison.OrdinalIgnoreCase))
                {
                    settings.SoftwareId = ParseSoftwareId(value, settings.SoftwareId);
                }
                else if (inCameraSection && string.Equals(
                    key, "XMillimetersPerPixel", StringComparison.OrdinalIgnoreCase))
                {
                    settings.XMillimetersPerPixel = ParsePositiveScale(value);
                    settings.InvalidXScaleText = settings.XMillimetersPerPixel == 0 ? value : null;
                }
                else if (inCameraSection && string.Equals(
                    key, "YMillimetersPerPixel", StringComparison.OrdinalIgnoreCase))
                {
                    settings.YMillimetersPerPixel = ParsePositiveScale(value);
                    settings.InvalidYScaleText = settings.YMillimetersPerPixel == 0 ? value : null;
                }
                else if (inCameraSection && string.Equals(
                    key, "MillimeterConversionEnabled", StringComparison.OrdinalIgnoreCase))
                {
                    settings.MillimeterConversionEnabled = ParseBoolean(value, false);
                }
                else if (inNetworkSection && string.Equals(
                    key, "ListenIpAddress", StringComparison.OrdinalIgnoreCase))
                {
                    settings.ListenIpAddress = value;
                }
                else if (inNetworkSection && string.Equals(
                    key, "ListenPort", StringComparison.OrdinalIgnoreCase))
                {
                    settings.ListenPort = ParseIntegerInRange(value, 5000, 1024, 65535);
                }
                else if (inNetworkSection && string.Equals(
                    key, "AllowConnections", StringComparison.OrdinalIgnoreCase))
                {
                    settings.AllowConnections = ParseBoolean(value, false);
                }
                else if (inNetworkSection && string.Equals(
                    key, "RequireAuthenticatedCommands", StringComparison.OrdinalIgnoreCase))
                {
                    settings.RequireAuthenticatedCommands = ParseBoolean(value, false);
                }
                else if (inNetworkSection && string.Equals(
                    key, "RemoteCommandSecret", StringComparison.OrdinalIgnoreCase))
                {
                    settings.RemoteCommandSecret = value;
                }
                else if ((inNetworkSection || inProcessingSection) && string.Equals(
                    key, "MaxProcessingWorkers", StringComparison.OrdinalIgnoreCase))
                {
                    settings.MaxProcessingWorkers = ParseIntegerInRange(value, 0, 0, 32);
                }
                else if (inProcessingSection && string.Equals(key, "VisionAutoSdkDirectory", StringComparison.OrdinalIgnoreCase))
                {
                    settings.VisionAutoSdkDirectory = value;
                }
                else if (inHistorySection && string.Equals(
                    key, "RecordResultReviewRuns", StringComparison.OrdinalIgnoreCase))
                {
                    settings.RecordResultReviewRuns = ParseBoolean(value, false);
                }
                else if (inHistorySection && string.Equals(
                    key, "KeepResultReviewImages", StringComparison.OrdinalIgnoreCase))
                {
                    settings.KeepResultReviewImages = ParseBoolean(value, true);
                }
                else if (inImageSpecificationSection && string.Equals(
                    key, "LimitImageYHeightEnabled", StringComparison.OrdinalIgnoreCase))
                {
                    settings.LimitImageYHeightEnabled = ParseBoolean(value, false);
                }
                else if (inImageSpecificationSection && string.Equals(
                    key, "RequiredImageYHeight", StringComparison.OrdinalIgnoreCase))
                {
                    settings.RequiredImageYHeight = ParseIntegerInRange(value, 0, 0, int.MaxValue);
                }
                else if (inAccessControlSection && string.Equals(
                    key, "LastSelectedRole", StringComparison.OrdinalIgnoreCase))
                {
                    settings.LastSelectedRole = NormalizeRole(value);
                }
            }

            return settings;
        }

        public void Save(CameraDeviceSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            string directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var content = new StringBuilder();
            content.AppendLine("[Application]");
            content.Append("ProgramName=").AppendLine((settings.ProgramName ?? string.Empty).Trim());
            content.Append("SoftwareId=").AppendLine(ClampSoftwareId(settings.SoftwareId).ToString(CultureInfo.InvariantCulture));
            content.AppendLine("[Camera]");
            AppendScale(content, "XMillimetersPerPixel", settings.XMillimetersPerPixel, settings.InvalidXScaleText);
            AppendScale(content, "YMillimetersPerPixel", settings.YMillimetersPerPixel, settings.InvalidYScaleText);
            content.Append("MillimeterConversionEnabled=")
                .AppendLine(settings.MillimeterConversionEnabled ? "true" : "false");
            content.AppendLine("[Network]");
            content.Append("ListenIpAddress=").AppendLine(string.IsNullOrWhiteSpace(settings.ListenIpAddress)
                ? "0.0.0.0"
                : settings.ListenIpAddress.Trim());
            content.Append("ListenPort=").AppendLine(Math.Max(1024, Math.Min(65535, settings.ListenPort)).ToString(CultureInfo.InvariantCulture));
            content.Append("AllowConnections=").AppendLine(settings.AllowConnections ? "true" : "false");
            content.Append("RequireAuthenticatedCommands=")
                .AppendLine(settings.RequireAuthenticatedCommands ? "true" : "false");
            content.Append("RemoteCommandSecret=").AppendLine(settings.RemoteCommandSecret ?? string.Empty);
            content.AppendLine("[Processing]");
            content.Append("VisionAutoSdkDirectory=").AppendLine(settings.VisionAutoSdkDirectory ?? string.Empty);
            content.Append("MaxProcessingWorkers=").AppendLine(
                Math.Max(0, Math.Min(32, settings.MaxProcessingWorkers)).ToString(CultureInfo.InvariantCulture));
            content.AppendLine("[History]");
            content.Append("RecordResultReviewRuns=")
                .AppendLine(settings.RecordResultReviewRuns ? "true" : "false");
            content.Append("KeepResultReviewImages=")
                .AppendLine(settings.KeepResultReviewImages ? "true" : "false");
            content.AppendLine("[ImageSpecification]");
            content.Append("LimitImageYHeightEnabled=")
                .AppendLine(settings.LimitImageYHeightEnabled ? "true" : "false");
            content.Append("RequiredImageYHeight=")
                .AppendLine(Math.Max(0, settings.RequiredImageYHeight).ToString(CultureInfo.InvariantCulture));
            content.AppendLine("[AccessControl]");
            content.Append("LastSelectedRole=")
                .AppendLine(NormalizeRole(settings.LastSelectedRole));
            string temporaryPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    writer.Write(content.ToString());
                    writer.Flush();
                    stream.Flush(true);
                }

                if (File.Exists(filePath))
                {
                    File.Replace(temporaryPath, filePath, null);
                }
                else
                {
                    File.Move(temporaryPath, filePath);
                }
            }
            finally
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
        }

        private static void AppendScale(StringBuilder content, string key, double value, string invalidText)
        {
            string text = CameraDeviceSettings.IsValidScale(value)
                ? value.ToString("R", CultureInfo.InvariantCulture) : invalidText;
            if (text != null) content.Append(key).Append('=').AppendLine(text);
        }

        private static double ParsePositiveScale(string value)
        {
            double parsed;
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) &&
                CameraDeviceSettings.IsValidScale(parsed)
                ? parsed
                : 0;
        }

        private static int ParseSoftwareId(string value, int fallback)
        {
            int parsed;
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) &&
                parsed >= 1 && parsed <= 10
                ? parsed
                : fallback;
        }

        private static int ClampSoftwareId(int value)
        {
            return Math.Max(1, Math.Min(10, value));
        }

        private static int ParseIntegerInRange(string value, int fallback, int minimum, int maximum)
        {
            int parsed;
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) &&
                parsed >= minimum && parsed <= maximum
                ? parsed
                : fallback;
        }

        private static bool ParseBoolean(string value, bool fallback)
        {
            bool parsed;
            if (bool.TryParse(value, out parsed))
            {
                return parsed;
            }

            if (string.Equals(value, "1", StringComparison.Ordinal))
            {
                return true;
            }

            if (string.Equals(value, "0", StringComparison.Ordinal))
            {
                return false;
            }

            return fallback;
        }

        private static string NormalizeRole(string value)
        {
            if (string.Equals(value, "Engineer", StringComparison.OrdinalIgnoreCase)) return "Engineer";
            if (string.Equals(value, "Manager", StringComparison.OrdinalIgnoreCase)) return "Manager";
            if (string.Equals(value, "Monitoring", StringComparison.OrdinalIgnoreCase)) return "Monitoring";
            return "Operator";
        }
    }
}
