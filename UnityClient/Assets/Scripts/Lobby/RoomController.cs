using System;
using System.Collections;

namespace Perimeter
{
    internal sealed class RoomController
    {
        private readonly IRoomApi api;
        private string login;
        private int version;

        public RoomController(IRoomApi api) => this.api = api;

        public event Action Changed;
        public RoomSnapshot Current { get; private set; }
        public bool Busy { get; private set; }
        public bool Loaded { get; private set; }
        public bool Disconnected { get; private set; }
        public string Error { get; private set; }

        public void SetSession(string accountLogin)
        {
            if (login == accountLogin) return;
            login = accountLogin;
            version++;
            Current = null;
            Error = null;
            Busy = Loaded = Disconnected = false;
            Changed?.Invoke();
        }

        public void ClearError()
        {
            if (Error == null) return;
            Error = null;
            Changed?.Invoke();
        }

        public IEnumerator Refresh()
        {
            if (login == null || Busy) yield break;
            var requestVersion = version;
            ApiReply<RoomData> reply = null;
            yield return api.Current(result => reply = result);
            if (requestVersion != version) yield break;
            if (reply?.Payload == null)
            {
                if (!Disconnected)
                {
                    Disconnected = true;
                    Changed?.Invoke();
                }
                yield break;
            }

            var next = ReadRoom(reply.Payload);
            if (Loaded && !Disconnected && next?.code == Current?.code && next?.revision == Current?.revision)
                yield break;

            Loaded = true;
            Disconnected = false;
            if (next?.code != Current?.code || (Error == "match_changed" && next?.revision != Current?.revision))
                Error = null;
            Current = next;
            Changed?.Invoke();
        }

        public IEnumerator Execute(RoomCommand command)
        {
            if (login == null || Busy || !Loaded) yield break;
            Busy = true;
            Error = null;
            var requestVersion = ++version;
            try
            {
                Changed?.Invoke();
                ApiReply<RoomData> reply = null;
                yield return api.Execute(command, result => reply = result);
                if (requestVersion != version) yield break;
                if (reply?.Payload != null)
                {
                    Current = ReadRoom(reply.Payload);
                    Disconnected = false;
                }
                else
                {
                    Error = reply?.Error ?? "connection";
                }
            }
            finally
            {
                if (requestVersion == version)
                {
                    Busy = false;
                    Changed?.Invoke();
                }
            }
        }

        private static RoomSnapshot ReadRoom(RoomData reply)
        {
            var room = reply.room;
            if (string.IsNullOrEmpty(room?.code)) return null;

            // JsonUtility can create an empty object for a null game field.
            if (!room.started) room.game = null;
            return room;
        }
    }
}
