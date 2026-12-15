using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;

namespace IntegratedImageProcessingApp.Services
{
    /// <summary>
    /// Durable sender outbox and receiver de-duplication archive for inspection results.
    /// These files are separate from local inspection history and contain result metadata only.
    /// </summary>
    public sealed class InspectionTcpResultStore
    {
        private readonly object sync = new object();
        private readonly object inboxSync = new object();
        private readonly string inboxReceiptDirectory;
        private readonly string outboxDirectory;
        private readonly string inboxDirectory;
        private int pendingScanOffset;
        private Queue<string> deliveryCleanupQueue;

        public InspectionTcpResultStore(string applicationRoot)
        {
            string root = Path.GetFullPath(applicationRoot ?? AppDomain.CurrentDomain.BaseDirectory);
            outboxDirectory = Path.Combine(root, "tcp-results", "outbox");
            inboxDirectory = Path.Combine(root, "tcp-results", "inbox");
            inboxReceiptDirectory = Path.Combine(root, "tcp-results", "inbox-receipts");
        }

        public void Enqueue(InspectionTcpMessage message)
        {
            if (message == null) throw new ArgumentNullException("message");
            if (string.IsNullOrWhiteSpace(message.ResultId))
            {
                throw new InvalidDataException("檢測結果缺少 Result ID，無法加入 TCP 待送佇列。");
            }

            lock (sync)
            {
                Directory.CreateDirectory(outboxDirectory);
                string path = Path.Combine(outboxDirectory, HashId(message.ResultId) + ".json");
                if (File.Exists(path)) return;
                WriteMessage(path, message);
            }
        }

