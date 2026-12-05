using System;
using System.Collections.Generic;
using System.Text;
using AMPLIFiRemoteTest.Core;

internal static class Program
{
    private static int _checks;

    private static void Check(bool condition, string name)
    {
        _checks++;
        if (!condition) throw new Exception("Transport self-test failed: " + name);
        Console.WriteLine("PASS: " + name);
    }

    private static byte[] BuildFrame(byte sequence, byte ack, byte window, byte[] payload)
    {
        var frame = new byte[12 + payload.Length];
        frame[0] = 0x55;
        frame[1] = 0x55;
        frame[2] = 0;
        frame[3] = sequence;
        frame[4] = ack;
        frame[5] = window;
        frame[6] = (byte)(payload.Length & 0xFF);
        frame[7] = (byte)(payload.Length >> 8);
        if (payload.Length > 0)
        {
            ushort payloadCrc = Crc16CcittFalse.Compute(payload);
            frame[8] = (byte)payloadCrc;
            frame[9] = (byte)(payloadCrc >> 8);
            Buffer.BlockCopy(payload, 0, frame, 12, payload.Length);
        }
        ushort headerCrc = Crc16CcittFalse.Compute(frame.AsSpan(0, 12));
        frame[10] = (byte)headerCrc;
        frame[11] = (byte)(headerCrc >> 8);
        return frame;
    }

    private static RobustSerialFrame Decoded(byte sequence, byte ack, byte window, byte[] payload) =>
        new RobustSerialFrame(0, sequence, ack, window, (ushort)payload.Length, 0, 0, payload);

    private static void TestParser()
    {
        var parser = new RobustSerialFrameParser();
        var captured = new byte[] { 0x55,0x55,0x00,0x00,0x00,0x08,0x00,0x00,0x00,0x00,0x03,0x6B };
        var decoded = new List<RobustSerialFrame>();
        foreach (byte b in captured) decoded.AddRange(parser.Feed(new byte[] { b }));
        Check(decoded.Count == 1 && decoded[0].PayloadLength == 0 &&
              decoded[0].TxSequence == 0 && decoded[0].CumulativeAck == 0 &&
              decoded[0].ReceiveWindowEnd == 8,
              "captured AMPLIFi empty control frame parses byte-by-byte");

        var first = BuildFrame(1, 0, 8, new byte[] { 1, 2, 3, 4 });
        var second = BuildFrame(2, 1, 9, new byte[] { 5, 6 });
        parser.Reset();
        var joined = new byte[first.Length + second.Length];
        Buffer.BlockCopy(first, 0, joined, 0, first.Length);
        Buffer.BlockCopy(second, 0, joined, first.Length, second.Length);
        var pair = parser.Feed(joined);
        Check(pair.Count == 2 && pair[0].PayloadLength == 4 && pair[1].PayloadLength == 2,
              "two concatenated frames are separated");

        parser.Reset();
        var corrupt = BuildFrame(3, 2, 10, new byte[] { 9, 8, 7 });
        corrupt[13] ^= 0x80;
        var good = BuildFrame(4, 3, 11, new byte[] { 6, 5 });
        var stream = new byte[corrupt.Length + good.Length];
        Buffer.BlockCopy(corrupt, 0, stream, 0, corrupt.Length);
        Buffer.BlockCopy(good, 0, stream, corrupt.Length, good.Length);
        var recovered = parser.Feed(stream);
        Check(recovered.Count == 1 && recovered[0].TxSequence == 4 &&
              parser.InvalidPayloadCrc == 1,
              "bad payload CRC is rejected and next frame is recovered");

        parser.Reset();
        var fragmented = BuildFrame(9, 8, 16, new byte[] { 0x55, 0x55, 0x01 });
        var partial = parser.Feed(fragmented.AsSpan(0, 7));
        var rest = parser.Feed(fragmented.AsSpan(7));
        Check(partial.Count == 0 && rest.Count == 1 &&
              rest[0].Payload[0] == 0x55 && rest[0].Payload[1] == 0x55,
              "fragmented frame and sync bytes inside payload remain transparent");

        parser.Reset();
        var maxPayload = new byte[RobustSerialFrameParser.Amplifi75Firmware260MaxPayloadLength];
        for (int i = 0; i < maxPayload.Length; i++) maxPayload[i] = (byte)(i * 17);
        var maxFrame = parser.Feed(BuildFrame(10, 9, 17, maxPayload));
        Check(maxFrame.Count == 1 && maxFrame[0].PayloadLength == 228,
              "maximum 228-byte AMPLIFi 75 payload is accepted");

        parser.Reset();
        var tooLarge = parser.Feed(BuildFrame(11, 10, 18, new byte[229]));
        Check(tooLarge.Count == 0 && parser.InvalidPayloadLength == 1,
              "229-byte payload is rejected by the AMPLIFi 75 frame profile");
    }

    private static void TestStateMachine()
    {
        var machine = new SppSessionStateMachine();
        Check(Encoding.ASCII.GetString(machine.Tick() ?? Array.Empty<byte>()) == "IAP x STOP",
              "startup begins with IAP STOP");
        Check(machine.Tick() == null && machine.Tick() == null &&
              Encoding.ASCII.GetString(machine.Tick() ?? Array.Empty<byte>()) == "IAP x OK",
              "STOP-to-OK delay is three 200 ms ticks");
        Check(machine.Tick() == null &&
              Encoding.ASCII.GetString(machine.Tick() ?? Array.Empty<byte>()) == "IAP x START",
              "OK-to-START delay is two 200 ms ticks");
        Check(machine.Tick() == null && machine.Tick() == null &&
              machine.Tick() is byte[] control && control.Length == 12,
              "START-to-control delay is three 200 ms ticks");

        Check(!machine.IsConnected, "transport is not reported connected before peer synchronization");
        machine.ObserveFrame(Decoded(255, 42, 50, Array.Empty<byte>()));
        Check(machine.IsSynced && machine.IsConnected && machine.NextReceiveSequence == 255 &&
              machine.RemoteCumulativeAck == 42,
              "first peer frame synchronizes counters at wrap boundary");
        machine.ObserveFrame(Decoded(0, 43, 51, new byte[] { 1 }));
        Check(machine.NextReceiveSequence == 0, "sequence advances from 255 to 0");
        machine.ObserveFrame(Decoded(0, 43, 51, new byte[] { 1 }));
        Check(machine.NextReceiveSequence == 0, "duplicate payload is not delivered twice");
        machine.ObserveFrame(Decoded(2, 43, 51, new byte[] { 3 }));
        Check(machine.NextReceiveSequence == 0, "out-of-order payload is not delivered");
        machine.ObserveFrame(Decoded(1, 43, 51, new byte[] { 2 }));
        Check(machine.NextReceiveSequence == 1, "expected payload advances receive sequence");
        machine.ObserveFrame(Decoded(2, 43, 51, new byte[] { 3 }));
        Check(machine.NextReceiveSequence == 2 && machine.ReceiveWindowEnd == 10,
              "retransmitted missing payload restores ordered progress and window");
        var heartbeat = machine.BuildControlFrame();
        Check(heartbeat[3] == 42 && heartbeat[4] == 2 && heartbeat[5] == 10,
              "control frame advertises synchronized TX, cumulative ACK and receive window");
        Check(Encoding.ASCII.GetString(machine.BuildStopMessage()) == "IAP x STOP",
              "shutdown emits IAP STOP");
    }

    private static int Main()
    {
        TestParser();
        TestStateMachine();
        Console.WriteLine(_checks + "/" + _checks + " C# transport checks passed");
        return 0;
    }
}
