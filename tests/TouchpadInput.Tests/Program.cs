using System.Globalization;
using WinMacTouchpad.Input;

var checks = new (string Name, Action Run)[]
{
    (nameof(RespectEffectiveTouchpadState), RespectEffectiveTouchpadState),
    (nameof(IgnoreDisabledWindowsGestureAssignments), IgnoreDisabledWindowsGestureAssignments),
    (nameof(ReportWindowsGestureConflictsAndUnknowns), ReportWindowsGestureConflictsAndUnknowns),
    (nameof(LocalizeGestureStatus), LocalizeGestureStatus),
    (nameof(SwipeExactlyOnce), SwipeExactlyOnce),
    (nameof(SwipeDownExactlyOnce), SwipeDownExactlyOnce),
    (nameof(SwipeUpExactlyOnce), SwipeUpExactlyOnce),
    (nameof(TwoFingerSwipeOnlyInOverview), TwoFingerSwipeOnlyInOverview),
    (nameof(OverviewRejectsVerticalScroll), OverviewRejectsVerticalScroll),
    (nameof(OverviewSeparatesTwoAndFourFingers), OverviewSeparatesTwoAndFourFingers),
    (nameof(DismissingOverviewDoesNotSwitchSpacesMidSwipe), DismissingOverviewDoesNotSwitchSpacesMidSwipe),
    (nameof(ThreeFingersDragUntilLift), ThreeFingersDragUntilLift),
    (nameof(FourFingerSwipePreemptsDrag), FourFingerSwipePreemptsDrag),
    (nameof(SpaceSlideWaitsForReleaseAndCanReverse), SpaceSlideWaitsForReleaseAndCanReverse),
    (nameof(ManualSwipeSwitchesAtThreshold), ManualSwipeSwitchesAtThreshold),
    (nameof(SpaceSlideRejectsReplacementOnFirstLift), SpaceSlideRejectsReplacementOnFirstLift),
    (nameof(SpacePreviewCanTurnIntoOverview), SpacePreviewCanTurnIntoOverview),
    (nameof(DragCancellationDoesNotStartASwipe), DragCancellationDoesNotStartASwipe),
    (nameof(DragRejectsOverviewAndUncertainContacts), DragRejectsOverviewAndUncertainContacts),
    (nameof(RejectDiagonal), RejectDiagonal),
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

static void IgnoreDisabledWindowsGestureAssignments()
{
    var status = WindowsGestureSettings.Inspect(name => name switch
    {
        "ThreeFingerSlideEnabled" or "FourFingerSlideEnabled" => 0,
        "FourFingerUp" or "FourFingerDown" => 2,
        _ => null
    });
    Equal(0, status.Conflicts.Count, "old swipe mappings do not conflict when the group is disabled");
    Equal(0, status.Unverified.Count, "disabled groups need no per-direction values");
}

static void ReportWindowsGestureConflictsAndUnknowns()
{
    var previous = CultureInfo.CurrentUICulture;
    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ru-RU");
    var status = WindowsGestureSettings.Inspect(name => name switch
    {
        "ThreeFingerSlideEnabled" => 2,
        "FourFingerSlideEnabled" => 0xffff,
        "FourFingerLeft" => 0,
        "FourFingerRight" => int.MaxValue,
        "FourFingerUp" => 2,
        "ThreeFingerTapEnabled" => 1,
        _ => null
    });
    Equal("свайпы тремя пальцами", string.Join(", ", status.Conflicts), "active Windows presets are listed");
    Equal("свайпы четырьмя пальцами →↑↓", string.Join(", ", status.Unverified),
        "custom assignments and missing values require verification");
    var unknown = WindowsGestureSettings.Inspect(_ => null);
    Equal(0, unknown.Conflicts.Count, "missing settings do not produce false conflicts");
    Equal(2, unknown.Unverified.Count, "missing settings do not claim that Windows gestures are disabled");
    CultureInfo.CurrentUICulture = previous;
}

static void LocalizeGestureStatus()
{
    var previous = CultureInfo.CurrentUICulture;
    try
    {
        foreach (var culture in new[] { "en-US", "de-DE", "ru-RU" })
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var status = WindowsGestureSettings.Inspect(_ => 1);
            Equal(culture == "ru-RU" ? "свайпы тремя пальцами" : "three-finger swipes",
                status.Conflicts[0], $"three-finger label for {culture}");
            Equal(culture == "ru-RU" ? "свайпы четырьмя пальцами" : "four-finger swipes",
                status.Conflicts[1], $"four-finger label for {culture}");
        }
    }
    finally
    {
        CultureInfo.CurrentUICulture = previous;
    }
}

