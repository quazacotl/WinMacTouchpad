using WinMacTouchpad.Input;

var checks = new (string Name, Action Run)[]
{
    (nameof(RespectEffectiveTouchpadState), RespectEffectiveTouchpadState),
    (nameof(SwipeExactlyOnce), SwipeExactlyOnce),
    (nameof(SwipeDownExactlyOnce), SwipeDownExactlyOnce),
    (nameof(TwoFingerSwipeOnlyInOverview), TwoFingerSwipeOnlyInOverview),
    (nameof(OverviewRejectsVerticalScroll), OverviewRejectsVerticalScroll),
    (nameof(OverviewSeparatesTwoAndFourFingers), OverviewSeparatesTwoAndFourFingers),
    (nameof(DismissingOverviewDoesNotSwitchSpacesMidSwipe), DismissingOverviewDoesNotSwitchSpacesMidSwipe),
    (nameof(RejectVerticalAndDiagonal), RejectVerticalAndDiagonal),
    (nameof(RejectFifthFinger), RejectFifthFinger),
    (nameof(RejectReplacement), RejectReplacement),
    (nameof(IgnoreUncertainContact), IgnoreUncertainContact),
    (nameof(JoinHybridParts), JoinHybridParts),
    (nameof(JoinLastPartialReport), JoinLastPartialReport),
    (nameof(KeepLiftAndIgnorePadding), KeepLiftAndIgnorePadding),
    (nameof(RejectDuplicateAndLostParts), RejectDuplicateAndLostParts),
    (nameof(RecoverReleaseAfterLostPart), RecoverReleaseAfterLostPart),
    (nameof(SeparateDevices), SeparateDevices)
};
foreach (var (name, check) in checks)
{
    check();
    Console.WriteLine($"PASS {name}");
}

static void RespectEffectiveTouchpadState()
{
    Equal(TouchpadState.Inactive, TouchpadStatus.Decode(0x0F), "touchpad enabled but suppressed by the mouse");
    Equal(TouchpadState.Inactive, TouchpadStatus.Decode(0x07), "touchpad switched off");
    Equal(TouchpadState.Inactive, TouchpadStatus.Decode(0), "no touchpad");
    Equal(TouchpadState.Active, TouchpadStatus.Decode(0x19), "touchpad active without a mouse");
    Equal(TouchpadState.Active, TouchpadStatus.Decode(0x1D), "touchpad configured to stay active with a mouse");
}

static void SwipeExactlyOnce()
{
    var swipe = new SwipeRecognizer();
    Equal(SwipeDirection.None, swipe.Read(Contacts(3)), "three-finger approach");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4)), "four-finger start");
    Equal(SwipeDirection.Left, swipe.Read(Contacts(4, dx: -0.15)), "left");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dx: -0.3)), "same swipe");
    Equal(SwipeDirection.None, swipe.Read(Contacts(2)), "some fingers lifted");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dx: 0.25)), "no rearm until all fingers lift");
    Equal(SwipeDirection.None, swipe.Read([]), "all fingers lifted");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4)), "new start");
    Equal(SwipeDirection.Right, swipe.Read(Contacts(4, dx: 0.15)), "right");
}

static void SwipeDownExactlyOnce()
{
    var swipe = new SwipeRecognizer();
    Equal(SwipeDirection.None, swipe.Read(Contacts(3)), "three-finger approach");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4)), "four-finger start");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dx: 0.02, dy: 0.09)), "short downward motion");
    var partial = Contacts(4, dy: 0.16);
    partial[0] = Contacts(4)[0];
    Equal(SwipeDirection.None, swipe.Read(partial), "one finger stays still");
    Equal(SwipeDirection.Down, swipe.Read(Contacts(4, dx: 0.04, dy: 0.15)), "dominant downward motion");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dy: 0.3)), "same downward swipe");
    Equal(SwipeDirection.None, swipe.Read(Contacts(2)), "some fingers lifted");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dy: 0.25)), "no downward rearm until all fingers lift");
    Equal(SwipeDirection.None, swipe.Read([]), "all fingers lifted");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4)), "new start");
    Equal(SwipeDirection.Down, swipe.Read(Contacts(4, dy: 0.15)), "another downward swipe");
}

