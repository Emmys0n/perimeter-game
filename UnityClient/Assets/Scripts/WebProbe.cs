using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Scripting;

namespace Perimeter
{
    public sealed class WebProbe : MonoBehaviour, IConnectionProbe
    {
        public event Action<ConnectionProbeStatus> StatusChanged;

        private string pendingId;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void PerimeterSendProbe(string target, string message);

        [DllImport("__Internal")]
        private static extern void PerimeterCloseProbe();
#endif

        public void Send()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            pendingId = Guid.NewGuid().ToString("N");
            Publish(ConnectionProbeState.Pending);
            PerimeterSendProbe(gameObject.name, JsonUtility.ToJson(new ProbeMessage { type = "ping", requestId = pendingId }));
#else
            Publish(ConnectionProbeState.Unavailable);
#endif
        }

        [Preserve]
        public void ReceiveProbe(string message)
        {
            var reply = JsonUtility.FromJson<ProbeMessage>(message);
            if (reply == null || reply.type != "pong" || reply.requestId != pendingId || pendingId == null)
                return;

            pendingId = null;
            DateTimeOffset? serverTime = DateTimeOffset.TryParse(reply.serverTime, out var parsedTime) ? parsedTime : null;
            StatusChanged?.Invoke(new ConnectionProbeStatus(ConnectionProbeState.Connected, serverTime));
        }

        [Preserve]
        public void ProbeFailed(string reason)
        {
            pendingId = null;
            Publish(reason switch
            {
                "timeout" => ConnectionProbeState.Timeout,
                "invalid-reply" => ConnectionProbeState.InvalidReply,
                _ => ConnectionProbeState.Disconnected
            });
        }

        private void Publish(ConnectionProbeState state) => StatusChanged?.Invoke(new ConnectionProbeStatus(state));

        private void OnDestroy()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            PerimeterCloseProbe();
#endif
        }

        [Serializable]
        private sealed class ProbeMessage
        {
            public string type;
            public string requestId;
            public string serverTime = null;
        }
    }
}
