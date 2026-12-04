using System;

namespace Perimeter
{
    public interface IConnectionProbe
    {
        event Action<ConnectionProbeStatus> StatusChanged;
        void Send();
    }

    public enum ConnectionProbeState
    {
        Idle,
        Pending,
        Connected,
        Unavailable,
        Timeout,
        InvalidReply,
        Disconnected
    }

    public readonly struct ConnectionProbeStatus
    {
        public ConnectionProbeStatus(ConnectionProbeState state, DateTimeOffset? serverTime = null)
        {
            State = state;
            ServerTime = serverTime;
        }

        public ConnectionProbeState State { get; }
        public DateTimeOffset? ServerTime { get; }
    }
}