static void SwipeExactlyOnce()
{
    var swipe = new SwipeRecognizer();
    Equal(SwipeDirection.None, swipe.Read(Contacts(3)), "three-finger approach");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4)), "four-finger start");
    swipe.Read(Contacts(4, dx: -0.15));
    Equal(SwipeDirection.Left, swipe.Space.Direction, "left preview");
    swipe.Read(Contacts(4, dx: -0.3));
    Equal(SpaceSwipePhase.Preview, swipe.Space.Phase, "same swipe");
    swipe.Read(Contacts(2));
    Equal(SpaceSwipePhase.Commit, swipe.Space.Phase, "some fingers lifted");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dx: 0.25)), "no rearm until all fingers lift");
    Equal(SpaceSwipePhase.None, swipe.Space.Phase, "no second commit before full lift");
    Equal(SwipeDirection.None, swipe.Read([]), "all fingers lifted");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4)), "new start");
    swipe.Read(Contacts(4, dx: 0.15));
    swipe.Read([]);
    Equal(SwipeDirection.Right, swipe.Space.Direction, "right commit");
}

static void SwipeDownExactlyOnce()
{
    var swipe = new SwipeRecognizer();
    Equal(SwipeDirection.None, swipe.Read(Contacts(3)), "three-finger approach");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4)), "four-finger start");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dx: 0.02, dy: 0.06)), "short downward motion");
    var partial = Contacts(4, dy: 0.16);
    partial[0] = Contacts(4)[0];
    Equal(SwipeDirection.None, swipe.Read(partial), "one finger stays still");
    Equal(SwipeDirection.Down, swipe.Read(Contacts(4, dx: 0.04, dy: 0.08)), "dominant downward motion opens early");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dy: 0.3)), "same downward swipe");
    Equal(SwipeDirection.None, swipe.Read(Contacts(2)), "some fingers lifted");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dy: 0.25)), "no downward rearm until all fingers lift");
    Equal(SwipeDirection.None, swipe.Read([]), "all fingers lifted");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4)), "new start");
    Equal(SwipeDirection.Down, swipe.Read(Contacts(4, dy: 0.15)), "another downward swipe");
}

static void SwipeUpExactlyOnce()
{
    var swipe = new SwipeRecognizer();
    Equal(SwipeDirection.None, swipe.Read(Contacts(3)), "three-finger approach");
    Equal(SwipeDirection.None, swipe.Read(Contacts(3, dy: -0.15)), "three fingers do not open Task View");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4)), "four-finger start");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dy: -0.06)), "short upward motion");
    var partial = Contacts(4, dy: -0.15);
    partial[0] = Contacts(4)[0];
    Equal(SwipeDirection.None, swipe.Read(partial), "one finger stays still");
    Equal(SwipeDirection.Up, swipe.Read(Contacts(4, dx: 0.02, dy: -0.08)), "dominant upward motion opens early");
    Equal(SpaceSwipePhase.None, swipe.Space.Phase, "up does not switch spaces");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dy: -0.25)), "same upward swipe");
    Equal(SwipeDirection.None, swipe.Read(Contacts(3, dy: -0.25)), "some fingers lifted");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dy: -0.3)), "no rearm until all fingers lift");
    Equal(SwipeDirection.None, swipe.Read([]), "all fingers lifted");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4), overviewOpen: true), "four fingers in App Exposé");
    Equal(SwipeDirection.Up, swipe.Read(Contacts(4, dy: -0.15), overviewOpen: true), "up works from App Exposé");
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
    Equal(SpaceSwipePhase.None, swipe.Space.Phase, "closing the overview does not cause a preview");
    swipe.Read([]);
    swipe.Read(Contacts(4));
    swipe.Read(Contacts(4, dx: 0.15));
    swipe.Read([]);
    Equal(SpaceSwipePhase.Commit, swipe.Space.Phase, "new gesture outside the overview");
}

static void ThreeFingersDragUntilLift()
{
    var gestures = new TouchpadGestures();
    Equal(DragPhase.None, gestures.Read(Contacts(3), 65000).Drag.Phase, "touchdown does not click");
    Equal(DragPhase.None, gestures.Read(Contacts(3, dx: 0.02), 65400).Drag.Phase, "give the fourth finger time to land");
    Equal(DragPhase.None, gestures.Read(Contacts(3), 200).Drag.Phase, "stationary fingers do not click after scan counter wraps");
    var start = gestures.Read(Contacts(3, dx: 0.04, dy: -0.02).Reverse().ToArray(), 350).Drag;
    Equal(new DragUpdate(DragPhase.Start, 0.04, -0.02), Rounded(start), "start at the original pointer and move with the fingers");
    var move = gestures.Read(Contacts(3, dx: 0.06, dy: -0.03), 450).Drag;
    Equal(new DragUpdate(DragPhase.Move, 0.02, -0.01), Rounded(move), "next movement is relative to the previous frame");
    Equal(DragPhase.End, gestures.Read(Contacts(2), 550).Drag.Phase, "first lift drops");
    Equal(DragPhase.None, gestures.Read(Contacts(3, dx: 0.10), 1500).Drag.Phase, "cannot start again until all fingers lift");
    gestures.Read([], 1600);
    gestures.Read(Contacts(3), 1700);
    Equal(DragPhase.Start, gestures.Read(Contacts(3, dy: 0.05), 2500).Drag.Phase, "a new drag can start");

    static DragUpdate Rounded(DragUpdate update) => new(update.Phase, Math.Round(update.Dx, 5), Math.Round(update.Dy, 5));
}

