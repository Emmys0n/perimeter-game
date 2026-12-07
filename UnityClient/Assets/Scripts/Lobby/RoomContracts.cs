using System;
using System.Collections;

namespace Perimeter
{
    internal enum RoomAction { Create, Join, Settings, Economy, Seat, Ready, Start, Move, Trade, Chat, Leave }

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
        public int startingCash;
        public int lapBonus;
        public int roundLimit;
        public int jailFee;
        public int debtGraceRounds;
        public int boardFee;
        public int rouletteStake;
        public int expectedRevision;
        public string gameAction;
        public int position;
        public string tradeAction;
        public string message;
        public int tradeId;
        public int targetSeat;
        public RoomTradeSide offer;
        public RoomTradeSide request;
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
        public int exactStartBonus;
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
        public RoomEconomy economy;
        public RoomGame game;
    }

    [Serializable]
    internal sealed class RoomEconomy
    {
        public int startingCash;
        public int lapBonus;
        public int roundLimit;
        public int jailFee;
        public int debtGraceRounds;
        public int boardFee;
        public int rouletteStake;
    }

    [Serializable]
    internal sealed class RoomGame
    {
        public int round;
        public int turnSeat;
        public int actionSeat;
        public string phase;
        public bool bonusRoll;
        public RoomDice lastRoll;
        public int lastRollSeat;
        public RoomMatchEvent lastEvent;
        public RoomMatchEvent[] recentEvents;
        public RoomProperty[] properties;
        public RoomMatchPlayer[] players;
        public int[] winners;
        public int jackpot;
        public long startedAt;
        public long finishedAt;
        public int rollNumber;
        public bool afterJailMove;
        public RoomAuction auction;
        public int paymentAmount;
        public string paymentTitle;
        public int paymentRecipientSeat;
        public RoomPendingEvent pendingEvent;
        public RoomTrade[] trades;
    }

    [Serializable]
    internal sealed class RoomPendingEvent
    {
        public string kind;
        public string title;
        public int amount;
        public int destination;
        public int steps;
    }

    [Serializable]
    internal sealed class RoomTradeSide
    {
        public int cash;
        public int[] properties;
    }

    [Serializable]
    internal sealed class RoomTrade
    {
        public int id;
        public int fromSeat;
        public int toSeat;
        public RoomTradeSide offer;
        public RoomTradeSide request;
    }

    [Serializable]
    internal sealed class RoomDice { public int first; public int second; }

    [Serializable]
    internal sealed class RoomMatchEvent
    {
        public int recipientSeat;
        public string kind;
        public int seat;
        public int position;
        public int amount;
        public string title;
        public RoomDice dice;
        public bool extraRoll;
        public int steps;
    }

    [Serializable]
    internal sealed class RoomProperty
    {
        public int position;
        public int seat;
        public bool mortgaged;
        public int level;
        public bool hasRent;
        public int rent;
        public bool diceRent;
        public string branchBuildBlocker;
        public int branchSalePrice;
        public bool tradeBlocked;
    }

    [Serializable]
    internal sealed class RoomAuction
    {
        public int position;
        public int bidderSeat;
        public int highestSeat;
        public int highestBid;
        public int nextBid;
    }

    [Serializable]
    internal sealed class RoomMatchPlayer
    {
        public int seat;
        public int team;
        public int position;
        public int balance;
        public bool eliminated;
        public bool jailed;
        public int jailAttempts;
        public bool hasReleaseRoll;
        public bool waitingForJailPayment;
        public int debt;
        public int debtDueRound;
        public int turnsToSkip;
        public CosmeticSelection skins;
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
