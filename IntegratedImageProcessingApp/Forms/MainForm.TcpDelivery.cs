using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IntegratedImageProcessingApp.Services;

namespace IntegratedImageProcessingApp.Forms
{
    public partial class MainForm
    {
        private readonly Dictionary<string, int> inspectionTcpResultPeerIds = new Dictionary<string, int>();
        private readonly Dictionary<string, string> inspectionTcpReceiptTokens = new Dictionary<string, string>();
        private int inspectionTcpResultPumpRunning;

        private string GetRemoteResultSecret(int stationId)
        {
            var station = connectionControllerSettings.Stations.FirstOrDefault(item => item != null && item.SoftwareId == stationId);
            return station == null ? string.Empty : station.CommandSecret ?? string.Empty;
        }

        private bool ValidateReceivedInspectionResult(InspectionTcpMessageEventArgs peer, InspectionTcpMessage message)
        {
            if (!peer.ConfiguredStationId.HasValue || message.StationId != peer.ConfiguredStationId.Value ||
                message.StationId < 1 || message.StationId > 10) return false;
            Guid receipt;
            if (!string.IsNullOrWhiteSpace(message.ReceiptToken))
            {
                if (!Guid.TryParseExact(message.ReceiptToken, "N", out receipt) ||
                    message.TargetStationId != cameraDeviceSettings.SoftwareId) return false;
            }
            else if (message.SupportsResultReceipts) return false;
            string secret = GetRemoteResultSecret(peer.ConfiguredStationId.Value);
            if (string.IsNullOrEmpty(secret)) return true;
            bool valid = message.TargetStationId == cameraDeviceSettings.SoftwareId &&
                InspectionTcpCommandSecurity.VerifyMessageSignature(secret, message);
            if (!valid) SetConnectionControllerStatus("站點結果驗證失敗，未保存或回覆 ACK；請確認兩端金鑰與版本。");
            return valid;
        }

        private InspectionTcpMessage CreateInspectionResultAck(InspectionTcpMessage result)
        {
            var ack = new InspectionTcpMessage
            {
                MessageType = "result-ack", AcknowledgedResultId = result.ResultId,
                ReceiptToken = result.ReceiptToken, StationId = cameraDeviceSettings.SoftwareId,
                TargetStationId = result.StationId, StationName = GetLocalStationName()
            };
            string secret = GetRemoteResultSecret(result.StationId);
            if (!string.IsNullOrWhiteSpace(secret))
                ack.CommandSignature = InspectionTcpCommandSecurity.CreateMessageSignature(secret, ack);
            return ack;
        }

        private async Task HandleInspectionResultAckAsync(InspectionTcpMessageEventArgs peer, InspectionTcpMessage ack)
        {
            string token;
            int stationId;
            string key = peer.PeerKey + "|" + ack.AcknowledgedResultId;
            if (string.IsNullOrWhiteSpace(ack.AcknowledgedResultId) ||
                !inspectionTcpReliableResultPeers.Contains(peer.PeerKey) ||
                !inspectionTcpResultPeerIds.TryGetValue(peer.PeerKey, out stationId) ||
                stationId != ack.StationId || ack.TargetStationId != cameraDeviceSettings.SoftwareId ||
                !inspectionTcpReceiptTokens.TryGetValue(key, out token) ||
                !string.Equals(token, ack.ReceiptToken, StringComparison.Ordinal)) return;
            if (cameraDeviceSettings.RequireAuthenticatedCommands &&
                !InspectionTcpCommandSecurity.VerifyMessageSignature(cameraDeviceSettings.RemoteCommandSecret, ack))
            {
                SetCameraInspectionStatus("TCP 結果 ACK 驗證失敗，待送資料仍保留。");
                return;
            }
            try
            {
                await Task.Run(() => inspectionTcpResultStore.Acknowledge(ack.AcknowledgedResultId, stationId));
                inspectionTcpReceiptTokens.Remove(key);
                inspectionTcpResultLastSentUtcByPeerAndId.Remove(key);
            }
            catch (Exception error) { SetCameraInspectionStatus("TCP 回執保存失敗：" + error.Message); }
        }

