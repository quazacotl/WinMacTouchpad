using System.Runtime.InteropServices;
using static WinMacTouchpad.Input.TouchpadNative;

namespace WinMacTouchpad.Input;

internal sealed class TouchpadDevice : IDisposable
{
    private const ushort ContactId = 0x51;
    private const ushort ContactCount = 0x54;
    private const ushort ScanTime = 0x56;
    private const ushort Tip = 0x42;
    private const ushort Confidence = 0x47;
    private const ushort X = 0x30;
    private const ushort Y = 0x31;

    private readonly Dictionary<byte, ContactSlot[]> reportSlots;
    private readonly ushort reportByteLength;
    private readonly ushort[] buttons;
    private readonly TouchFrameAssembler frames = new();
    private readonly SwipeRecognizer swipe = new();
    private nint preparsedData;

    private TouchpadDevice(nint preparsed, HidCaps capabilities, Dictionary<byte, ContactSlot[]> slots, int buttonCapacity)
    {
        preparsedData = preparsed;
        reportSlots = slots;
        reportByteLength = capabilities.InputReportByteLength;
        buttons = new ushort[buttonCapacity];
    }

    internal bool HasSeenFourContacts { get; private set; }

    internal static TouchpadDevice? TryCreate(nint device)
    {
        uint size = 0;
        if (GetRawInputDeviceInfoW(device, RidiPreparsedData, 0, ref size) != 0 || size is 0 or > 1_048_576)
            return null;

        var preparsed = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetRawInputDeviceInfoW(device, RidiPreparsedData, preparsed, ref size) is 0 or uint.MaxValue ||
                HidP_GetCaps(preparsed, out var capabilities) != HidSuccess ||
                capabilities.UsagePage != Digitizers || capabilities.Usage != Touchpad ||
                capabilities.InputReportByteLength == 0 || capabilities.NumberInputValueCaps == 0)
                return null;

            var count = capabilities.NumberInputValueCaps;
            var valueCaps = new HidValueCaps[count];
            if (HidP_GetValueCaps(InputReport, valueCaps, ref count, preparsed) != HidSuccess)
                return null;

            var slots = GetReportSlots(valueCaps[..count]);
            var buttonCapacity = HidP_MaxUsageListLength(InputReport, Digitizers, preparsed);
            if (slots.Count == 0 || buttonCapacity is 0 or > ushort.MaxValue)
                return null;

