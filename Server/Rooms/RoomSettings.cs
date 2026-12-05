using Perimeter.Server.Matches;

namespace Perimeter.Server.Rooms;

internal sealed record RoomSettings(RoomMode Mode, string Theme, string Corner, string LayoutPreference, MatchOptions Economy);

internal sealed record RoomSettingsChange(string? Mode, string? Theme, string? Corner, string? LayoutPreference);