static void FourFingerSwipePreemptsDrag()
{
    var gestures = new TouchpadGestures();
    gestures.Read(Contacts(3), 100);
    gestures.Read(Contacts(3, dx: -0.05), 400);
    Equal(DragPhase.None, gestures.Read(Contacts(4), 500).Drag.Phase, "fourth finger arrives before a drag starts");
    var result = gestures.Read(Contacts(4, dx: -0.15), 700);
    Equal(SpaceSwipePhase.Preview, result.Space.Phase, "four-finger space swipe still works");
    Equal(DragPhase.None, result.Drag.Phase, "four fingers do not drag");
    Equal(SpaceSwipePhase.Commit, gestures.Read(Contacts(3), 800).Space.Phase, "first lift completes the switch");
    Equal(DragPhase.None, gestures.Read(Contacts(3, dx: 0.08), 1700).Drag.Phase, "lifting the fourth finger does not start a drag");
}

static void SpaceSlideWaitsForReleaseAndCanReverse()
{
    var gestures = new TouchpadGestures();
    gestures.Read(Contacts(4), 100);
    var preview = gestures.Read(Contacts(4, dx: 0.06), 250).Space;
    Equal(SpaceSwipePhase.Preview, preview.Phase, "short horizontal motion shows the neighbor");
    Equal(SwipeDirection.Right, preview.Direction, "preview follows the physical direction");
    var longer = gestures.Read(Contacts(4, dx: 0.15), 350);
    Equal(SpaceSwipePhase.Preview, longer.Space.Phase, "passing the threshold still only previews");
    Equal(SwipeDirection.None, longer.Swipe, "keep the current space under held fingers");
    Equal(true, longer.Space.Progress > preview.Progress, "space follows the fingers");
    var reversed = gestures.Read(Contacts(4, dx: 0.04), 450).Space;
    Equal(true, reversed.Progress < preview.Progress, "preview follows the return motion");
    var cancelled = gestures.Read([], 500).Space;
    Equal(SpaceSwipePhase.Cancel, cancelled.Phase, "short release cancels even after passing the threshold earlier");
    Equal(0d, cancelled.Progress, "only held contacts report preview progress");

    gestures.Read(Contacts(4), 600);
    gestures.Read(Contacts(4, dx: -0.13), 700);
    Equal(SpaceSwipePhase.Cancel, gestures.Invalidate().Space.Phase, "lost input cancels without switching");
    Equal(SpaceSwipePhase.None, gestures.Read(Contacts(4, dx: -0.17), 750).Space.Phase,
        "resumed contacts cannot restart the cancelled swipe");
    Equal(SpaceSwipePhase.None, gestures.Read([], 800).Space.Phase, "cancel occurs once");
}

static void ManualSwipeSwitchesAtThreshold()
{
    var gestures = new TouchpadGestures();
    gestures.Read(Contacts(4), 100, animateSpaces: false);
    var motion = gestures.Read(Contacts(4, dx: 0.13), 200, animateSpaces: false);
    Equal(SwipeDirection.Right, motion.Swipe, "manual sets switch before lift");
    Equal(SpaceSwipePhase.None, motion.Space.Phase, "manual sets do not animate");
    Equal(default, gestures.Read([], 300, animateSpaces: false), "lifting does not switch again");
}

static void SpaceSlideRejectsReplacementOnFirstLift()
{
    var gestures = new TouchpadGestures();
    gestures.Read(Contacts(4), 100);
    gestures.Read(Contacts(4, dx: 0.13), 200);
    var remaining = Contacts(3, dx: 0.13);
    remaining[2] = remaining[2] with { Id = 81 };
    Equal(SpaceSwipePhase.Cancel, gestures.Read(remaining, 300).Space.Phase, "a replacement is not a release");
    Equal(SpaceSwipePhase.None, gestures.Read([], 400).Space.Phase, "the rejected swipe cannot commit later");
}

