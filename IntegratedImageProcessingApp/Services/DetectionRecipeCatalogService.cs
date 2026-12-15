using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using IntegratedImageProcessingApp.Services;

namespace IntegratedImageProcessingApp.Services
{
    [DataContract]
    public sealed class DetectionRecipeCatalogEntry
    {
        [DataMember(Name = "id", Order = 1)]
        public string Id { get; set; }

        [DataMember(Name = "name", Order = 2)]
        public string DisplayName { get; set; }

        [DataMember(Name = "description", Order = 3)]
        public string Description { get; set; }

        [DataMember(Name = "addedUtc", Order = 4)]
        public string AddedUtc { get; set; }

        [DataMember(Name = "updatedUtc", Order = 5)]
        public string UpdatedUtc { get; set; }
    }

    [DataContract]
    internal sealed class DetectionRecipeCatalogDocument
    {
        [DataMember(Name = "version", Order = 1)]
        public int Version { get; set; }

        [DataMember(Name = "parameterList", Order = 2)]
        public List<DetectionRecipeCatalogEntry> ParameterList { get; set; }
    }

    public sealed class DetectionRecipeCatalogService
    {
        private const int CatalogVersion = 1;
        private readonly string recipeDirectory;
        private readonly string catalogPath;
        private readonly string catalogBackupPath;
        private readonly string catalogMutexName;

        public DetectionRecipeCatalogService(string applicationRootDirectory)
        {
            if (string.IsNullOrWhiteSpace(applicationRootDirectory))
            {
                throw new ArgumentException("應用程式根目錄不可為空。", "applicationRootDirectory");
            }

            recipeDirectory = Path.Combine(applicationRootDirectory, "recipe");
            catalogPath = Path.Combine(recipeDirectory, "parameterList.json");
            catalogBackupPath = catalogPath + ".bak";
            using (var hash = SHA256.Create())
            {
                byte[] path = Encoding.UTF8.GetBytes(Path.GetFullPath(catalogPath).ToUpperInvariant());
                catalogMutexName = "IntegratedImageProcessingApp.Recipe." + BitConverter.ToString(hash.ComputeHash(path));
            }
        }

        public string RecipeDirectory
        {
            get { return recipeDirectory; }
        }

        public IList<DetectionRecipeCatalogEntry> LoadParameterList()
        {
            using (new CatalogLock(catalogMutexName)) return ReadParameterList();
        }

        private sealed class CatalogLock : IDisposable
        {
            private readonly Mutex mutex;

            internal CatalogLock(string name)
            {
                mutex = new Mutex(false, name);
                try { mutex.WaitOne(); }
                catch (AbandonedMutexException) { /* The next reader recovers interrupted updates. */ }
                catch { mutex.Dispose(); throw; }
            }

            public void Dispose()
            {
                mutex.ReleaseMutex();
                mutex.Dispose();
            }
        }

