using System.Text;

namespace AMPLIFiRemoteTest.Core;

/// <summary>
/// Passive RobustSerial probe. It adopts the live peer counters on the first valid
/// inbound frame, matching Android syncToPeer/onRsmcFrame behavior. It never
/// sends application payloads.
/// </summary>
public sealed class SppSessionStateMachine
{
    private enum Stage { SendIapStop, WaitBeforeOk, WaitBeforeStart, WaitBeforeRobust, Connected, Stopped }

    private Stage _stage = Stage.SendIapStop;
    private int _ticksRemaining;
    private bool _synced;
    private byte _txSequence;
    private byte _rxSequence;

    // "Connected" is true only after the peer counters were adopted.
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
            case Stage.SendIapStop:
                _stage = Stage.WaitBeforeOk;
                _ticksRemaining = 3; // 3 x 200 ms, approximating the proven 500 ms pause.
                return Encoding.ASCII.GetBytes("IAP x STOP");

            case Stage.WaitBeforeOk:
                if (--_ticksRemaining <= 0)
                {
                    _stage = Stage.WaitBeforeStart;
                    _ticksRemaining = 2; // 2 x 200 ms, approximating the proven 300 ms pause.
                    return Encoding.ASCII.GetBytes("IAP x OK");
                }
                return null;

            case Stage.WaitBeforeStart:
                if (--_ticksRemaining <= 0)
                {
                    _stage = Stage.WaitBeforeRobust;
                    _ticksRemaining = 3; // 3 x 200 ms, matching the proven 600 ms pause.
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
    /// Before synchronization, track the peer's current receive sequence. The peer's
    /// cumulative ACK is our next TX sequence, as in Android syncToPeer(). Afterwards,
    /// consume only the next in-order payload frame. Payloads remain intentionally
    /// unprocessed in this passive diagnostic build.
    /// </summary>
    public void ObserveFrame(RobustSerialFrame frame)
    {
        RemoteCumulativeAck = frame.CumulativeAck;
        RemoteReceiveWindowEnd = frame.ReceiveWindowEnd;

        if (!_synced)
        {
            _rxSequence = frame.TxSequence;
            _txSequence = frame.CumulativeAck;
            _synced = true;
            return;
        }

        if (frame.PayloadLength == 0) return;

        byte expected = unchecked((byte)(_rxSequence + 1));
        if (frame.TxSequence == expected)
            _rxSequence = frame.TxSequence;
    }

    /// <summary>Empty RSMC heartbeat/control frame; no application or preset payload.</summary>
    public byte[] BuildControlFrame() => RobustSerialControlFrameBuilder.Build(
        txSequence: _txSequence,
        cumulativeAck: _rxSequence,
        receiveWindowEnd: ReceiveWindowEnd);

    public byte[] BuildStopMessage()
    {
        _stage = Stage.Stopped;
        return Encoding.ASCII.GetBytes("IAP x STOP");
    }
}