        public IList<InspectionTcpMessage> LoadPending(int maximumCount = 64)
        {
            if (maximumCount < 1) throw new ArgumentOutOfRangeException("maximumCount");
            string[] batch;
            lock (sync)
            {
                if (!Directory.Exists(outboxDirectory)) return new List<InspectionTcpMessage>();
                batch = Directory.EnumerateFiles(outboxDirectory, "*.json", SearchOption.TopDirectoryOnly)
                    .Skip(pendingScanOffset).Take(maximumCount).ToArray();
                if (batch.Length == 0)
                {
                    pendingScanOffset = 0;
                    batch = Directory.EnumerateFiles(outboxDirectory, "*.json", SearchOption.TopDirectoryOnly).Take(maximumCount).ToArray();
                }
                pendingScanOffset += batch.Length;
            }
            var messages = new List<InspectionTcpMessage>();
            foreach (string path in batch)
            {
                try
                {
                    var message = ReadMessage(path);
                    if (message == null || string.IsNullOrWhiteSpace(message.ResultId))
                        throw new InvalidDataException("Pending result has no valid ResultId.");
                    messages.Add(message);
                }
                catch (FileNotFoundException) { /* An ACK may have removed this batch item. */ }
                catch (Exception error) when (error is SerializationException || error is InvalidDataException)
                {
                    try
                    {
                        string quarantine = Path.Combine(outboxDirectory, "quarantine");
                        Directory.CreateDirectory(quarantine);
                        File.Move(path, Path.Combine(quarantine, Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N")));
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    System.Diagnostics.Debug.WriteLine("Invalid pending result quarantined: " + error);
                }
                catch (IOException error) { System.Diagnostics.Debug.WriteLine("Pending result I/O will retry: " + error); }
                catch (UnauthorizedAccessException error) { System.Diagnostics.Debug.WriteLine("Pending result access will retry: " + error); }
            }
            return messages.OrderBy(GetResultTime).ToList();
        }

        [DataContract]
        private sealed class DeliveryState
        {
            [DataMember] public List<int> Recipients = new List<int>();
            [DataMember] public List<int> Acknowledged = new List<int>();

            public bool FullyAcknowledged
            {
                get { return Recipients.Count > 0 && Recipients.All(Acknowledged.Contains); }
            }
        }

        private DeliveryState LoadDelivery(string path)
        {
            FileStream input;
            try { input = File.OpenRead(path); }
            catch (FileNotFoundException) { return new DeliveryState(); }
            catch (DirectoryNotFoundException) { return new DeliveryState(); }
            using (var stream = input)
            {
                var state = (DeliveryState)new DataContractJsonSerializer(typeof(DeliveryState)).ReadObject(stream);
                if (state == null || state.Recipients == null || state.Acknowledged == null ||
                    state.Recipients.Any(id => id < 1 || id > 10) || state.Acknowledged.Any(id => !state.Recipients.Contains(id)))
                    throw new InvalidDataException("Invalid persisted delivery state; result retained for recovery.");
                return state;
            }
        }

        private void SaveDelivery(string path, DeliveryState state)
        {
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(DeliveryState)).WriteObject(stream, state);
                string text = Encoding.UTF8.GetString(stream.ToArray());
                AtomicFileWriter.Write(path, writer => writer.Write(text));
            }
        }

        public void RegisterRecipients(string resultId, IEnumerable<int> recipientIds)
        {
            lock (sync)
            {
                string path = Path.Combine(outboxDirectory, HashId(resultId) + ".delivery");
                if (!File.Exists(Path.Combine(outboxDirectory, HashId(resultId) + ".json"))) return;
                DeliveryState state = LoadDelivery(path);
                if (state.FullyAcknowledged) return;
                bool changed = !File.Exists(path);
                foreach (int id in recipientIds.Where(id => id >= 1 && id <= 10))
                    if (!state.Recipients.Contains(id)) { state.Recipients.Add(id); changed = true; }
                if (changed) SaveDelivery(path, state);
            }
        }

        public IList<int> GetPendingRecipients(string resultId)
        {
            lock (sync)
            {
                var state = LoadDelivery(Path.Combine(outboxDirectory, HashId(resultId) + ".delivery"));
                return state.Recipients.Except(state.Acknowledged).ToList();
            }
        }

        public bool Acknowledge(string resultId, int recipientId)
        {
            lock (sync)
            {
                string path = Path.Combine(outboxDirectory, HashId(resultId) + ".json");
                string deliveryPath = Path.Combine(outboxDirectory, HashId(resultId) + ".delivery");
                if (!File.Exists(path) || !File.Exists(deliveryPath)) return false;
                DeliveryState state = LoadDelivery(deliveryPath);
                if (!state.Recipients.Contains(recipientId)) return false;
                if (!state.Acknowledged.Contains(recipientId)) state.Acknowledged.Add(recipientId);
                SaveDelivery(deliveryPath, state);
                if (!state.FullyAcknowledged) return false;
                try { DeleteAcknowledgedDelivery(deliveryPath); }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    // Before the first sweep the persisted receipt itself is the retry record.
                    if (deliveryCleanupQueue != null) deliveryCleanupQueue.Enqueue(deliveryPath);
                    System.Diagnostics.Debug.WriteLine("Acknowledged result cleanup deferred: " + error);
                }
                return true;
            }
        }

        private static void DeleteAcknowledgedDelivery(string deliveryPath)
        {
            // Keep the receipt until the payload is gone, including across a restart.
            File.Delete(Path.ChangeExtension(deliveryPath, ".json"));
            File.Delete(deliveryPath);
        }

        public string RetryAcknowledgedCleanup(int maximumCount = 64)
        {
            if (maximumCount < 1) throw new ArgumentOutOfRangeException("maximumCount");
            int count;
            lock (sync)
            {
                if (deliveryCleanupQueue == null)
                {
                    try { deliveryCleanupQueue = new Queue<string>(Directory.EnumerateFiles(outboxDirectory, "*.delivery")); }
                    catch (DirectoryNotFoundException) { deliveryCleanupQueue = new Queue<string>(); }
                }
                count = Math.Min(maximumCount, deliveryCleanupQueue.Count);
            }

            string warning = null;
            for (int i = 0; i < count; i++)
            {
                lock (sync)
                {
                    if (deliveryCleanupQueue.Count == 0) break;
                    string path = deliveryCleanupQueue.Dequeue();
                    try
                    {
                        if (LoadDelivery(path).FullyAcknowledged) DeleteAcknowledgedDelivery(path);
                    }
                    catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                        error is SerializationException || error is InvalidDataException)
                    {
                        deliveryCleanupQueue.Enqueue(path);
                        warning = "TCP 回執檔案保留待重試：" + Path.GetFileName(path) + "，" + error.Message;
                    }
                }
            }
            return warning;
        }