        private IList<DetectionRecipeCatalogEntry> ReadParameterList(bool forUpdate = false)
        {
            Directory.CreateDirectory(recipeDirectory);
            if (!File.Exists(catalogPath) && File.Exists(catalogBackupPath))
            {
                File.Move(catalogBackupPath, catalogPath);
            }
            if (!File.Exists(catalogPath))
            {
                if (Directory.EnumerateFiles(recipeDirectory, "*.recipe-update").Any())
                    throw new InvalidDataException("有待復原的 Recipe，但找不到參數清單。");
                return new List<DetectionRecipeCatalogEntry>();
            }

            DetectionRecipeCatalogDocument document;
            try
            {
                var serializer = new DataContractJsonSerializer(typeof(DetectionRecipeCatalogDocument));
                using (FileStream stream = File.OpenRead(catalogPath))
                {
                    document = serializer.ReadObject(stream) as DetectionRecipeCatalogDocument;
                }
            }
            catch (Exception exception)
            {
                throw new InvalidDataException("參數清單 parameterList.json 無法讀取。", exception);
            }

            if (document == null || document.Version != CatalogVersion || document.ParameterList == null)
            {
                throw new InvalidDataException("參數清單格式不支援或內容不完整。請保留 recipe 資料夾後再處理。");
            }

            if (document.ParameterList.Any(entry => !IsValidEntry(entry)) ||
                document.ParameterList.Select(entry => entry.Id).Distinct(StringComparer.Ordinal).Count() !=
                document.ParameterList.Count)
            {
                throw new InvalidDataException("參數清單包含無效或重複的 Recipe 識別碼，未修改原清單。");
            }

            foreach (string marker in Directory.EnumerateFiles(recipeDirectory, "*.recipe-update"))
            {
                string[] parts = Path.GetFileName(marker).Split('.');
                long ticks;
                if (parts.Length != 4 || !IsValidId(parts[0]) ||
                    !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out ticks) ||
                    ticks < 0 || ticks > DateTime.MaxValue.Ticks ||
                    (parts[2] != "previous" && parts[2] != "absent"))
                    throw new InvalidDataException("無法辨識 Recipe 更新復原檔：" + marker);
                var entry = document.ParameterList.FirstOrDefault(item => item.Id == parts[0]);
                if (entry == null) throw new InvalidDataException("復原中的 Recipe 已不在清單：" + parts[0]);
                string revision = new DateTime(ticks, DateTimeKind.Utc).ToString("o", CultureInfo.InvariantCulture);
                if (entry.UpdatedUtc == revision)
                {
                    // A later catalog change must not make an old committed marker look uncommitted.
                    if (forUpdate) File.Delete(marker);
                    else TryDeleteTemporaryFile(marker);
                }
                else
                    RestoreRecipeUpdate(GetParameterFilePath(entry), marker, parts[2] == "previous");
            }
            return document.ParameterList.ToList();
        }

        public DetectionRecipeCatalogEntry AddRecipe(
            string sourceFilePath,
            string displayName,
            string description)
        {
            using (new CatalogLock(catalogMutexName)) return AddRecipeCore(sourceFilePath, displayName, description);
        }

        private DetectionRecipeCatalogEntry AddRecipeCore(string sourceFilePath, string displayName, string description)
        {
            if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
            {
                throw new FileNotFoundException("找不到選取的檢測參數檔。", sourceFilePath);
            }
            if (string.IsNullOrWhiteSpace(displayName))
            {
                throw new ArgumentException("請輸入參數名稱。", "displayName");
            }

            ValidateParameterFile(sourceFilePath);
            IList<DetectionRecipeCatalogEntry> entries = ReadParameterList(true);
            if (entries.Any(item => string.Equals(
                item.DisplayName,
                displayName.Trim(),
                StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("參數名稱已存在，請使用不同名稱。");
            }

            string id = Guid.NewGuid().ToString("N");
            string destinationPath = GetParameterFilePath(id);
            string temporaryPath = destinationPath + ".tmp";
            var entry = new DetectionRecipeCatalogEntry
            {
                Id = id,
                DisplayName = displayName.Trim(),
                Description = description == null ? string.Empty : description.Trim(),
                AddedUtc = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture),
                UpdatedUtc = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture)
            };
            bool recipeFileCreated = false;

            try
            {
                File.Copy(sourceFilePath, temporaryPath, false);
                ValidateParameterFile(temporaryPath);
                File.Move(temporaryPath, destinationPath);
                recipeFileCreated = true;
                entries.Add(entry);
                SaveParameterList(entries);
            }
            catch
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
                if (recipeFileCreated && File.Exists(destinationPath)) File.Delete(destinationPath);
                throw;
            }