static void TwoFingerSwipeOnlyInOverview()
{
    var swipe = new SwipeRecognizer();
    swipe.Read(Contacts(2));
    Equal(SwipeDirection.None, swipe.Read(Contacts(2, dx: 0.15)), "outside the overview");
    Equal(SwipeDirection.None, swipe.Read(Contacts(2, dx: 0.20), overviewOpen: true), "already touching when the overview opens");
    swipe.Read([], overviewOpen: true);
    swipe.Read(Contacts(2), overviewOpen: true);
    Equal(SwipeDirection.TwoFingerRight, swipe.Read(Contacts(2, dx: 0.15), overviewOpen: true), "right");
    Equal(SwipeDirection.None, swipe.Read(Contacts(2, dx: 0.25), overviewOpen: true), "same swipe");
    swipe.Read([], overviewOpen: true);
    swipe.Read(Contacts(2), overviewOpen: true);
    Equal(SwipeDirection.TwoFingerLeft, swipe.Read(Contacts(2, dx: -0.15), overviewOpen: true), "left");
}

static void OverviewRejectsVerticalScroll()
{
    var swipe = new SwipeRecognizer();
    swipe.Read(Contacts(2), overviewOpen: true);
    Equal(SwipeDirection.None, swipe.Read(Contacts(2, dy: 0.15), overviewOpen: true), "scroll down");
    Equal(SwipeDirection.None, swipe.Read(Contacts(2, dx: -0.25, dy: 0.15), overviewOpen: true), "scroll curves sideways");
}

static void OverviewSeparatesTwoAndFourFingers()
{
    var swipe = new SwipeRecognizer();
    swipe.Read(Contacts(2), overviewOpen: true);
    swipe.Read(Contacts(4), overviewOpen: true);
    Equal(SwipeDirection.Down, swipe.Read(Contacts(4, dy: 0.15), overviewOpen: true), "four fingers close the overview");
    swipe.Read([], overviewOpen: true);
    swipe.Read(Contacts(4), overviewOpen: true);
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dx: 0.15), overviewOpen: true), "four fingers do not navigate horizontally");
    swipe.Read(Contacts(2, dx: 0.15), overviewOpen: true);
    Equal(SwipeDirection.None, swipe.Read(Contacts(2, dx: 0.30), overviewOpen: true), "lifting two fingers does not create a swipe");
}

static void DismissingOverviewDoesNotSwitchSpacesMidSwipe()
{
    var swipe = new SwipeRecognizer();
    swipe.Read(Contacts(4), overviewOpen: true);
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dx: 0.06), overviewOpen: true), "movement below threshold");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dx: 0.15)), "overview closed without lifting fingers");
    swipe.Read([]);
    swipe.Read(Contacts(4));
    Equal(SwipeDirection.Right, swipe.Read(Contacts(4, dx: 0.15)), "new gesture outside the overview");
}

static void RejectVerticalAndDiagonal()
{
    foreach (var (dx, dy) in new[] { (0.0, -0.15), (0.15, 0.15), (-0.15, 0.15) })
    {
        var swipe = new SwipeRecognizer();
        swipe.Read(Contacts(4));
        Equal(SwipeDirection.None, swipe.Read(Contacts(4, dx, dy)), "up or diagonal");
        Equal(SwipeDirection.None, swipe.Read(Contacts(4, dx: 0.3)), "axis already rejected");
    }
}

static void RejectFifthFinger()
{
    var swipe = new SwipeRecognizer();
    swipe.Read(Contacts(4));
    Equal(SwipeDirection.None, swipe.Read(Contacts(5, dx: -0.15)), "five fingers");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dx: -0.3)), "reducing to four cannot trigger");
}

static void RejectReplacement()
{
    var swipe = new SwipeRecognizer();
    swipe.Read(Contacts(4));
    var replacement = Contacts(4, dx: 0.15);
    replacement[0] = replacement[0] with { Id = 7 };
    Equal(SwipeDirection.None, swipe.Read(replacement), "same count with a replacement contact");
}

static void IgnoreUncertainContact()
{
    var swipe = new SwipeRecognizer();
    var contacts = Contacts(4);
    contacts[0] = contacts[0] with { IsConfident = false };
    swipe.Read(contacts);
    contacts = Contacts(4, dx: 0.15);
    contacts[0] = contacts[0] with { IsConfident = false };
    Equal(SwipeDirection.None, swipe.Read(contacts), "three fingers and a palm");
}

