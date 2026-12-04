using System;
using System.Collections;

namespace Perimeter
{
    internal sealed class LobbyController
    {
        private readonly IAccountApi accounts;
        private readonly IPresenceApi presence;
        private int sessionVersion;

        public LobbyController(IAccountApi accounts, IPresenceApi presence)
        {
            this.accounts = accounts;
            this.presence = presence;
        }

        public event Action Changed;
        public LobbyPage Page { get; private set; } = LobbyPage.Restoring;
        public AccountMode Mode { get; private set; }
        public bool Busy { get; private set; }
        public string Login { get; private set; }
        public string Error { get; private set; }
        public PresenceData Online { get; private set; }

        public IEnumerator Restore()
        {
            ApiReply<AccountData> reply = null;
            yield return accounts.Restore(result => reply = result);
            if (HasAccount(reply))
                SignIn(reply.Payload.login);
            else
                ShowGuest(reply.Status == 401 ? null : reply.Error ?? "connection");
        }

        public void SelectMode(AccountMode mode)
        {
            if (Page != LobbyPage.Guest || Busy || Mode == mode) return;
            Mode = mode;
            Error = null;
            Changed?.Invoke();
        }

        public IEnumerator Authenticate(string login, string password)
        {
            if (Page != LobbyPage.Guest || Busy) yield break;
            BeginRequest();

            ApiReply<AccountData> reply = null;
            yield return accounts.Authenticate(Mode, login, password, result => reply = result);
            if (HasAccount(reply))
                SignIn(reply.Payload.login);
            else
                FinishRequest(reply.Error ?? "connection");
        }

        public IEnumerator Logout()
        {
            if (Page != LobbyPage.Online || Busy) yield break;
            BeginRequest();

            ApiReply<LogoutData> reply = null;
            yield return accounts.Logout(result => reply = result);
            if (reply.Payload?.ok == true || reply.Status == 401)
                ShowGuest();
            else
                FinishRequest(reply.Error ?? "connection");
        }

        public IEnumerator RefreshOnline()
        {
            if (Page != LobbyPage.Online || Busy) yield break;
            var version = sessionVersion;

            ApiReply<PresenceData> reply = null;
            yield return presence.Heartbeat(result => reply = result);
            if (version != sessionVersion || Busy) yield break;

            if (reply.Status == 401)
            {
                ShowGuest("session_ended");
                yield break;
            }

            if (reply.Payload?.players != null)
            {
                Online = reply.Payload;
                FinishRequest(null);
            }
            else
            {
                FinishRequest("presence_offline");
            }
        }

        private void SignIn(string login)
        {
            sessionVersion++;
            Login = login;
            Online = null;
            Page = LobbyPage.Online;
            FinishRequest(null);
        }

        private void ShowGuest(string error = null)
        {
            sessionVersion++;
            Login = null;
            Online = null;
            Mode = AccountMode.Login;
            Page = LobbyPage.Guest;
            FinishRequest(error);
        }

        private void BeginRequest()
        {
            Busy = true;
            Error = null;
            Changed?.Invoke();
        }

        private void FinishRequest(string error)
        {
            Busy = false;
            Error = error;
            Changed?.Invoke();
        }

        private static bool HasAccount(ApiReply<AccountData> reply) => !string.IsNullOrEmpty(reply.Payload?.login);
    }
}
