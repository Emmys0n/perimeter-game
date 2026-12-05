using System;
using System.Collections;

namespace Perimeter
{
    internal enum RoomAction { Create, Join, Settings, Seat, Ready, Start, Leave }

    internal interface IRoomApi
    {
        IEnumerator Current(Action<ApiReply<RoomData>> completed);
        IEnumerator Execute(RoomCommand command, Action<ApiReply<RoomData>> completed);
    }

    [Serializable]
    internal sealed class RoomCommand
    {
        public RoomCommand(RoomAction action, string code = null)
        {
            Action = action;
            this.code = code;
        }

        public RoomAction Action { get; }
        public string code;
        public string mode;
        public string theme;
        public string corner;
        public string layoutPreference;
        public int seat;
        public bool ready;
    }

#pragma warning disable CS0649
    [Serializable]
    internal sealed class RoomData { public RoomSnapshot room; }

    [Serializable]
    internal sealed class RoomSnapshot
    {
        public string code;
        public string mode;
        public string theme;
        public string corner;
        public bool started;
        public int revision;
        public string layout;
        public int cellCount;
        public string rulesetVersion;
        public string layoutPreference;
        public int activeCount;
        public bool viewerIsHost;
        public int viewerSeat;
        public bool viewerReady;
        public string startBlocker;
        public RoomPlayer[] players;
        public RoomModeOption[] modes;
        public RoomChoice[] themes;
        public RoomChoice[] corners;
        public RoomChoice[] layouts;
    }

    [Serializable]
    internal sealed class RoomPlayer
    {
        public string login;
        public int seat;
        public bool ready;
        public bool active;
        public bool host;
    }

    [Serializable]
    internal sealed class RoomModeOption
    {
        public string id;
        public string name;
        public string notation;
        public int teamCount;
        public int teamSize;
        public int capacity;
    }

    [Serializable]
    internal sealed class RoomChoice
    {
        public string id;
        public string name;
    }
#pragma warning restore CS0649
}