        private async Task PumpInspectionResultsAsync()
        {
            if (isInspectionShutdownRequested || inspectionTcpTransport == null || inspectionTcpResultStore == null ||
                Interlocked.CompareExchange(ref inspectionTcpResultPumpRunning, 1, 0) != 0) return;
            try
            {
                string cleanupWarning = await Task.Run(() => inspectionTcpResultStore.RetryAcknowledgedCleanup());
                if (isInspectionShutdownRequested || IsDisposed || inspectionTcpTransport == null) return;
                if (cleanupWarning != null) SetCameraInspectionStatus(cleanupWarning);
                if (inspectionTcpReliableResultPeers.Count == 0) return;
                var peers = inspectionTcpReliableResultPeers.Where(key => inspectionTcpResultPeerIds.ContainsKey(key))
                    .ToDictionary(key => key, key => inspectionTcpResultPeerIds[key]);
                var pending = await Task.Run(() => inspectionTcpResultStore.LoadPending(64));
                string deliveryWarning = null;
                var recipients = await Task.Run(delegate
                {
                    var result = new Dictionary<string, IList<int>>();
                    foreach (var message in pending)
                    {
                        try
                        {
                            inspectionTcpResultStore.RegisterRecipients(message.ResultId, peers.Values);
                            result[message.ResultId] = inspectionTcpResultStore.GetPendingRecipients(message.ResultId);
                        }
                        catch (Exception error)
                        {
                            deliveryWarning = "TCP 結果 " + message.ResultId + " 的傳遞狀態無法讀寫，資料保留待修復：" + error.Message;
                            System.Diagnostics.Debug.WriteLine("Delivery state retained for recovery: " + error);
                        }
                    }
                    return result;
                });
                if (deliveryWarning != null && !IsDisposed) SetCameraInspectionStatus(deliveryWarning);
                foreach (var message in pending)
                foreach (var peer in peers)
                {
                    if (isInspectionShutdownRequested || inspectionTcpTransport == null) return;
                    IList<int> waitingRecipients;
                    if (!inspectionTcpReliableResultPeers.Contains(peer.Key) ||
                        !recipients.TryGetValue(message.ResultId, out waitingRecipients) || !waitingRecipients.Contains(peer.Value)) continue;
                    string key = peer.Key + "|" + message.ResultId;
                    DateTime sent;
                    if (inspectionTcpResultLastSentUtcByPeerAndId.TryGetValue(key, out sent) &&
                        (DateTime.UtcNow - sent).TotalSeconds < 2) continue;
                    string token;
                    if (!inspectionTcpReceiptTokens.TryGetValue(key, out token))
                        inspectionTcpReceiptTokens[key] = token = Guid.NewGuid().ToString("N");
                    var delivery = InspectionTcpResultStore.CopyMessage(message);
                    delivery.ReceiptToken = token;
                    delivery.TargetStationId = peer.Value;
                    delivery.SentAtUtc = DateTime.UtcNow.ToString("o");
                    if (!string.IsNullOrWhiteSpace(cameraDeviceSettings.RemoteCommandSecret))
                        delivery.CommandSignature = InspectionTcpCommandSecurity.CreateMessageSignature(
                            cameraDeviceSettings.RemoteCommandSecret, delivery);
                    inspectionTcpResultLastSentUtcByPeerAndId[key] = DateTime.UtcNow;
                    await inspectionTcpTransport.SendToPeerAsync(peer.Key, delivery);
                }
            }
            catch (Exception error) { if (!IsDisposed) SetCameraInspectionStatus("TCP 背景重送失敗，待送資料保留：" + error.Message); }
            finally { Interlocked.Exchange(ref inspectionTcpResultPumpRunning, 0); }
        }
    }
}
