using Ithaca.Domain.Errors;
using Ithaca.Domain.Rooms;

namespace Ithaca.Tests.Rooms;

/// <summary>BE-33's pure rules (ADR-0044): the film the group is watching and running a room back.</summary>
public sealed class RoomNextStepsRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 20, 0, 0, TimeSpan.Zero);

    private static Room Decided(RoomMode mode = RoomMode.JustSwipe)
    {
        var room = Room.Create("POP-428", "Friday", mode, null, Now);
        room.Start();
        room.Decide(new RoomVerdict(RoomResultKind.Compromise, [Guid.NewGuid()]), [Guid.NewGuid()], [], Now).ShouldBeTrue();
        return room;
    }

    [Fact]
    public void Watch_OnlyOnADecidedRoom_AndOnlyAChangeCounts()
    {
        var lobby = Room.Create("POP-428", "Friday", RoomMode.JustSwipe, null, Now);
        Should.Throw<DomainException>(() => lobby.Watch(Guid.NewGuid()));

        var room = Decided();
        var film = Guid.NewGuid();
        room.Watch(film).ShouldBeTrue();
        room.Watch(film).ShouldBeFalse("the same film again changes nothing");
        room.Watch(Guid.NewGuid()).ShouldBeTrue("the host may change their mind");

        room.Close(Now);
        Should.Throw<DomainException>(() => room.Watch(film));
    }

    [Fact]
    public void Watch_IsCleared_ByAnExtend()
    {
        var room = Decided();
        room.Watch(Guid.NewGuid());

        room.Reopen().ShouldBeTrue();

        room.WatchingFilmId.ShouldBeNull();
    }

    [Fact]
    public void Watch_IsCleared_ByARefresh()
    {
        var room = Room.Create("POP-428", "Friday", RoomMode.Taste, null, Now);
        Guid[] members = [Guid.NewGuid()];
        room.Blend([new BlendPick(Guid.NewGuid(), 90, [])], members, Now).ShouldBeTrue();
        room.Watch(room.ResultRecommendations[0]);

        room.Refresh([new BlendPick(Guid.NewGuid(), 80, [])], members, Now).ShouldBeTrue();

        room.WatchingFilmId.ShouldBeNull();
    }

    [Fact]
    public void RunBack_IsANewLobby_WithTheSameNameAndMode_LinkedToTheOldRoom()
    {
        Should.Throw<DomainException>(() => Room.Create("POP-428", "Friday", RoomMode.Mood, null, Now).RunBack("ABC-123", Now));
        var room = Decided(RoomMode.Mood);

        var next = room.RunBack("ABC-123", Now);

        next.Code.ShouldBe("ABC-123");
        next.Name.ShouldBe("Friday");
        next.Mode.ShouldBe(RoomMode.Mood);
        next.Status.ShouldBe(RoomStatus.Lobby);
        next.PreviousRoomId.ShouldBe(room.Id);
        next.Id.ShouldNotBe(room.Id);
        room.Status.ShouldBe(RoomStatus.Result, "the old room keeps its result");
        room.Close(Now);
        Should.Throw<DomainException>(() => room.RunBack("ABC-124", Now));
    }
}
