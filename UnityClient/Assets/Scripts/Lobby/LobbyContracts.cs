using System;
using System.Collections;

namespace Perimeter
{
    internal enum AccountMode { Login, Register }
    internal enum LobbyPage { Restoring, Guest, Online }

    internal interface IAccountApi
    {
        IEnumerator Restore(Action<ApiReply<AccountData>> completed);
        IEnumerator Authenticate(AccountMode mode, string login, string password, Action<ApiReply<AccountData>> completed);
        IEnumerator Logout(Action<ApiReply<LogoutData>> completed);
    }

    internal interface IPresenceApi
    {
        IEnumerator Heartbeat(Action<ApiReply<PresenceData>> completed);
    }

    internal sealed class ApiReply<T> where T : class
    {
        public ApiReply(T payload, long status, string error = null)
        {
            Payload = payload;
            Status = status;
            Error = error;
        }

        public T Payload { get; }
        public long Status { get; }
        public string Error { get; }
    }

    // The wire fields are filled by Unity's JSON serializer.
#pragma warning disable CS0649
    [Serializable]
    internal sealed class AccountData { public string login; }

    [Serializable]
    internal sealed class LogoutData { public bool ok; }

    [Serializable]
    internal sealed class PresenceData
    {
        public OnlineUserData[] players;
        public int count;
    }

    [Serializable]
    internal sealed class OnlineUserData
    {
        public string login;
        public string status;
    }
#pragma warning restore CS0649
}