            var result = new TouchpadDevice(preparsed, capabilities, slots, (int)buttonCapacity);
            preparsed = 0;
            return result;
        }
        finally
        {
            if (preparsed != 0)
                Marshal.FreeHGlobal(preparsed);
        }
    }

    internal SwipeDirection Read(nint report, uint length, bool overviewOpen)
    {
        if (length != reportByteLength)
        {
            Invalidate();
            return SwipeDirection.None;
        }

        if (!reportSlots.TryGetValue(Marshal.ReadByte(report), out var slots))
            return SwipeDirection.None;

        if (!TryReadValue(Digitizers, 0, ContactCount, report, out var count) ||
            !TryReadValue(Digitizers, 0, ScanTime, report, out var scanTime))
        {
            Invalidate();
            return SwipeDirection.None;
        }

        Span<TouchContact> contacts = stackalloc TouchContact[TouchFrameAssembler.MaximumContacts];
        // Padding after the last contact of a parallel or hybrid report is undefined.
        var remaining = count > 0 ? count : (uint)frames.RemainingFor(scanTime);
        var slotCount = remaining > 0 ? (int)Math.Min(remaining, (uint)slots.Length) : slots.Length;
        for (var index = 0; index < slotCount; index++)
        {
            var slot = slots[index];
            uint buttonCount = (uint)buttons.Length;
            if (HidP_GetUsages(InputReport, Digitizers, slot.Collection, buttons, ref buttonCount,
                    preparsedData, report, reportByteLength) != HidSuccess ||
                !TryReadValue(Digitizers, slot.Collection, ContactId, report, out var id))
            {
                Invalidate();
                return SwipeDirection.None;
            }

            var activeButtons = buttons.AsSpan(0, (int)buttonCount);
            var down = activeButtons.Contains(Tip);
            var confident = activeButtons.Contains(Confidence);
            if (!down || !confident)
            {
                contacts[index] = new(id, 0, 0, down, confident);
                continue;
            }

            if (!TryReadValue(GenericDesktop, slot.Collection, X, report, out var x) ||
                !TryReadValue(GenericDesktop, slot.Collection, Y, report, out var y) ||
                !slot.Horizontal.TryNormalize(x, out var normalizedX) ||
                !slot.Vertical.TryNormalize(y, out var normalizedY))
            {
                Invalidate();
                return SwipeDirection.None;
            }

            contacts[index] = new(id, normalizedX, normalizedY, down, confident);
        }

        var status = frames.Read(count, scanTime, contacts[..slotCount]);
        if (status is FrameResult.Invalid or FrameResult.InterruptedAndComplete)
            swipe.Invalidate();

        if (status is FrameResult.Invalid or FrameResult.Pending)
            return SwipeDirection.None;

        if (!HasSeenFourContacts)
        {
            var down = 0;
            foreach (var contact in frames.Contacts)
            {
                if (contact.IsDown && contact.IsConfident)
                    down++;
            }

            HasSeenFourContacts = down == 4;
        }

        return swipe.Read(frames.Contacts, overviewOpen);
    }

    private void Invalidate()
    {
        frames.Discard();
        swipe.Invalidate();
    }

    private bool TryReadValue(ushort page, ushort collection, ushort usage, nint report, out uint value) =>
        HidP_GetUsageValue(InputReport, page, collection, usage, out value,
            preparsedData, report, reportByteLength) == HidSuccess;

    private static Dictionary<byte, ContactSlot[]> GetReportSlots(HidValueCaps[] valueCaps)
    {
        var result = new Dictionary<byte, ContactSlot[]>();
        foreach (var values in valueCaps.GroupBy(cap => cap.ReportId))
        {
            var topLevel = values.Where(cap => cap.LinkCollection == 0).ToArray();
            if (!topLevel.Any(cap => cap.HasUsage(Digitizers, ContactCount)) ||
                !topLevel.Any(cap => cap.HasUsage(Digitizers, ScanTime)))
                continue;

            var slots = new List<ContactSlot>();
            // Link collection indices follow the order of the finger collections in the descriptor.
            foreach (var finger in values.Where(cap => cap.LinkCollection != 0)
                         .GroupBy(cap => cap.LinkCollection).OrderBy(finger => finger.Key))
            {
                if (!finger.Any(cap => cap.HasUsage(Digitizers, ContactId)))
                    continue;

                var horizontal = Coordinate.From(finger.FirstOrDefault(cap => cap.HasUsage(GenericDesktop, X)));
                var vertical = Coordinate.From(finger.FirstOrDefault(cap => cap.HasUsage(GenericDesktop, Y)));
                if (horizontal is not { } x || vertical is not { } y)
                {
                    slots.Clear();
                    break;
                }

                slots.Add(new(finger.Key, x, y));
            }

            if (slots.Count is > 0 and <= TouchFrameAssembler.MaximumContacts)
                result.Add(values.Key, slots.ToArray());
        }
        return result;
    }

    public void Dispose()
    {
        if (preparsedData == 0)
            return;

        Marshal.FreeHGlobal(preparsedData);
        preparsedData = 0;
    }

    private readonly record struct ContactSlot(ushort Collection, Coordinate Horizontal, Coordinate Vertical);

    private readonly record struct Coordinate(int Minimum, int Maximum, int BitSize)
    {
        internal static Coordinate? From(HidValueCaps caps) =>
            caps.LogicalMin < caps.LogicalMax && caps.BitSize is > 0 and <= 32
                ? new(caps.LogicalMin, caps.LogicalMax, caps.BitSize)
                : null;

        internal bool TryNormalize(uint raw, out double normalized)
        {
            long value = raw;
            if (Minimum < 0 && (raw & (1u << (BitSize - 1))) != 0)
                value -= 1L << BitSize;

            normalized = (value - Minimum) / ((double)Maximum - Minimum);
            return normalized is >= 0 and <= 1;
        }
    }
}