        public static InspectionTcpMessage CopyMessage(InspectionTcpMessage message)
        {
            var serializer = new DataContractJsonSerializer(typeof(InspectionTcpMessage));
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, message);
                stream.Position = 0;
                return (InspectionTcpMessage)serializer.ReadObject(stream);
            }
        }

        /// <summary>
        /// Persists the received result before the caller sends its ACK. Repeated IDs
        /// map to the same file, so retransmission is idempotent.
        /// </summary>
        [DataContract]
        private sealed class ReceivedReceipt
        {
            [DataMember] public string ArchivePath;
            [DataMember] public string PayloadHash;
        }

        private static string ResultPayloadHash(InspectionTcpMessage message)
        {
            var copy = CopyMessage(message);
            // Transport fields change on retries; inspection fields must remain identical.
            copy.MessageId = null;
            copy.SentAtUtc = null;
            copy.CommandSignature = null;
            copy.ReceiptToken = null;
            copy.TargetStationId = 0;
            copy.SupportsReliableResults = false;
            copy.SupportsResultReceipts = false;
            return HashId(Serialize(copy));
        }

        public bool PersistReceived(InspectionTcpMessage message)
        {
            if (message == null) throw new ArgumentNullException("message");
            if (string.IsNullOrWhiteSpace(message.ResultId) || message.StationId < 1 || message.StationId > 10)
                throw new InvalidDataException("收到的結果缺少有效 ResultId／站點 ID，不能確認接收。");
            string dateDirectory = Path.Combine(inboxDirectory, GetResultTime(message).ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            string hash = ResultPayloadHash(message);
            string indexPath = Path.Combine(inboxReceiptDirectory, message.StationId.ToString(CultureInfo.InvariantCulture), HashId(message.ResultId) + ".json");
            lock (inboxSync)
            {
                if (File.Exists(indexPath))
                {
                    ReceivedReceipt receipt;
                    using (var stream = File.OpenRead(indexPath))
                        receipt = (ReceivedReceipt)new DataContractJsonSerializer(typeof(ReceivedReceipt)).ReadObject(stream);
                    if (receipt == null || receipt.PayloadHash != hash || string.IsNullOrWhiteSpace(receipt.ArchivePath))
                        throw new InvalidDataException("相同站點／ResultId 的判定內容不同，未回覆 ACK。");
                    string savedPath = Path.GetFullPath(Path.Combine(inboxDirectory, receipt.ArchivePath));
                    if (!savedPath.StartsWith(inboxDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                        !File.Exists(savedPath) || ResultPayloadHash(ReadMessage(savedPath)) != hash)
                        throw new InvalidDataException("結果接收索引與封存內容不符，未回覆 ACK。");
                    return false;
                }
                Directory.CreateDirectory(dateDirectory);
                // Keep the legacy date/file path for existing records; indexed receipts bind station and ID.
                string archivePath = Path.Combine(dateDirectory, HashId(message.StationId.ToString(CultureInfo.InvariantCulture) + "|" + message.ResultId) + ".json");
                string legacyPath = Path.Combine(dateDirectory, HashId(message.ResultId) + ".json");
                if (!File.Exists(archivePath) && File.Exists(legacyPath))
                {
                    var legacy = ReadMessage(legacyPath);
                    if (legacy != null && legacy.StationId == message.StationId)
                    {
                        if (ResultPayloadHash(legacy) != hash)
                            throw new InvalidDataException("舊封存包含相同站點／ResultId 但內容不同，未回覆 ACK。");
                        archivePath = legacyPath;
                    }
                }
                if (File.Exists(archivePath))
                {
                    if (ResultPayloadHash(ReadMessage(archivePath)) != hash)
                        throw new InvalidDataException("封存 ResultId 已存在但內容不同，未回覆 ACK。");
                }
                else WriteMessage(archivePath, message);
                var index = new ReceivedReceipt
                {
                    ArchivePath = archivePath.Substring(inboxDirectory.Length + 1), PayloadHash = hash
                };
                using (var stream = new MemoryStream())
                {
                    new DataContractJsonSerializer(typeof(ReceivedReceipt)).WriteObject(stream, index);
                    string text = Encoding.UTF8.GetString(stream.ToArray());
                    AtomicFileWriter.Write(indexPath, writer => writer.Write(text));
                }
                return true;
            }
        }

        public IList<InspectionTcpMessage> LoadLatestReceivedByStation()
        {
            return LoadLatestReceivedByStation(null, null);
        }

        internal IList<InspectionTcpMessage> LoadLatestReceivedByStation(
            IEnumerable<string> retryPaths, Action<string, Exception> onFailure)
        {
            if (retryPaths == null)
            {
                try { File.GetAttributes(inboxDirectory); }
                catch (DirectoryNotFoundException) { return new List<InspectionTcpMessage>(); }
                catch (FileNotFoundException) { return new List<InspectionTcpMessage>(); }
                retryPaths = Directory.EnumerateFiles(inboxDirectory, "*.json", SearchOption.AllDirectories);
            }
            var messages = new Dictionary<int, InspectionTcpMessage>();
            foreach (string path in retryPaths)
            {
                try
                {
                    InspectionTcpMessage message = ReadMessage(path);
                    if (message == null || message.StationId < 1)
                        throw new InvalidDataException("封存結果缺少站點識別。");
                    InspectionTcpMessage current;
                    if (!messages.TryGetValue(message.StationId, out current) || CompareResultOrder(message, current) > 0)
                        messages[message.StationId] = message;
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                catch (Exception error)
                {
                    System.Diagnostics.Debug.WriteLine("Unable to read received inspection result " + path + ": " + error.Message);
                    if (onFailure != null) onFailure(path, error);
                }
            }
            return messages.Values.ToList();
        }

        internal static int CompareResultOrder(InspectionTcpMessage left, InspectionTcpMessage right)
        {
            int order = GetOrderingTimestamp(left).CompareTo(GetOrderingTimestamp(right));
            if (order != 0) return order;
            order = Math.Max(0, left.CameraSequence).CompareTo(Math.Max(0, right.CameraSequence));
            return order != 0 ? order : string.CompareOrdinal(left.ResultId, right.ResultId);
        }

        internal static DateTime GetOrderingTimestamp(InspectionTcpMessage message)
        {
            string text = string.IsNullOrWhiteSpace(message.ResultAtUtc) ? message.SentAtUtc : message.ResultAtUtc;
            DateTime value;
            return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out value)
                ? value.ToUniversalTime() : DateTime.MinValue;
        }

        private static void WriteMessage(string path, InspectionTcpMessage message)
        {
            string json = Serialize(message);
            AtomicFileWriter.Write(path, writer => writer.Write(json));
        }

        private static InspectionTcpMessage ReadMessage(string path)
        {
            if (new FileInfo(path).Length > 4L * 1024 * 1024)
                throw new InvalidDataException("Result JSON exceeds the TCP message size limit.");
            string json = File.ReadAllText(path, Encoding.UTF8);
            var serializer = new DataContractJsonSerializer(typeof(InspectionTcpMessage));
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                return serializer.ReadObject(stream) as InspectionTcpMessage;
            }
        }

        internal static string Serialize(InspectionTcpMessage message)
        {
            var serializer = new DataContractJsonSerializer(typeof(InspectionTcpMessage));
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, message);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        private static string HashId(string value)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value ?? string.Empty)))
                    .Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private static DateTime GetResultTime(InspectionTcpMessage message)
        {
            DateTime resultTime;
            if (message != null && !string.IsNullOrWhiteSpace(message.ResultAtUtc) &&
                DateTime.TryParse(message.ResultAtUtc, CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out resultTime))
            {
                return resultTime.ToUniversalTime();
            }
            if (message != null && !string.IsNullOrWhiteSpace(message.SentAtUtc) &&
                DateTime.TryParse(message.SentAtUtc, CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out resultTime))
            {
                return resultTime.ToUniversalTime();
            }
            return DateTime.UtcNow;
        }
    }
}
