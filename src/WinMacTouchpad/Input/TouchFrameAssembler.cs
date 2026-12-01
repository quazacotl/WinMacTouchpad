namespace WinMacTouchpad.Input;

internal enum FrameResult { Pending, Complete, InterruptedAndComplete, Invalid }

internal sealed class TouchFrameAssembler
{
    // Windows Precision Touchpads can report at most five contacts per frame.
    internal const int MaximumContacts = 5;

    private readonly TouchContact[] contacts = new TouchContact[MaximumContacts];
    private int expected;
    private int received;
    private uint frameScanTime;
    private bool hasScanTime;

    internal ReadOnlySpan<TouchContact> Contacts => contacts.AsSpan(0, received);

    internal int RemainingFor(uint scanTime) =>
        expected > 0 && scanTime == frameScanTime ? expected - received : 0;

    internal FrameResult Read(uint count, uint scanTime, ReadOnlySpan<TouchContact> report)
    {
        if (count > MaximumContacts || report.IsEmpty)
            return Discard();

        var interrupted = expected > 0 && (count > 0 || scanTime != frameScanTime);
        if (interrupted)
            Discard();

        if (count > 0)
        {
            expected = (int)count;
            received = 0;
        }
        else if (expected == 0)
        {
            // A zero-count report outside a pending frame must be a new empty frame.
            if (interrupted || (hasScanTime && scanTime == frameScanTime))
                return Discard();

            foreach (var contact in report)
            {
                if (contact.IsDown)
                    return Discard(); // A continuation arrived without its first report.
            }

            received = 0;
            frameScanTime = scanTime;
            hasScanTime = true;
            return FrameResult.Complete;
        }

        frameScanTime = scanTime;
        hasScanTime = true;
        foreach (var contact in report[..Math.Min(expected - received, report.Length)])
        {
            foreach (var previous in Contacts)
            {
                if (previous.Id == contact.Id)
                    return Discard();
            }

            contacts[received++] = contact;
        }

        if (received != expected)
            return interrupted ? FrameResult.Invalid : FrameResult.Pending;

        expected = 0;
        return interrupted ? FrameResult.InterruptedAndComplete : FrameResult.Complete;
    }

    internal FrameResult Discard()
    {
        expected = received = 0;
        return FrameResult.Invalid;
    }
}
