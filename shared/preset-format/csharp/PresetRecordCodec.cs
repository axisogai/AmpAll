using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AmpAll.PresetFormat
{
    /// <summary>
    /// Loss-preserving reader/editor for the confirmed AMPLIFi active-preset
    /// record envelope. Unknown keys and trailing bytes are retained verbatim.
    /// This is not yet a complete device serializer specification.
    /// </summary>
    public sealed class PresetRecord
    {
        public int Key { get; private set; }
        public ushort Type { get; private set; }
        public byte[] RawPayload { get; private set; }
        public int Offset { get; private set; }
        public int EncodedLength { get; private set; }
        public string SymbolName { get; internal set; }

        internal PresetRecord(int key, ushort type, byte[] payload, int offset, int encodedLength)
        {
            Key = key;
            Type = type;
            RawPayload = (byte[])payload.Clone();
            Offset = offset;
            EncodedLength = encodedLength;
        }

        public bool HasInt32 { get { return (Type == 1 || Type == 2 || Type == 7) && RawPayload.Length == 4; } }
        public bool HasSingle { get { return Type == 3 && RawPayload.Length == 4; } }
        public bool HasText { get { return Type == 4; } }

        public int Int32Value
        {
            get { Ensure(HasInt32, "Record is not an Int32 record."); return BitConverter.ToInt32(RawPayload, 0); }
        }

        public float SingleValue
        {
            get { Ensure(HasSingle, "Record is not a Single record."); return BitConverter.ToSingle(RawPayload, 0); }
        }

        public string TextValue
        {
            get
            {
                Ensure(HasText, "Record is not a text record.");
                return Encoding.ASCII.GetString(RawPayload).TrimEnd('\0');
            }
        }

        public string KeyName
        {
            get
            {
                switch (Key)
                {
                    case Int32.MinValue: return "SECTION";
                    case Int32.MinValue + 1: return "MAGIC";
                    case Int32.MinValue + 2: return "SECTION_END";
                    case Int32.MinValue + 3: return "BLOCK";
                    case Int32.MinValue + 5: return "FLOW";
                    case Int32.MinValue + 6: return "PARAM_COUNT";
                    default:
                        if (Key >= 0) return SymbolName == null ? "SYM#" + Key.ToString(CultureInfo.InvariantCulture) : "SYM:" + SymbolName;
                        return "KEY:0x" + unchecked((uint)Key).ToString("X8", CultureInfo.InvariantCulture);
                }
            }
        }

        public PresetRecord WithInt32(int value)
        {
            Ensure(HasInt32, "Only fixed-width Int32 records can be edited this way.");
            return new PresetRecord(Key, Type, BitConverter.GetBytes(value), Offset, EncodedLength) { SymbolName = this.SymbolName };
        }

        public PresetRecord WithSingle(float value)
        {
            Ensure(HasSingle, "Only Single records can be edited this way.");
            if (Single.IsNaN(value) || Single.IsInfinity(value)) throw new ArgumentOutOfRangeException("value");
            return new PresetRecord(Key, Type, BitConverter.GetBytes(value), Offset, EncodedLength) { SymbolName = SymbolName };
        }

        public PresetRecord WithText(string value)
        {
            Ensure(HasText, "Only text records can be edited this way.");
            byte[] text = Encoding.ASCII.GetBytes(value ?? String.Empty);
            byte[] payload = new byte[text.Length];
            Buffer.BlockCopy(text, 0, payload, 0, text.Length);
            return new PresetRecord(Key, Type, payload, Offset, 0) { SymbolName = SymbolName };
        }

        internal byte[] ToBytes()
        {
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(Key);
                writer.Write(Type);
                if (Type == 0) return ms.ToArray();
                if (Type == 4) writer.Write(RawPayload.Length);
                writer.Write(RawPayload);
                return ms.ToArray();
            }
        }

        private static void Ensure(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }

    public sealed class PresetDocument
    {
        private readonly List<PresetRecord> _records;
        private readonly byte[] _trailingBytes;

        public IList<PresetRecord> Records { get { return _records.AsReadOnly(); } }
        public byte[] OriginalBytes { get; private set; }
        public byte[] TrailingBytes { get { return (byte[])_trailingBytes.Clone(); } }
        public bool IsComplete { get; private set; }
        public int ParsedLength { get; private set; }

        private PresetDocument(byte[] original, List<PresetRecord> records, byte[] trailing, bool complete, int parsedLength)
        {
            OriginalBytes = (byte[])original.Clone();
            _records = records;
            _trailingBytes = (byte[])trailing.Clone();
            IsComplete = complete;
            ParsedLength = parsedLength;
        }

        public static PresetDocument Parse(byte[] bytes, IList<string> symbolNames)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            var records = new List<PresetRecord>();
            int offset = 0;
            bool complete = true;

            while (offset < bytes.Length)
            {
                int start = offset;
                if (bytes.Length - offset < 6) { complete = false; break; }

                int key = BitConverter.ToInt32(bytes, offset);
                ushort type = BitConverter.ToUInt16(bytes, offset + 4);
                offset += 6;
                int payloadLength;

                if (type == 0) payloadLength = 0;
                else if (type == 1 || type == 2 || type == 3 || type == 7) payloadLength = 4;
                else if (type == 4)
                {
                    if (bytes.Length - offset < 4) { offset = start; complete = false; break; }
                    int declared = BitConverter.ToInt32(bytes, offset);
                    offset += 4;
                    if (declared < 0 || declared > bytes.Length - offset) { offset = start; complete = false; break; }
                    payloadLength = declared;
                }
                else { offset = start; complete = false; break; }

                if (payloadLength > bytes.Length - offset) { offset = start; complete = false; break; }
                var payload = new byte[payloadLength];
                if (payloadLength > 0) Buffer.BlockCopy(bytes, offset, payload, 0, payloadLength);
                offset += payloadLength;

                var record = new PresetRecord(key, type, payload, start, offset - start);
                if (key >= 0 && symbolNames != null && key < symbolNames.Count) record.SymbolName = symbolNames[key];
                records.Add(record);
            }

            var trailing = new byte[bytes.Length - offset];
            if (trailing.Length > 0) Buffer.BlockCopy(bytes, offset, trailing, 0, trailing.Length);
            return new PresetDocument(bytes, records, trailing, complete && offset == bytes.Length, offset);
        }

        public PresetDocument ReplaceRecord(int index, PresetRecord replacement)
        {
            if (replacement == null) throw new ArgumentNullException("replacement");
            var copy = new List<PresetRecord>(_records);
            copy[index] = replacement;
            return new PresetDocument(OriginalBytes, copy, _trailingBytes, IsComplete, ParsedLength);
        }

        /// <summary>Returns original bytes exactly when no edits occurred; after edits, re-encodes parsed records and appends untouched tail.</summary>
        public byte[] ToByteArray()
        {
            bool same = _records.Count > 0;
            if (same)
            {
                using (var check = new MemoryStream())
                {
                    foreach (var record in _records) check.Write(record.ToBytes(), 0, record.ToBytes().Length);
                    byte[] rebuilt = check.ToArray();
                    if (rebuilt.Length == ParsedLength && OriginalBytes.Length == rebuilt.Length + _trailingBytes.Length)
                    {
                        bool equal = true;
                        for (int i = 0; i < rebuilt.Length; i++) if (rebuilt[i] != OriginalBytes[i]) { equal = false; break; }
                        if (equal) return (byte[])OriginalBytes.Clone();
                    }
                }
            }

            using (var output = new MemoryStream())
            {
                foreach (var record in _records)
                {
                    byte[] encoded = record.ToBytes();
                    output.Write(encoded, 0, encoded.Length);
                }
                output.Write(_trailingBytes, 0, _trailingBytes.Length);
                return output.ToArray();
            }
        }

        public IEnumerable<PresetRecord> FindSymbol(string exactName)
        {
            return _records.Where(r => String.Equals(r.SymbolName, exactName, StringComparison.Ordinal));
        }
    }

    public static class SymbolTableText
    {
        /// <summary>Reads the exported index format: four-digit ID, semicolon, exact symbol name.</summary>
        public static IList<string> ParseIndex(string text)
        {
            if (text == null) throw new ArgumentNullException("text");
            var map = new SortedDictionary<int, string>();
            using (var reader = new StringReader(text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (String.IsNullOrWhiteSpace(line)) continue;
                    int sep = line.IndexOf(';');
                    int id;
                    if (sep < 1 || !Int32.TryParse(line.Substring(0, sep), NumberStyles.None, CultureInfo.InvariantCulture, out id))
                        throw new FormatException("Invalid symbol index line: " + line);
                    if (map.ContainsKey(id)) throw new FormatException("Duplicate symbol ID: " + id);
                    map.Add(id, line.Substring(sep + 1));
                }
            }
            if (map.Count == 0) throw new FormatException("Symbol index is empty.");
            for (int i = 0; i < map.Count; i++) if (!map.ContainsKey(i)) throw new FormatException("Symbol index is not contiguous at ID " + i);
            return map.Values.ToList().AsReadOnly();
        }
    }
}