static void SpacePreviewCanTurnIntoOverview()
{
    var gestures = new TouchpadGestures();
    gestures.Read(Contacts(4), 100);
    Equal(SpaceSwipePhase.Preview, gestures.Read(Contacts(4, dx: 0.04), 200).Space.Phase,
        "a slight horizontal movement begins the preview");
    var down = gestures.Read(Contacts(4, dx: 0.04, dy: 0.13), 300);
    Equal(SpaceSwipePhase.Cancel, down.Space.Phase, "a downward motion cancels the horizontal preview");
    Equal(SwipeDirection.Down, down.Swipe, "the downward motion can still open the overview");
}

static void DragCancellationDoesNotStartASwipe()
{
    var gestures = new TouchpadGestures();
    gestures.Read(Contacts(3), 100);
    Equal(DragPhase.Start, gestures.Read(Contacts(3, dx: 0.05), 900).Drag.Phase, "start drag");
    Equal(DragPhase.End, gestures.Read(Contacts(4), 1000).Drag.Phase, "fourth finger ends a running drag");
    Equal(SwipeDirection.None, gestures.Read(Contacts(4, dx: 0.15), 1100).Swipe, "running drag cannot turn into a swipe");
    gestures.Read([], 1200);
    gestures.Read(Contacts(3), 1300);
    Equal(DragPhase.Start, gestures.Read(Contacts(3, dx: 0.05), 2100).Drag.Phase, "next drag starts");
    Equal(DragPhase.End, gestures.Invalidate().Drag.Phase, "lost input releases the drag");
    Equal(DragPhase.None, gestures.Invalidate().Drag.Phase, "release occurs once");
    Equal(DragPhase.None, gestures.Read(Contacts(3, dx: 0.10), 3000).Drag.Phase, "lost input requires a full lift");
}

static void DragRejectsOverviewAndUncertainContacts()
{
    var gestures = new TouchpadGestures();
    gestures.Read(Contacts(3), 100, overviewOpen: true);
    Equal(DragPhase.None, gestures.Read(Contacts(3, dx: 0.07), 900).Drag.Phase, "closing the overview does not turn a touch into a drag");
    gestures.Read([], 1000);
    var palm = Contacts(3);
    palm[0] = palm[0] with { IsConfident = false };
    gestures.Read(palm, 1100);
    Equal(DragPhase.None, gestures.Read(Contacts(3, dx: 0.07), 2000).Drag.Phase, "uncertain touches cannot become a drag in the same contact sequence");
    gestures.Read([], 2100);
    gestures.Read(Contacts(3), 2200);
    var oneFingerMoved = Contacts(3);
    oneFingerMoved[0] = oneFingerMoved[0] with { X = 0.6 };
    Equal(DragPhase.None, gestures.Read(oneFingerMoved, 3000).Drag.Phase, "moving one finger does not start a drag");
    gestures.Read(Contacts(3, dx: 0.05), 3100);
    var replacement = Contacts(3, dx: 0.07);
    replacement[0] = replacement[0] with { Id = 7 };
    Equal(DragPhase.End, gestures.Read(replacement, 3200).Drag.Phase, "a replaced finger ends a running drag");
}

static void RejectDiagonal()
{
    foreach (var (dx, dy) in new[] { (0.15, -0.15), (0.15, 0.15), (-0.15, 0.15) })
    {
        var swipe = new SwipeRecognizer();
        swipe.Read(Contacts(4));
        Equal(SwipeDirection.None, swipe.Read(Contacts(4, dx, dy)), "diagonal");
        Equal(SwipeDirection.None, swipe.Read(Contacts(4, dx: 0.3)), "axis already rejected");
        Equal(SpaceSwipePhase.None, swipe.Space.Phase, "axis rejection prevents preview");
    }
}

static void RejectFifthFinger()
{
    var swipe = new SwipeRecognizer();
    swipe.Read(Contacts(4));
    Equal(SwipeDirection.None, swipe.Read(Contacts(5, dx: -0.15)), "five fingers");
    Equal(SwipeDirection.None, swipe.Read(Contacts(4, dx: -0.3)), "reducing to four cannot trigger");
    Equal(SpaceSwipePhase.None, swipe.Space.Phase, "five fingers cannot start a slide");
}

static void RejectReplacement()
{
    var swipe = new SwipeRecognizer();
    swipe.Read(Contacts(4));
    var replacement = Contacts(4, dx: 0.15);
    replacement[0] = replacement[0] with { Id = 7 };
    Equal(SwipeDirection.None, swipe.Read(replacement), "same count with a replacement contact");
    Equal(SpaceSwipePhase.None, swipe.Space.Phase, "replacement cannot start a slide");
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
    Equal(SpaceSwipePhase.None, swipe.Space.Phase, "uncertain contact prevents preview");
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
    left.Read(Contacts(4, dx: -0.15));
    right.Read(Contacts(4, dx: 0.39));
    Equal(SwipeDirection.Left, left.Space.Direction, "first device still tracks");
    Equal(SwipeDirection.Right, right.Space.Direction, "second device tracks its own direction");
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