static void JoinHybridParts()
{
    var assembler = new TouchFrameAssembler();
    var contacts = Contacts(4);
    Equal(FrameResult.Pending, assembler.Read(4, 25, contacts.AsSpan(0, 2)), "first hybrid report");
    Equal(FrameResult.Complete, assembler.Read(0, 25, contacts.AsSpan(2)), "last hybrid report");
    Equal(3u, assembler.Contacts[3].Id, "last contact");
}

static void JoinLastPartialReport()
{
    var assembler = new TouchFrameAssembler();
    var contacts = Contacts(5);
    Equal(FrameResult.Pending, assembler.Read(5, 28, contacts.AsSpan(0, 2)), "first hybrid report");
    Equal(FrameResult.Pending, assembler.Read(0, 28, contacts.AsSpan(2, 2)), "next hybrid report");
    Equal(1, assembler.RemainingFor(28), "only one valid slot in the last report");
    Equal(0, assembler.RemainingFor(29), "different frame time is not a continuation");
    Equal(FrameResult.Complete, assembler.Read(0, 28, contacts.AsSpan(4)), "last short report");
    Equal(4u, assembler.Contacts[4].Id, "fifth contact decoded");
}

static void KeepLiftAndIgnorePadding()
{
    var assembler = new TouchFrameAssembler();
    var contacts = Contacts(3);
    contacts[1] = contacts[1] with { IsDown = false };
    contacts[2] = contacts[0]; // A blank HID slot can have the same default ID as a valid contact.
    Equal(FrameResult.Complete, assembler.Read(2, 33, contacts), "complete with a lift");
    Equal(2, assembler.Contacts.Length, "padding excluded");
    Equal(false, assembler.Contacts[1].IsDown, "lift retained");
    Equal(FrameResult.Complete, assembler.Read(0, 34, [contacts[1]]), "empty report");
    Equal(0, assembler.Contacts.Length, "all lifted");
}

static void RejectDuplicateAndLostParts()
{
    var assembler = new TouchFrameAssembler();
    var contacts = Contacts(4);
    assembler.Read(4, 10, contacts.AsSpan(0, 2));
    Equal(FrameResult.Invalid, assembler.Read(0, 10, contacts.AsSpan(0, 2)), "duplicate IDs");
    assembler.Read(4, 20, contacts.AsSpan(0, 2));
    Equal(FrameResult.Invalid, assembler.Read(0, 22, contacts.AsSpan(2)), "lost continuation");
    Equal(FrameResult.Invalid, assembler.Read(0, 23, contacts.AsSpan(2)), "orphan continuation is not a lift");
    Equal(FrameResult.Complete, assembler.Read(4, 24, contacts), "next complete frame");
}

static void RecoverReleaseAfterLostPart()
{
    var assembler = new TouchFrameAssembler();
    var contacts = Contacts(4);
    assembler.Read(4, 37, contacts.AsSpan(0, 2));
    var releases = contacts.Select(contact => contact with { IsDown = false }).ToArray();
    Equal(FrameResult.InterruptedAndComplete, assembler.Read(4, 38, releases), "replacement release frame");
    Equal(4, assembler.Contacts.Length, "all releases preserved");
    foreach (var contact in assembler.Contacts)
        Equal(false, contact.IsDown, "release should reach the recognizer");
}

static void SeparateDevices()
{
    var left = new SwipeRecognizer();
    var right = new SwipeRecognizer();
    left.Read(Contacts(4));
    Equal(SwipeDirection.None, right.Read(Contacts(4, dx: 0.24)), "second device starts its own track");
    Equal(SwipeDirection.Left, left.Read(Contacts(4, dx: -0.15)), "first device still tracks");
    Equal(SwipeDirection.Right, right.Read(Contacts(4, dx: 0.39)), "second device tracks its own direction");
}

static TouchContact[] Contacts(int count, double dx = 0, double dy = 0) =>
    Enumerable.Range(0, count)
        .Select(index => new TouchContact((uint)index, 0.35 + index * 0.05 + dx, 0.4 + dy, true, true))
        .ToArray();

static void Equal<T>(T expected, T actual, string context)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"{context}: expected {expected}, got {actual}");
}