            return entry;
        }

        public DetectionRecipeCatalogEntry AddRecipe(
            SystemParameterSettings settings,
            string displayName,
            string description)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            string temporaryPath = Path.Combine(
                Path.GetTempPath(), "detection-recipe-" + Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                SaveRecipeSnapshot(temporaryPath, settings);
                return AddRecipe(temporaryPath, displayName, description);
            }
            finally
            {
                TryDeleteTemporaryFile(temporaryPath);
            }
        }

        public void UpdateRecipeSettings(string id, SystemParameterSettings settings)
        {
            using (new CatalogLock(catalogMutexName)) UpdateRecipeSettingsCore(id, settings);
        }

        private void UpdateRecipeSettingsCore(string id, SystemParameterSettings settings)
        {
            if (!IsValidId(id))
            {
                throw new InvalidDataException("要更新的 Recipe 識別碼無效。");
            }
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            IList<DetectionRecipeCatalogEntry> entries = ReadParameterList(true);
            DetectionRecipeCatalogEntry entry = entries.FirstOrDefault(
                item => string.Equals(item.Id, id, StringComparison.Ordinal));
            if (entry == null)
            {
                throw new InvalidOperationException("找不到要更新的 Recipe。");
            }

            string parameterPath = GetParameterFilePath(entry);
            string temporaryPath = Path.Combine(recipeDirectory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                SaveRecipeSnapshot(temporaryPath, settings);
                ValidateParameterFile(temporaryPath);
                DateTime now = DateTime.UtcNow;
                if (entry.UpdatedUtc == now.ToString("o", CultureInfo.InvariantCulture)) now = now.AddTicks(1);
                bool hadParameter = File.Exists(parameterPath);
                string marker = Path.Combine(recipeDirectory, id + "." + now.Ticks.ToString(CultureInfo.InvariantCulture) +
                    (hadParameter ? ".previous.recipe-update" : ".absent.recipe-update"));
                if (hadParameter)
                {
                    File.Replace(temporaryPath, parameterPath, marker);
                }
                else
                {
                    using (File.Open(marker, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
                    try { File.Move(temporaryPath, parameterPath); }
                    catch { TryDeleteTemporaryFile(marker); throw; }
                }

                try
                {
                    entry.UpdatedUtc = now.ToString("o", CultureInfo.InvariantCulture);
                    SaveParameterList(entries);
                }
                catch
                {
                    RestoreRecipeUpdate(parameterPath, marker, hadParameter);
                    throw;
                }
                TryDeleteTemporaryFile(marker);
            }
            finally
            {
                TryDeleteTemporaryFile(temporaryPath);
            }
        }

        public void UpdateMetadata(string id, string displayName, string description)
        {
            using (new CatalogLock(catalogMutexName)) UpdateMetadataCore(id, displayName, description);
        }

        private void UpdateMetadataCore(string id, string displayName, string description)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                throw new ArgumentException("請輸入參數名稱。", "displayName");
            }

            IList<DetectionRecipeCatalogEntry> entries = ReadParameterList(true);
            DetectionRecipeCatalogEntry entry = entries.FirstOrDefault(
                item => string.Equals(item.Id, id, StringComparison.Ordinal));
            if (entry == null)
            {
                throw new InvalidOperationException("找不到要修改的參數資料。");
            }
            if (entries.Any(item => !string.Equals(item.Id, id, StringComparison.Ordinal) &&
                string.Equals(item.DisplayName, displayName.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("參數名稱已存在，請使用不同名稱。");
            }

            entry.DisplayName = displayName.Trim();
            entry.Description = description == null ? string.Empty : description.Trim();
            entry.UpdatedUtc = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            SaveParameterList(entries);
        }

        public void SaveParameterOrder(IEnumerable<string> orderedRecipeIds)
        {
            using (new CatalogLock(catalogMutexName)) SaveParameterOrderCore(orderedRecipeIds);
        }

        private void SaveParameterOrderCore(IEnumerable<string> orderedRecipeIds)
        {
            if (orderedRecipeIds == null)
            {
                throw new ArgumentNullException("orderedRecipeIds");
            }

            IList<DetectionRecipeCatalogEntry> entries = ReadParameterList(true);
            List<string> ids = orderedRecipeIds.ToList();
            if (ids.Count != entries.Count ||
                ids.Distinct(StringComparer.Ordinal).Count() != entries.Count ||
                ids.Any(id => !entries.Any(entry => string.Equals(entry.Id, id, StringComparison.Ordinal))))
            {
                throw new InvalidOperationException("參數清單已變更，請重新開啟清單後再保存順序。");
            }

            Dictionary<string, DetectionRecipeCatalogEntry> entriesById = entries.ToDictionary(
                entry => entry.Id,
                StringComparer.Ordinal);
            SaveParameterList(ids.Select(id => entriesById[id]).ToList());
        }

        public void DeleteRecipe(string id, IEnumerable<string> inUseRecipeIds)
        {
            using (new CatalogLock(catalogMutexName)) DeleteRecipeCore(id, inUseRecipeIds);
        }

        private void DeleteRecipeCore(string id, IEnumerable<string> inUseRecipeIds)
        {
            if (!IsValidId(id))
            {
                throw new InvalidDataException("要刪除的參數識別碼無效。");
            }

            if ((inUseRecipeIds ?? Enumerable.Empty<string>()).Contains(id, StringComparer.Ordinal))
            {
                throw new InvalidOperationException("此參數目前正在使用，無法刪除。請先套用其他檢測參數。");
            }

            IList<DetectionRecipeCatalogEntry> entries = ReadParameterList(true);
            DetectionRecipeCatalogEntry entry = entries.FirstOrDefault(
                item => string.Equals(item.Id, id, StringComparison.Ordinal));
            if (entry == null)
            {
                throw new InvalidOperationException("找不到要刪除的參數資料。");
            }

            string parameterPath = GetParameterFilePath(entry);
            string stagedPath = parameterPath + ".delete-" + Guid.NewGuid().ToString("N");
            bool parameterFileStaged = false;
            try
            {
                if (File.Exists(parameterPath))
                {
                    File.Move(parameterPath, stagedPath);
                    parameterFileStaged = true;
                }

                entries.Remove(entry);
                SaveParameterList(entries);
            }
            catch
            {
                if (parameterFileStaged && File.Exists(stagedPath) && !File.Exists(parameterPath))
                {
                    File.Move(stagedPath, parameterPath);
                }
                throw;
            }

            if (parameterFileStaged)
            {
                try { File.Delete(stagedPath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        public IList<DetectionRecipeCatalogEntry> FindRecipesMatchingSettings(
            SystemParameterSettings activeSettings)
        {
            using (new CatalogLock(catalogMutexName)) return FindMatchingSettingsCore(activeSettings);
        }

        private IList<DetectionRecipeCatalogEntry> FindMatchingSettingsCore(SystemParameterSettings activeSettings)
        {
            if (activeSettings == null)
            {
                return new List<DetectionRecipeCatalogEntry>();
            }

            IList<DetectionRecipeCatalogEntry> entries = ReadParameterList();
            string activeTemporaryPath = Path.Combine(
                Path.GetTempPath(), "active-recipe-" + Guid.NewGuid().ToString("N") + ".ini");
            string candidateTemporaryPath = Path.Combine(
                Path.GetTempPath(), "candidate-recipe-" + Guid.NewGuid().ToString("N") + ".ini");
            string originalImagePath = activeSettings.LastImagePath;
            string originalRecipeId = activeSettings.ActiveDetectionRecipeId;
            var matchingEntries = new List<DetectionRecipeCatalogEntry>();

            try
            {
                activeSettings.LastImagePath = string.Empty;
                activeSettings.ActiveDetectionRecipeId = string.Empty;
                new SystemParameterIniService(activeTemporaryPath).Save(activeSettings);
                SystemParameterSettings normalizedActiveSettings =
                    new SystemParameterIniService(activeTemporaryPath).Load();
                normalizedActiveSettings.LastImagePath = string.Empty;
                normalizedActiveSettings.ActiveDetectionRecipeId = string.Empty;
                new SystemParameterIniService(activeTemporaryPath).Save(normalizedActiveSettings);
                byte[] activeBytes = File.ReadAllBytes(activeTemporaryPath);

                foreach (DetectionRecipeCatalogEntry entry in entries)
                {
                    if (!ParameterFileExists(entry)) continue;

                    SystemParameterSettings candidate =
                        new SystemParameterIniService(GetParameterFilePath(entry)).Load();
                    candidate.LastImagePath = string.Empty;
                    candidate.ActiveDetectionRecipeId = string.Empty;
                    new SystemParameterIniService(candidateTemporaryPath).Save(candidate);
                    if (activeBytes.SequenceEqual(File.ReadAllBytes(candidateTemporaryPath)))
                    {
                        matchingEntries.Add(entry);
                    }
                }
            }
            finally
            {
                activeSettings.LastImagePath = originalImagePath;
                activeSettings.ActiveDetectionRecipeId = originalRecipeId;
                TryDeleteTemporaryFile(activeTemporaryPath);
                TryDeleteTemporaryFile(candidateTemporaryPath);
            }

            return matchingEntries;
        }

        public string GetParameterFilePath(DetectionRecipeCatalogEntry entry)
        {
            if (entry == null || !IsValidId(entry.Id))
            {
                throw new InvalidDataException("參數清單中的識別碼無效。");
            }

            return GetParameterFilePath(entry.Id);
        }

        public SystemParameterSettings LoadRecipeSettings(DetectionRecipeCatalogEntry entry)
        {
            using (new CatalogLock(catalogMutexName))
            {
                string path = GetParameterFilePath(entry);
                if (!ReadParameterList().Any(item => item.Id == entry.Id) || !File.Exists(path))
                    throw new FileNotFoundException("找不到清單中指定的 Recipe。", path);
                return new SystemParameterIniService(path).Load();
            }
        }

        public bool ParameterFileExists(DetectionRecipeCatalogEntry entry)
        {
            return entry != null && IsValidId(entry.Id) && File.Exists(GetParameterFilePath(entry.Id));
        }

        private string GetParameterFilePath(string id)
        {
            return Path.Combine(recipeDirectory, id + ".ini");
        }

        private void SaveParameterList(IList<DetectionRecipeCatalogEntry> entries)
        {
            Directory.CreateDirectory(recipeDirectory);
            string temporaryPath = catalogPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var document = new DetectionRecipeCatalogDocument
                {
                    Version = CatalogVersion,
                    ParameterList = entries.ToList()
                };
                var serializer = new DataContractJsonSerializer(typeof(DetectionRecipeCatalogDocument));
                using (FileStream stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    serializer.WriteObject(stream, document);
                    stream.Flush(true);
                }

                if (!File.Exists(catalogPath))
                {
                    File.Move(temporaryPath, catalogPath);
                    return;
                }

                File.Replace(temporaryPath, catalogPath, null);
                TryDeleteTemporaryFile(catalogBackupPath);
            }
            finally
            {
                TryDeleteTemporaryFile(temporaryPath);
            }
        }

        private static void RestoreRecipeUpdate(string parameterPath, string marker, bool hadParameter)
        {
            if (!hadParameter)
            {
                File.Delete(parameterPath);
                File.Delete(marker);
            }
            else if (File.Exists(parameterPath))
                File.Replace(marker, parameterPath, null);
            else
                File.Move(marker, parameterPath);
        }

        private static void ValidateParameterFile(string filePath)
        {
            SystemParameterSettings settings = new SystemParameterIniService(filePath).Load();
            if (settings == null || settings.ObjectDetectionParameters == null ||
                settings.ObjectDetectionParameters.Count == 0)
            {
                throw new InvalidDataException(
                    "參數檔必須至少包含一組檢測參數。");
            }

            if (settings.ObjectDetectionParameters.Count > 1)
            {
                string groupName = settings.ObjectDetectionParameters[0].GroupName;
                if (string.IsNullOrWhiteSpace(groupName) ||
                    settings.ObjectDetectionParameters.Any(parameter =>
                        !string.Equals(
                            parameter.GroupName == null ? string.Empty : parameter.GroupName.Trim(),
                            groupName.Trim(),
                            StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidDataException(
                        "包含多個檢測參數的參數檔，必須是同一個已分組的群組。");
                }
            }
        }

        private static void SaveRecipeSnapshot(string filePath, SystemParameterSettings settings)
        {
            string clonePath = Path.Combine(
                Path.GetTempPath(), "detection-recipe-clone-" + Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                new SystemParameterIniService(clonePath).Save(settings);
                SystemParameterSettings snapshot = new SystemParameterIniService(clonePath).Load();
                snapshot.LastImagePath = string.Empty;
                snapshot.ActiveDetectionRecipeId = string.Empty;
                new SystemParameterIniService(filePath).Save(snapshot);
            }
            finally
            {
                TryDeleteTemporaryFile(clonePath);
            }
        }

        private static bool IsValidEntry(DetectionRecipeCatalogEntry entry)
        {
            return entry != null && IsValidId(entry.Id) && !string.IsNullOrWhiteSpace(entry.DisplayName);
        }

        private static bool IsValidId(string id)
        {
            Guid parsed;
            return !string.IsNullOrWhiteSpace(id) && Guid.TryParseExact(id, "N", out parsed);
        }

        private static void TryDeleteTemporaryFile(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
