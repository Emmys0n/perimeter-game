using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Perimeter
{
    internal sealed class UnityLobbyApi : IAccountApi, IPresenceApi, IRoomApi, IPlayerCosmeticsApi
    {
        private readonly Uri origin;

        public UnityLobbyApi(string hostPage)
        {
            origin = new Uri(hostPage, UriKind.Absolute);
        }

        public IEnumerator Restore(Action<ApiReply<AccountData>> completed) =>
            Send("/api/account/session", UnityWebRequest.kHttpVerbGET, null, completed);

        public IEnumerator Authenticate(AccountMode mode, string login, string password, Action<ApiReply<AccountData>> completed)
        {
            var path = mode == AccountMode.Register ? "/api/account/register" : "/api/account/login";
            var body = JsonUtility.ToJson(new Credentials { login = login, password = password });
            return Send(path, UnityWebRequest.kHttpVerbPOST, body, completed);
        }

        public IEnumerator Logout(Action<ApiReply<LogoutData>> completed) =>
            Send("/api/account/logout", UnityWebRequest.kHttpVerbPOST, null, completed);

        public IEnumerator Heartbeat(Action<ApiReply<PresenceData>> completed) =>
            Send("/api/presence/heartbeat", UnityWebRequest.kHttpVerbPOST, null, completed);

        public IEnumerator ReadCosmetics(Action<ApiReply<CosmeticProfile>> completed) =>
            Send("/api/cosmetics", UnityWebRequest.kHttpVerbGET, null, completed);

        public IEnumerator SaveCosmetics(CosmeticSelection selection, Action<ApiReply<CosmeticProfile>> completed) =>
            Send("/api/cosmetics", UnityWebRequest.kHttpVerbPOST, JsonUtility.ToJson(selection), completed);

        public IEnumerator OpenStarterBox(int expectedBoxes, Action<ApiReply<CosmeticProfile>> completed) =>
            Send("/api/cosmetics/starter-box/open", UnityWebRequest.kHttpVerbPOST,
                JsonUtility.ToJson(new StarterBoxRequest { expectedBoxes = expectedBoxes }), completed);

        public IEnumerator Current(Action<ApiReply<RoomData>> completed) =>
            Send("/api/rooms/current", UnityWebRequest.kHttpVerbGET, null, completed);

        public IEnumerator Execute(RoomCommand command, Action<ApiReply<RoomData>> completed)
        {
            var path = command.Action.ToString().ToLowerInvariant();
            return Send("/api/rooms/" + path, UnityWebRequest.kHttpVerbPOST, JsonUtility.ToJson(command), completed);
        }

        private IEnumerator Send<T>(string path, string method, string body, Action<ApiReply<T>> completed) where T : class
        {
            using var request = new UnityWebRequest(new Uri(origin, path), method, new DownloadHandlerBuffer(), null);
            request.timeout = 5;
            request.SetRequestHeader("Accept", "application/json");
            if (body != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                request.uploadHandler.contentType = "application/json";
            }

            yield return request.SendWebRequest();
            var response = request.downloadHandler.text;
            if (request.result == UnityWebRequest.Result.Success && Read<T>(response) is { } payload)
            {
                completed(new ApiReply<T>(payload, request.responseCode));
                yield break;
            }

            var error = Read<ErrorData>(response)?.code;
            completed(new ApiReply<T>(null, request.responseCode, error ?? "connection"));
        }

        private static T Read<T>(string json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try { return JsonUtility.FromJson<T>(json); }
            catch (ArgumentException) { return null; }
        }

        [Serializable]
        private sealed class Credentials { public string login; public string password; }

        [Serializable]
        private sealed class StarterBoxRequest { public int expectedBoxes; }

        [Serializable]
        private sealed class ErrorData { public string code = null; }
    }
}
