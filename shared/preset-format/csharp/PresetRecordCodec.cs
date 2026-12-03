#nullable enable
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
        private readonly byte[] _rawPayload;
        public byte[] RawPayload { get { return (byte[])_rawPayload.Clone(); } }
        public int Offset { get; private set; }
        public int EncodedLength { get; private set; }
        public string? SymbolName { get; internal set; }

        internal PresetRecord(int key, ushort type, byte[] payload, int offset, int encodedLength)
        {
            Key = key;
            Type = type;
            _rawPayload = (byte[])payload.Clone();
            Offset = offset;
            EncodedLength = encodedLength;
        }

        public bool HasInt32 { get { return (Type == 1 || Type == 2 || Type == 7) && RawPayload.Length == 4; } }
        public bool IsBoolean { get { return Type == 1 && RawPayload.Length == 4; } }
        public bool IsInteger { get { return Type == 2 && RawPayload.Length == 4; } }
        public bool IsEnum { get { return Type == 7 && RawPayload.Length == 4; } }
        public bool HasSingle { get { return Type == 3 && RawPayload.Length == 4; } }
        public bool HasText { get { return Type == 4; } }

        public int Int32Value
        {
            get { Ensure(HasInt32, "Record is not an Int32 record."); return BitConverter.ToInt32(RawPayload, 0); }
        }

        public bool BooleanValue
        {
            get { Ensure(IsBoolean, "Record is not a Boolean record."); return Int32Value != 0; }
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
            Ensure(IsInteger, "Only type-2 Integer records can be edited with WithInt32.");
            return new PresetRecord(Key, Type, BitConverter.GetBytes(value), Offset, EncodedLength) { SymbolName = this.SymbolName };
        }

        public PresetRecord WithBoolean(bool value)
        {
            Ensure(IsBoolean, "Only Boolean records can be edited this way.");
            return new PresetRecord(Key, Type, BitConverter.GetBytes(value ? 1 : 0), Offset, EncodedLength) { SymbolName = this.SymbolName };
        }

        public PresetRecord WithEnum(int value)
        {
            Ensure(IsEnum, "Only enum records can be edited this way.");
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
            value = value ?? String.Empty;
            if (value.IndexOf('\0') >= 0)
                throw new ArgumentException("Text values cannot contain a NUL character.", "value");
            if (value.Any(ch => ch > 0x7F))
                throw new ArgumentException("O nome do preset neste formato binário só aceita caracteres ASCII. Kanji, acentos e outros caracteres não ASCII foram recusados para evitar conversão incorreta ou perda de dados.", "value");
            byte[] text = Encoding.ASCII.GetBytes(value + '\0');
            byte[] payload = new byte[text.Length];
            Buffer.BlockCopy(text, 0, payload, 0, text.Length);
            return new PresetRecord(Key, Type, payload, Offset, 0) { SymbolName = SymbolName };
        }

        internal PresetRecord AtOffset(int offset, int encodedLength)
        {
            return new PresetRecord(Key, Type, RawPayload, offset, encodedLength) { SymbolName = SymbolName };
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


    /// <summary>
    /// Read-only structural view. A block begins at a BLOCK marker and ends
    /// immediately before the next BLOCK marker or SECTION_END marker.
    /// This grouping is observational only; it does not imply write semantics.
    /// </summary>
    public sealed class PresetBlock
    {
        public int BlockSymbolId { get; private set; }
        public string? BlockName { get; private set; }
        public int FlowSymbolId { get; private set; }
        public string? FlowName { get; private set; }
        public int StartRecordIndex { get; private set; }
        public int EndRecordIndexExclusive { get; private set; }
        public IList<PresetRecord> Records { get; private set; }
        public IList<PresetRecord> Parameters { get; private set; }

        internal PresetBlock(int blockId, string? blockName, int flowId, string? flowName,
            int start, int end, IList<PresetRecord> records, IList<PresetRecord> parameters)
        {
            BlockSymbolId = blockId;
            BlockName = blockName;
            FlowSymbolId = flowId;
            FlowName = flowName;
            StartRecordIndex = start;
            EndRecordIndexExclusive = end;
            Records = records;
            Parameters = parameters;
        }
    }

    public sealed class PresetDocument
    {
        private readonly List<PresetRecord> _records;
        private readonly byte[] _trailingBytes;
        private readonly IList<string>? _symbolNames;
        private readonly IDictionary<int, string> _uniqueSymbolNames;

        public IList<PresetRecord> Records { get { return _records.AsReadOnly(); } }
        public IList<PresetBlock> Blocks { get { return BuildBlockViews(); } }
        private readonly byte[] _originalBytes;
        public byte[] OriginalBytes { get { return (byte[])_originalBytes.Clone(); } }
        public byte[] TrailingBytes { get { return (byte[])_trailingBytes.Clone(); } }
        public bool IsComplete { get; private set; }
        public int PresetNameRecordIndex { get; private set; }
        public IList<string> StructureIssues { get; private set; }
        public IList<string> SymbolResolutionIssues { get; private set; }
        public bool IsStructurallyValid { get { return StructureIssues.Count == 0; } }
        public bool ProvenanceRequired { get; private set; }
        public bool ProvenanceVerified { get; private set; }
        public IList<string> ProvenanceIssues { get; private set; }
        public bool CanEdit { get { return IsComplete && IsStructurallyValid && (!ProvenanceRequired || ProvenanceVerified); } }
        public int ParsedLength { get; private set; }

        private PresetDocument(byte[] original, List<PresetRecord> records, byte[] trailing, bool complete, int parsedLength, IList<string>? symbolNames,
            bool provenanceRequired = false, bool provenanceVerified = true, IList<string>? provenanceIssues = null)
        {
            _originalBytes = (byte[])original.Clone();
            _records = records;
            _trailingBytes = (byte[])trailing.Clone();
            _symbolNames = symbolNames == null ? null : new List<string>(symbolNames).AsReadOnly();
            _uniqueSymbolNames = BuildUniqueSymbolMap(_symbolNames);
            SymbolResolutionIssues = BuildSymbolResolutionIssues(records, _symbolNames, _uniqueSymbolNames);
            IsComplete = complete;
            PresetNameRecordIndex = FindPresetNameRecordIndex(records);
            StructureIssues = ValidateStructure(records);
            ProvenanceRequired = provenanceRequired;
            ProvenanceVerified = provenanceVerified;
            ProvenanceIssues = provenanceIssues == null ? new List<string>().AsReadOnly() : new List<string>(provenanceIssues).AsReadOnly();
            ParsedLength = parsedLength;
        }

        // The confirmed sample identifies the display name as SYM:Gain in the
        // preset-info (PS) section. Do not guess from the first arbitrary string.
        private static int FindPresetNameRecordIndex(IList<PresetRecord> records)
        {
            int section = 0;
            int candidate = -1;
            for (int i = 0; i < records.Count; i++)
            {
                PresetRecord current = records[i];
                if (current.Key == Int32.MinValue)
                {
                    section = current.IsInteger ? current.Int32Value : 0;
                    continue;
                }
                if (current.Key == Int32.MinValue + 2)
                {
                    section = 0;
                    continue;
                }
                if (section == 2 && current.Key >= 0 && current.HasText &&
                    String.Equals(current.SymbolName, "Gain", StringComparison.Ordinal))
                {
                    if (candidate >= 0) return -1;
                    candidate = i;
                }
            }
            return candidate;
        }

        // Validate only structural contracts supported by the captured AMPLIFi
        // sample/documentation. Unknown parameter semantics remain loss-preserved.
        private static IList<string> ValidateStructure(IList<PresetRecord> records)
        {
            var issues = new List<string>();
            int section = 0;
            int activeBlockIndex = -1;
            bool countSeen = false;
            int declaredParameterCount = -1;
            int parameterCount = 0;

            Action finishBlock = () =>
            {
                if (activeBlockIndex >= 0 && countSeen && declaredParameterCount >= 0 &&
                    declaredParameterCount != parameterCount)
                {
                    issues.Add("DSP block at record " + activeBlockIndex.ToString(CultureInfo.InvariantCulture) +
                        " declares " + declaredParameterCount.ToString(CultureInfo.InvariantCulture) +
                        " parameters, but " + parameterCount.ToString(CultureInfo.InvariantCulture) + " were found.");
                }
                activeBlockIndex = -1;
                countSeen = false;
                declaredParameterCount = -1;
                parameterCount = 0;
            };

            for (int i = 0; i < records.Count; i++)
            {
                PresetRecord current = records[i];
                if (current.Key == Int32.MinValue)
                {
                    if (!current.IsInteger)
                    {
                        finishBlock();
                        issues.Add("SECTION at record " + i.ToString(CultureInfo.InvariantCulture) + " must use type 2 (Int32).");
                        section = 0;
                    }
                    else
                    {
                        int nextSection = current.Int32Value;
                        if (nextSection != 1 || section != 1) finishBlock();
                        section = nextSection;
                    }
                    continue;
                }

                if (current.Key == Int32.MinValue + 2)
                {
                    finishBlock();
                    if (current.Type != 0)
                        issues.Add("SECTION_END at record " + i.ToString(CultureInfo.InvariantCulture) + " must use type 0.");
                    section = 0;
                    continue;
                }

                if (current.Key == Int32.MinValue + 3)
                {
                    if (section == 1)
                    {
                        finishBlock();
                        activeBlockIndex = i;
                        if (!current.IsEnum)
                            issues.Add("BLOCK at record " + i.ToString(CultureInfo.InvariantCulture) + " must use type 7 (symbol ID).");
                    }
                    continue;
                }

                if (current.Key == Int32.MinValue + 5)
                {
                    if (section == 1 && activeBlockIndex >= 0 && !current.IsEnum)
                        issues.Add("FLOW at record " + i.ToString(CultureInfo.InvariantCulture) + " must use type 7 (symbol ID).");
                    continue;
                }

                if (current.Key == Int32.MinValue + 6)
                {
                    if (section == 1)
                    {
                        if (activeBlockIndex < 0)
                        {
                            issues.Add("PARAM_COUNT at record " + i.ToString(CultureInfo.InvariantCulture) + " is outside a DSP block.");
                        }
                        else if (countSeen)
                        {
                            issues.Add("DSP block at record " + activeBlockIndex.ToString(CultureInfo.InvariantCulture) + " contains more than one PARAM_COUNT.");
                        }
                        else
                        {
                            countSeen = true;
                            if (!current.IsInteger)
                                issues.Add("PARAM_COUNT at record " + i.ToString(CultureInfo.InvariantCulture) + " must use type 2 (Int32).");
                            else if (current.Int32Value < 0)
                                issues.Add("PARAM_COUNT at record " + i.ToString(CultureInfo.InvariantCulture) + " cannot be negative.");
                            else
                                declaredParameterCount = current.Int32Value;
                            if (parameterCount != 0)
                                issues.Add("PARAM_COUNT at record " + i.ToString(CultureInfo.InvariantCulture) + " appears after parameter records.");
                        }
                    }
                    continue;
                }

                if (section == 1 && activeBlockIndex >= 0 && current.Key >= 0)
                    parameterCount++;
            }

            finishBlock();
            return issues.AsReadOnly();
        }

        private static IDictionary<int, string> BuildUniqueSymbolMap(IList<string>? symbolNames)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            if (symbolNames != null)
            {
                for (int i = 0; i < symbolNames.Count; i++)
                {
                    string name = symbolNames[i];
                    if (String.IsNullOrEmpty(name)) continue;
                    int count;
                    counts[name] = counts.TryGetValue(name, out count) ? count + 1 : 1;
                }
            }
            var unique = new Dictionary<int, string>();
            if (symbolNames != null)
            {
                for (int i = 0; i < symbolNames.Count; i++)
                {
                    string name = symbolNames[i];
                    int count;
                    if (!String.IsNullOrEmpty(name) && counts.TryGetValue(name, out count) && count == 1)
                        unique.Add(i, name);
                }
            }
            return unique;
        }

        private static IList<string> BuildSymbolResolutionIssues(IList<PresetRecord> records,
            IList<string>? symbolNames, IDictionary<int, string> uniqueSymbols)
        {
            var issues = new List<string>();
            if (symbolNames == null)
                issues.Add("No symbol index was supplied; symbol IDs remain unresolved.");
            else
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var reportedDuplicates = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < symbolNames.Count; i++)
                {
                    string name = symbolNames[i];
                    if (String.IsNullOrEmpty(name))
                        issues.Add("Symbol index entry " + i.ToString(CultureInfo.InvariantCulture) + " has an empty name.");
                    else if (!seen.Add(name) && reportedDuplicates.Add(name))
                        issues.Add("Symbol name '" + name + "' occurs more than once; all IDs for this name remain unresolved.");
                }
                var unresolved = records.Where(r => r.Key >= 0 && !uniqueSymbols.ContainsKey(r.Key))
                    .Select(r => r.Key).Distinct().OrderBy(k => k);
                foreach (int key in unresolved)
                    issues.Add("Preset uses symbol ID " + key.ToString(CultureInfo.InvariantCulture) +
                        " with no unique non-empty name in the supplied index.");
            }
            return issues.AsReadOnly();
        }

        public static PresetDocument Parse(byte[] bytes, IList<string>? symbolNames)
        {
            return ParseCore(bytes, symbolNames).WithProvenanceVerification(false,
                "A leitura direta do parser não comprova a origem conjunta do preset e do índice. Use PresetFileStore.Load para verificar o manifesto da captura.");
        }

        // Synthetic parser fixtures use this internal path; application file loading must use PresetFileStore.Load.
        internal static PresetDocument ParseForTesting(byte[] bytes, IList<string>? symbolNames)
        {
            return ParseCore(bytes, symbolNames);
        }

        private static PresetDocument ParseCore(byte[] bytes, IList<string>? symbolNames)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            var uniqueSymbols = BuildUniqueSymbolMap(symbolNames);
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
                string resolvedName;
                if (key >= 0 && uniqueSymbols.TryGetValue(key, out resolvedName)) record.SymbolName = resolvedName;
                records.Add(record);
            }

            var trailing = new byte[bytes.Length - offset];
            if (trailing.Length > 0) Buffer.BlockCopy(bytes, offset, trailing, 0, trailing.Length);
            return new PresetDocument(bytes, records, trailing, complete && offset == bytes.Length, offset, symbolNames);
        }


        private IList<PresetBlock> BuildBlockViews()
        {
            var blocks = new List<PresetBlock>();
            int section = 0, start = -1, blockId = -1, flowId = -1;
            string? blockName = null, flowName = null;
            for (int i = 0; i <= _records.Count; i++)
            {
                bool atEnd = i == _records.Count;
                PresetRecord? current = atEnd ? null : _records[i];
                bool closesBlock = current == null ||
                    (current.Key == Int32.MinValue + 2) ||
                    (current.Key == Int32.MinValue && (!current.HasInt32 || current.Int32Value != 1)) ||
                    (current.Key == Int32.MinValue + 3 && section == 1);
                if (start >= 0 && closesBlock)
                {
                    var slice = _records.Skip(start).Take(i - start).ToList().AsReadOnly();
                    var parameters = slice.Where(x => x.Key >= 0).ToList().AsReadOnly();
                    blocks.Add(new PresetBlock(blockId, blockName, flowId, flowName,
                        start, i, slice, parameters));
                    start = -1;
                }
                if (current == null) break;

                if (current.Key == Int32.MinValue)
                {
                    section = current.HasInt32 ? current.Int32Value : 0;
                }
                else if (current.Key == Int32.MinValue + 2)
                {
                    section = 0;
                }
                else if (current.Key == Int32.MinValue + 3 && section == 1)
                {
                    start = i;
                    blockId = current.HasInt32 ? current.Int32Value : -1;
                    blockName = ResolveMarkerName(blockId);
                    flowId = -1;
                    flowName = null;
                }
                else if (start >= 0 && current.Key == Int32.MinValue + 5)
                {
                    flowId = current.HasInt32 ? current.Int32Value : -1;
                    flowName = ResolveMarkerName(flowId);
                }
            }
            return blocks.AsReadOnly();
        }

        private string? ResolveMarkerName(int id)
        {
            string name;
            return id >= 0 && _uniqueSymbolNames.TryGetValue(id, out name) ? name : null;
        }

        public PresetDocument ReplaceRecord(int index, PresetRecord replacement)
        {
            if (replacement == null) throw new ArgumentNullException("replacement");
            if (!CanEdit)
                throw new InvalidOperationException(!IsComplete
                    ? "Incomplete preset documents are read-only and cannot be modified."
                    : !IsStructurallyValid
                        ? "Structurally inconsistent preset documents are read-only and cannot be modified."
                        : "Capture provenance is unverified; preset and symbol index are read-only and cannot be modified.");
            if (index < 0 || index >= _records.Count) throw new ArgumentOutOfRangeException("index");
            PresetRecord current = _records[index];
            if (replacement.Key != current.Key || replacement.Type != current.Type)
                throw new InvalidOperationException("A replacement record must preserve the original key and type.");
            if (current.HasText && index != PresetNameRecordIndex)
                throw new InvalidOperationException("Only the uniquely identified SYM:Gain text record in the PS section may be edited.");
            var copy = new List<PresetRecord>(_records);
            copy[index] = replacement;

            // Recalculate offsets after edits that change a length-prefixed record.
            // This keeps the public record metadata aligned with the bytes that will be saved.
            int offset = 0;
            for (int i = 0; i < copy.Count; i++)
            {
                byte[] encoded = copy[i].ToBytes();
                copy[i] = copy[i].AtOffset(offset, encoded.Length);
                offset = checked(offset + encoded.Length);
            }

            var updated = new PresetDocument(_originalBytes, copy, _trailingBytes, IsComplete, offset, _symbolNames,
                ProvenanceRequired, ProvenanceVerified, ProvenanceIssues);
            if (!updated.IsStructurallyValid)
                throw new InvalidOperationException("The edit would produce a structurally inconsistent preset document.");
            return updated;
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
                    if (rebuilt.Length == ParsedLength && _originalBytes.Length == rebuilt.Length + _trailingBytes.Length)
                    {
                        bool equal = true;
                        for (int i = 0; i < rebuilt.Length; i++) if (rebuilt[i] != _originalBytes[i]) { equal = false; break; }
                        if (equal) return (byte[])_originalBytes.Clone();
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

        public string Name
        {
            get { return PresetNameRecordIndex < 0 ? String.Empty : _records[PresetNameRecordIndex].TextValue; }
        }

        public IEnumerable<PresetRecord> FindSymbol(string exactName)
        {
            return _records.Where(r => String.Equals(r.SymbolName, exactName, StringComparison.Ordinal));
        }

        public PresetDocument WithName(string value)
        {
            int index = PresetNameRecordIndex;
            if (index < 0)
                throw new InvalidOperationException("A unique SYM:Gain text record in the preset-info (PS) section was not identified; renaming is blocked.");
            return ReplaceRecord(index, _records[index].WithText(value));
        }

        /// <summary>
        /// Applies file-origin provenance to a parsed document. Unverified files remain
        /// inspectable but cannot be edited or saved through model-level APIs.
        /// </summary>
        internal PresetDocument WithProvenanceVerification(bool verified, string issue)
        {
            var issues = verified ? new List<string>() : new List<string> {
                String.IsNullOrWhiteSpace(issue) ? "Capture provenance could not be verified." : issue
            };
            return new PresetDocument(_originalBytes, new List<PresetRecord>(_records), _trailingBytes,
                IsComplete, ParsedLength, _symbolNames, true, verified, issues);
        }

        public PresetRecord? FindParameter(string blockName, string parameterName)
        {
            var matchingBlocks = Blocks.Where(b =>
                String.Equals(b.BlockName, blockName, StringComparison.Ordinal)).Take(2).ToList();
            if (matchingBlocks.Count != 1) return null;

            var matchingParameters = matchingBlocks[0].Parameters.Where(p =>
                String.Equals(p.SymbolName, parameterName, StringComparison.Ordinal)).Take(2).ToList();
            return matchingParameters.Count == 1 ? matchingParameters[0] : null;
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
                string? line;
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
            foreach (var entry in map)
                if (String.IsNullOrEmpty(entry.Value))
                    throw new FormatException("Symbol index entry " + entry.Key.ToString(CultureInfo.InvariantCulture) + " has an empty name.");
            for (int i = 0; i < map.Count; i++) if (!map.ContainsKey(i)) throw new FormatException("Symbol index is not contiguous at ID " + i);
            return map.Values.ToList().AsReadOnly();
        }
    }
}
