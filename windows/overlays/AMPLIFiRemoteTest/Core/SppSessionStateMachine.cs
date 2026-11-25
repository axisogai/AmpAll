using System.Text;

namespace AMPLIFiRemoteTest.Core;

/// <summary>
/// Passive RobustSerial probe. It adopts the live peer counters on the first valid
/// inbound frame, matching the Android syncToPeer/onRsmcFrame behavior. It never
/// sends application payloads.
/// </summary>
public sealed class SppSessionStateMachine
{
    private enum Stage { SendIapOk, WaitBeforeStart, WaitBeforeRobust, Connected, Stopped }

    private Stage _stage = Stage.SendIapOk;
    private int _ticksRemaining;
    private bool _synced;
    // The passive probe never sends application payloads, so TX seq stays at zero.
    private byte _rxSequence;

    // "Connected" is deliberately true only after the peer counters were adopted.
    public bool IsConnected => _stage == Stage.Connected && _synced;
    public bool IsSynced => _synced;
    public byte NextReceiveSequence => _rxSequence;
    public byte ReceiveWindowEnd => unchecked((byte)(_rxSequence + 8));
    public byte RemoteCumulativeAck { get; private set; }
    public byte RemoteReceiveWindowEnd { get; private set; }

    public byte[]? Tick()
    {
        switch (_stage)
        {
            case Stage.SendIapOk:
                _stage = Stage.WaitBeforeStart;
                _ticksRemaining = 5;
                return Encoding.ASCII.GetBytes("IAP x OK");

            case Stage.WaitBeforeStart:
                if (--_ticksRemaining <= 0)
                {
                    _stage = Stage.WaitBeforeRobust;
                    _ticksRemaining = 5;
                    return Encoding.ASCII.GetBytes("IAP x START");
                }
                return null;

            case Stage.WaitBeforeRobust:
                if (--_ticksRemaining <= 0)
                {
                    _stage = Stage.Connected;
                    return BuildControlFrame();
                }
                return null;

            case Stage.Connected:
                return BuildControlFrame();

            default:
                return null;
        }
    }

    /// <summary>
    /// Mirrors Android syncToPeer: before synchronization, adopt the peer's current
    /// sequence and cumulative ACK. Afterwards, accept only the next payload sequence.
    /// This diagnostic client deliberately discards application payloads.
    /// </summary>
    public void ObserveFrame(RobustSerialFrame frame)
    {
        RemoteCumulativeAck = frame.CumulativeAck;
        RemoteReceiveWindowEnd = frame.ReceiveWindowEnd;

        if (!_synced)
        {
            _rxSequence = frame.TxSequence;
            // ACK is the peer's view of our TX sequence; it is not our TX sequence.
            // Android keeps txSeq at zero until it actually sends a payload frame.
            _synced = true;
            return;
        }

        if (frame.PayloadLength == 0) return;

        byte expected = unchecked((byte)(_rxSequence + 1));
        if (frame.TxSequence == expected)
            _rxSequence = frame.TxSequence;
        // Duplicate or out-of-order application frames are not consumed. The next
        // empty control frame re-acknowledges the last in-order sequence.
    }

    /// <summary>Empty RSMC heartbeat/control frame; no application or preset payload.</summary>
    public byte[] BuildControlFrame() => RobustSerialControlFrameBuilder.Build(
        txSequence: 0,
        cumulativeAck: _rxSequence,
        receiveWindowEnd: ReceiveWindowEnd);

    public byte[] BuildStopMessage()
    {
        _stage = Stage.Stopped;
        return Encoding.ASCII.GetBytes("IAP x STOP");
    }
}
