using Perimeter.Server.Accounts;

namespace Perimeter.Server.Rooms;

internal interface IRoomStore
{
    RoomResult Current(CurrentAccount account);
    RoomResult Create(CurrentAccount account);
    RoomResult Join(CurrentAccount account, string code);
    RoomResult Apply(CurrentAccount account, string? expectedCode, Func<Room, string?> change, bool leaving = false);
}

internal sealed record RoomResult(RoomSnapshot? Room = null, string? Error = null);
