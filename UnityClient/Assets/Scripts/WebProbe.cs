using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Scripting;

namespace Perimeter
{
    public sealed class WebProbe : MonoBehaviour
    {
        public event Action<string> StatusChanged;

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
            StatusChanged?.Invoke("Ожидаем ответ сервера…");
            PerimeterSendProbe(gameObject.name, JsonUtility.ToJson(new ProbeMessage { type = "ping", requestId = pendingId }));
#else
            StatusChanged?.Invoke("Сетевой тест доступен в Web-сборке.");
#endif
        }

        [Preserve]
        public void ReceiveProbe(string message)
        {
            var reply = JsonUtility.FromJson<ProbeMessage>(message);
            if (reply == null || reply.type != "pong" || reply.requestId != pendingId || pendingId == null)
                return;

            pendingId = null;
            StatusChanged?.Invoke(DateTimeOffset.TryParse(reply.serverTime, out var serverTime)
                ? $"Ответ сервера получен · {serverTime:HH:mm:ss} UTC"
                : "Ответ сервера получен");
        }

        [Preserve]
        public void ProbeFailed(string reason)
        {
            pendingId = null;
            StatusChanged?.Invoke(reason);
        }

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
            public string serverTime;
        }
    }
}
