using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Text;
using AmpAll.PresetFormat;

public static class PresetCodecSelfTest
{
    public static string Run()
    {
        TestCaptureManifestProvenance();
        var names = new List<string> { "Gain", "Delay", "GuitarProc", "TapeEcho", "GateEnableState" };
        var bytes = new List<byte>();
        Add(bytes, Int32.MinValue, 2, BitConverter.GetBytes(2));
        Add(bytes, Int32.MinValue + 1, 2, BitConverter.GetBytes(unchecked((int)0x50525350)));
        Add(bytes, 0, 4, Encoding.ASCII.GetBytes("Lead the Way\0"));
        Add(bytes, Int32.MinValue + 2, 0, new byte[0]);
        Add(bytes, Int32.MinValue, 2, BitConverter.GetBytes(1));
        Add(bytes, Int32.MinValue + 3, 7, BitConverter.GetBytes(2));
        Add(bytes, Int32.MinValue + 5, 7, BitConverter.GetBytes(3));
        Add(bytes, 1, 3, BitConverter.GetBytes(0.5f));
        Add(bytes, 4, 1, BitConverter.GetBytes(1));
        Add(bytes, unchecked((int)0x80000004), 0, new byte[0]);
        Add(bytes, Int32.MinValue + 2, 0, new byte[0]);
        bytes.AddRange(new byte[] { 0xAA, 0xBB, 0xCC });

        byte[] source = bytes.ToArray();
        var doc = PresetDocument.ParseForTesting(source, names);
        Assert(!doc.IsComplete, "Unknown tail must be reported as unparsed.");
        Assert(doc.Records.Count == 11, "Record count");
        bool incompleteReplaceRejected = false;
        try { doc.ReplaceRecord(7, doc.Records[7].WithSingle(0.75f)); }
        catch (InvalidOperationException) { incompleteReplaceRejected = true; }
        Assert(incompleteReplaceRejected, "Incomplete document cannot be mutated through ReplaceRecord");
        bool incompleteRenameRejected = false;
        try { doc.WithName("Must Not Change"); }
        catch (InvalidOperationException) { incompleteRenameRejected = true; }
        Assert(incompleteRenameRejected, "Incomplete document cannot be renamed through WithName");
        Assert(Equal(doc.ToByteArray(), source), "Incomplete document remains exactly readable and round-trippable");
        byte[] completeFixture = new byte[source.Length - 3];
        Array.Copy(source, completeFixture, completeFixture.Length);
        var editableDoc = PresetDocument.ParseForTesting(completeFixture, names);
        Assert(editableDoc.IsComplete, "Editable fixture excludes the malformed trailing bytes");
        Assert(editableDoc.CanEdit, "Byte-complete fixture without PARAM_COUNT remains editable");
        Assert(doc.Records[5].KeyName == "BLOCK", "BLOCK marker");
        Assert(doc.Records[5].Int32Value == 2, "BLOCK ID");
        Assert(doc.Records[5].SymbolName == null, "Marker payload is not key symbol");
        Assert(doc.Blocks.Count == 1, "Block view count");
        Assert(doc.Blocks[0].BlockName == "GuitarProc", "Block symbol resolution");
        Assert(doc.Blocks[0].FlowName == "TapeEcho", "Flow symbol resolution");
        Assert(doc.Blocks[0].Records.Count == 5, "Block view record range");
        Assert(doc.Records[6].KeyName == "FLOW", "FLOW marker");
        Assert(doc.Records[7].SymbolName == "Delay", "Exact symbol mapping");
        Assert(doc.Name == "Lead the Way", "Preset name from info section");
        var renamed = editableDoc.WithName("Local Name");
        Assert(renamed.Name == "Local Name", "Local preset rename");
        Assert(renamed.Records[2].RawPayload[renamed.Records[2].RawPayload.Length - 1] == 0, "Edited name remains NUL terminated");
        var shortName = editableDoc.WithName("X");
        byte[] shortNameBytes = shortName.ToByteArray();
        var shortNameParsed = PresetDocument.ParseForTesting(shortNameBytes, names);
        Assert(shortName.Name == "X" && shortNameParsed.Name == "X", "Shorter preset name round-trip");
        Assert(shortName.Records[3].Offset == shortName.Records[2].Offset + shortName.Records[2].EncodedLength,
            "Offsets remain contiguous after shorter text edit");
        Assert(shortName.Records[3].Offset < doc.Records[3].Offset, "Following record offsets shift after shorter text edit");
        Assert(Math.Abs(shortNameParsed.Records[7].SingleValue - 0.5f) < 0.00001f,
            "Following parameter survives shorter text edit");
        Assert(shortNameParsed.IsComplete && shortNameParsed.TrailingBytes.Length == 0,
            "Complete document remains complete after shorter text edit");

        var longName = editableDoc.WithName("A Much Longer Local Preset Name");
        byte[] longNameBytes = longName.ToByteArray();
        var longNameParsed = PresetDocument.ParseForTesting(longNameBytes, names);
        Assert(longName.Name == "A Much Longer Local Preset Name" &&
            longNameParsed.Name == "A Much Longer Local Preset Name", "Longer preset name round-trip");
        Assert(longName.Records[3].Offset == longName.Records[2].Offset + longName.Records[2].EncodedLength,
            "Offsets remain contiguous after longer text edit");
        Assert(longName.Records[3].Offset > doc.Records[3].Offset, "Following record offsets shift after longer text edit");
        Assert(Math.Abs(longNameParsed.Records[7].SingleValue - 0.5f) < 0.00001f,
            "Following parameter survives longer text edit");
        Assert(longNameParsed.IsComplete && longNameParsed.CanEdit && longNameParsed.TrailingBytes.Length == 0,
            "Complete structurally valid document remains editable after longer text edit");

        // Exercise repeated variable-length replacements on the already edited document,
        // then modify a later fixed-width parameter using the updated record layout.
        var resizedAgain = longName.WithName("X");
        resizedAgain = resizedAgain.WithName("A Much Longer Local Preset Name");
        resizedAgain = resizedAgain.WithName("Mid-size Name");
        byte[] resizedAgainBytes = resizedAgain.ToByteArray();
        var resizedAgainParsed = PresetDocument.ParseForTesting(resizedAgainBytes, names);
        Assert(resizedAgainParsed.Name == "Mid-size Name", "Repeated variable-length rename sequence");
        Assert(resizedAgain.Records[3].Offset == resizedAgain.Records[2].Offset + resizedAgain.Records[2].EncodedLength,
            "Offsets remain contiguous after repeated variable-length edits");
        Assert(Math.Abs(resizedAgainParsed.Records[7].SingleValue - 0.5f) < 0.00001f,
            "Following parameter survives repeated variable-length edits");
        var resizedParameter = resizedAgain.ReplaceRecord(7, resizedAgain.Records[7].WithSingle(0.875f));
        var resizedParameterParsed = PresetDocument.ParseForTesting(resizedParameter.ToByteArray(), names);
        Assert(Math.Abs(resizedParameterParsed.Records[7].SingleValue - 0.875f) < 0.00001f,
            "Fixed-width parameter remains editable after repeated text resizing");
        Assert(resizedParameterParsed.IsComplete && resizedParameterParsed.TrailingBytes.Length == 0,
            "Complete document remains complete after resize and parameter edit");

        bool nonAsciiNameRejected = false;
        try { editableDoc.WithName("Preset japonês 音"); }
        catch (ArgumentException) { nonAsciiNameRejected = true; }
        Assert(nonAsciiNameRejected, "Non-ASCII preset name is rejected instead of lossy replacement");
        bool embeddedNulNameRejected = false;
        try { editableDoc.WithName("Preset" + '\0' + "Name"); }
        catch (ArgumentException) { embeddedNulNameRejected = true; }
        Assert(embeddedNulNameRejected, "Embedded NUL in preset name is rejected");
        Assert(doc.Name == "Lead the Way", "Rejected name edits leave original document unchanged");
        Assert(doc.Blocks[0].Parameters.Count == 2, "Block parameter view");
        Assert(doc.FindParameter("GuitarProc", "Delay") != null, "Block parameter lookup");
        var gate = doc.FindParameter("GuitarProc", "GateEnableState")
            ?? throw new Exception("Preset codec self-test failed: Boolean parameter lookup");
        Assert(gate.IsBoolean && gate.BooleanValue, "Boolean parameter typing");
        var gateOff = editableDoc.ReplaceRecord(8, gate.WithBoolean(false));
        var gateOffParsed = PresetDocument.ParseForTesting(gateOff.ToByteArray(), names);
        var reparsedGate = gateOffParsed.FindParameter("GuitarProc", "GateEnableState")
            ?? throw new Exception("Preset codec self-test failed: edited Boolean lookup");
        Assert(!reparsedGate.BooleanValue, "Local Boolean edit");
        Assert(doc.Records[5].IsEnum, "Enum block marker typing");
        Assert(doc.Records[9].KeyName == "KEY:0x80000004", "Unknown key preservation");
        Assert(doc.ToByteArray().Length == source.Length, "Round-trip length");
        Assert(Equal(doc.ToByteArray(), source), "Byte-for-byte unchanged round trip");
        Assert(doc.TrailingBytes.Length == 3, "Trailing bytes retained");

        var edited = editableDoc.ReplaceRecord(7, editableDoc.Records[7].WithSingle(0.75f));
        byte[] editedBytes = edited.ToByteArray();
        Assert(editedBytes.Length == completeFixture.Length, "Same-size edit retains complete document length");
        var reparsed = PresetDocument.ParseForTesting(editedBytes, names);
        Assert(Math.Abs(reparsed.Records[7].SingleValue - 0.75f) < 0.00001f, "Edited float round-trip");
        Assert(reparsed.Records[9].KeyName == "KEY:0x80000004", "Unknown record survives edit");

        // Float persistence must preserve the exact IEEE-754 value, not merely a
        // display-rounded approximation. Include the value used in the manual UI test.
        const float manualFloatValue = 0.456789f;
        var preciseFloatEdit = editableDoc.ReplaceRecord(7, editableDoc.Records[7].WithSingle(manualFloatValue));
        var preciseFloatParsed = PresetDocument.ParseForTesting(preciseFloatEdit.ToByteArray(), names);
        Assert(SameSingle(preciseFloatParsed.Records[7].SingleValue, manualFloatValue),
            "Float edit preserves exact IEEE-754 bits through serialization and parse");

        AssertSingleRejected(doc.Records[7], Single.NaN, "NaN float edits are rejected");
        AssertSingleRejected(doc.Records[7], Single.PositiveInfinity, "Positive infinity float edits are rejected");
        AssertSingleRejected(doc.Records[7], Single.NegativeInfinity, "Negative infinity float edits are rejected");
        bool wrongTypeFloatRejected = false;
        try { doc.Records[8].WithSingle(0.25f); }
        catch (InvalidOperationException) { wrongTypeFloatRejected = true; }
        Assert(wrongTypeFloatRejected, "Float edit rejects a non-float record");

        TestPrimitiveTypeEdits();
        TestParserBoundaryMatrix();
        TestMalformedRecords(names);
        TestStructureValidation(names);
        TestPresetNameResolution(names);
        TestMalformedSectionMarker(names);
        TestSectionEndResetsSection(names);
        TestMissingSymbolIndex(source);
        TestAmbiguousSymbolResolution();
        TestDuplicateNamedLookupTargets();

        var index = SymbolTableText.ParseIndex("0000;Gain\r\n0001;Delay\r\n0002;GuitarProc\r\n0003;TapeEcho\r\n");
        Assert(index.Count == 4 && index[3] == "TapeEcho", "Symbol index import");
        TestMalformedSymbolIndexes();
        string tempDir = Path.Combine(Path.GetTempPath(), "AmpAllPresetCodec-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string presetPath = Path.Combine(tempDir, "source.bin");
            string symbolsPath = Path.Combine(tempDir, "symbols.txt");
            string copyPath = Path.Combine(tempDir, "edited-copy.bin");
            File.WriteAllBytes(presetPath, source);
            File.WriteAllText(symbolsPath, "0000;Gain\r\n0001;Delay\r\n0002;GuitarProc\r\n0003;TapeEcho\r\n0004;GateEnableState\r\n", Encoding.UTF8);
            var loaded = PresetFileStore.Load(presetPath, symbolsPath);
            Assert(!loaded.IsComplete, "Local file load retains incomplete status");
            Assert(Equal(loaded.ToByteArray(), source), "Local file load round-trip");
            bool incompleteSaveRejected = false;
            try { PresetFileStore.SaveNewFile(loaded, copyPath); }
            catch (InvalidOperationException) { incompleteSaveRejected = true; }
            Assert(incompleteSaveRejected, "Local file store refuses to save incomplete documents");
            Assert(!File.Exists(copyPath), "Rejected incomplete save creates no destination file");

            string invalidStructurePath = Path.Combine(tempDir, "invalid-structure.bin");
            var invalidStructure = PresetDocument.ParseForTesting(CreateDspCountFixture(1, false, 2), index);
            bool structuralSaveRejected = false;
            try { PresetFileStore.SaveNewFile(invalidStructure, invalidStructurePath); }
            catch (InvalidOperationException) { structuralSaveRejected = true; }
            Assert(invalidStructure.IsComplete && !invalidStructure.CanEdit && structuralSaveRejected,
                "Local file store refuses a byte-complete document with mismatched PARAM_COUNT");
            Assert(!File.Exists(invalidStructurePath), "Rejected structural save creates no destination file");

            // Repeat the resize/edit path on a complete document, persist it to a
            // distinct file, and reopen it through the same local file store used by
            // the Windows editor. The original source must remain byte-for-byte intact.
            Assert(editableDoc.IsComplete, "Complete local-save fixture parses completely");
            bool replacementIdentityRejected = false;
            try { editableDoc.ReplaceRecord(7, editableDoc.Records[8]); }
            catch (InvalidOperationException) { replacementIdentityRejected = true; }
            Assert(replacementIdentityRejected, "Record replacement must preserve key and type");
            PresetFileStore.SaveNewFile(editableDoc.WithName("Saved Copy"), copyPath);
            var saved = PresetFileStore.Load(copyPath, symbolsPath);
            Assert(saved.IsComplete && saved.Name == "Saved Copy", "Complete local create-new save");
            var completeResized = editableDoc.WithName("A Much Longer Local Preset Name");
            completeResized = completeResized.WithName("X");
            completeResized = completeResized.WithName("Mid-size Name");
            var completeEdited = completeResized.ReplaceRecord(7,
                completeResized.Records[7].WithSingle(manualFloatValue));
            string repeatedSavePath = Path.Combine(tempDir, "repeated-rename-edited.bin");
            PresetFileStore.SaveNewFile(completeEdited, repeatedSavePath);
            var reopenedEdited = PresetFileStore.Load(repeatedSavePath, symbolsPath);
            Assert(reopenedEdited.IsComplete, "Reopened edited file remains completely parsed");
            Assert(reopenedEdited.Name == "Mid-size Name", "Repeated rename survives disk save and reopen");
            Assert(SameSingle(reopenedEdited.Records[7].SingleValue, manualFloatValue),
                "Exact float parameter value survives disk save and reopen after repeated renames");
            Assert(Equal(File.ReadAllBytes(presetPath), source),
                "Local save/reopen sequence never changes the original source file");

            bool refusedOverwrite = false;
            try { PresetFileStore.SaveNewFile(editableDoc, copyPath); }
            catch (IOException) { refusedOverwrite = true; }
            Assert(refusedOverwrite, "Local save must never overwrite");
        }
        finally { Directory.Delete(tempDir, true); }
        return "PASS: record parse, structural marker and PARAM_COUNT validation, malformed/truncated boundaries, unknown marker, tail preservation, exact round-trip, local primitive edits, optional/malformed symbol index.";
    }


    private static void TestCaptureManifestProvenance()
    {
        string root = Path.Combine(Path.GetTempPath(), "AmpAllProvenance_" + Guid.NewGuid().ToString("N"));
        string validFolder = Path.Combine(root, "valid");
        string missingFolder = Path.Combine(root, "missing");
        Directory.CreateDirectory(validFolder);
        Directory.CreateDirectory(missingFolder);
        try
        {
            byte[] preset = CreateDspCountFixture(2, false, 2);
            string indexText = "0000;Gain\n0001;Drive\n0002;Amp\n0003;Effect";
            byte[] rawSymbols = new byte[] { 0x10, 0x20, 0x30, 0x40, 0x50 };
            string presetPath = Path.Combine(validFolder, "captured-preset.bin");
            string indexPath = Path.Combine(validFolder, "captured-symbols.txt");
            string rawPath = Path.Combine(validFolder, "captured-symbols.bin");
            File.WriteAllBytes(presetPath, preset);
            File.WriteAllText(indexPath, indexText, new UTF8Encoding(true));
            File.WriteAllBytes(rawPath, rawSymbols);
            var rawParsed = PresetDocument.Parse(preset, SymbolTableText.ParseIndex(indexText));
            Assert(rawParsed.IsComplete && !rawParsed.CanEdit && rawParsed.ProvenanceRequired,
                "Direct parsing without file-manifest verification is read-only");
            bool rawParseEditRejected = false;
            try { rawParsed.ReplaceRecord(7, rawParsed.Records[7].WithSingle(0.75f)); }
            catch (InvalidOperationException) { rawParseEditRejected = true; }
            Assert(rawParseEditRejected, "Direct parser API cannot bypass capture provenance");
            string manifestPath = Path.Combine(validFolder, "AmpAll_CaptureManifest_test.txt");
            string manifest = String.Join(Environment.NewLine, new[] {
                "SchemaVersion=1",
                "CaptureUtc=2026-12-02T00:00:00.0000000Z",
                "ComPort=COM_TEST",
                "ActivePresetIndex=-1",
                "LibrarianFirmware=0x02600000",
                "EditorFirmware=0x02600000",
                "FirmwareVersionUInt32=39845888",
                "SymbolCount=4",
                "SymbolTableCrc32=0x" + ComputeCrc32(rawSymbols).ToString("X8", CultureInfo.InvariantCulture),
                "PresetFile=" + Path.GetFileName(presetPath),
                "PresetLength=" + preset.Length.ToString(CultureInfo.InvariantCulture),
                "PresetSha256=" + ComputeSha256(preset),
                "SymbolTableRawFile=" + Path.GetFileName(rawPath),
                "SymbolTableRawLength=" + rawSymbols.Length.ToString(CultureInfo.InvariantCulture),
                "SymbolTableRawSha256=" + ComputeSha256(rawSymbols),
                "SymbolIndexFile=" + Path.GetFileName(indexPath),
                "SymbolIndexLength=" + new FileInfo(indexPath).Length.ToString(CultureInfo.InvariantCulture),
                "SymbolIndexSha256=" + ComputeSha256(File.ReadAllBytes(indexPath))
            });
            File.WriteAllText(manifestPath, manifest + Environment.NewLine, new UTF8Encoding(true));

            // Independent negative cases exercise every remaining manifest binding:
            // text index SHA-256, raw symbol table SHA-256/CRC, and firmware agreement.
            string indexHash = ComputeSha256(File.ReadAllBytes(indexPath));
            string rawHash = ComputeSha256(rawSymbols);
            string[] negativeCases = { "index-hash", "raw-symbol-hash", "firmware-mismatch" };
            foreach (string caseName in negativeCases)
            {
                string caseFolder = Path.Combine(root, caseName);
                Directory.CreateDirectory(caseFolder);
                string casePreset = Path.Combine(caseFolder, Path.GetFileName(presetPath));
                string caseIndex = Path.Combine(caseFolder, Path.GetFileName(indexPath));
                string caseRaw = Path.Combine(caseFolder, Path.GetFileName(rawPath));
                File.WriteAllBytes(casePreset, preset);
                File.WriteAllText(caseIndex, indexText, new UTF8Encoding(true));
                File.WriteAllBytes(caseRaw, rawSymbols);
                string invalidManifest = manifest;
                if (caseName == "index-hash")
                    invalidManifest = invalidManifest.Replace("SymbolIndexSha256=" + indexHash,
                        "SymbolIndexSha256=" + new String('0', 64));
                else if (caseName == "raw-symbol-hash")
                    invalidManifest = invalidManifest.Replace("SymbolTableRawSha256=" + rawHash,
                        "SymbolTableRawSha256=" + new String('0', 64));
                else
                    invalidManifest = invalidManifest.Replace("EditorFirmware=0x02600000",
                        "EditorFirmware=0x02600001");
                File.WriteAllText(Path.Combine(caseFolder, "AmpAll_CaptureManifest_" + caseName + ".txt"),
                    invalidManifest + Environment.NewLine, new UTF8Encoding(true));
                var rejected = PresetFileStore.Load(casePreset, caseIndex);
                Assert(rejected.IsComplete && !rejected.ProvenanceVerified && !rejected.CanEdit,
                    "Manifest " + caseName + " mismatch forces read-only inspection");
            }

            var verified = PresetFileStore.Load(presetPath, indexPath);
            Assert(verified.ProvenanceRequired && verified.ProvenanceVerified && verified.CanEdit,
                "Matching capture manifest verifies preset and symbol index provenance: " + String.Join(" ", verified.ProvenanceIssues));
            var edited = verified.ReplaceRecord(7, verified.Records[7].WithSingle(0.75f));
            string outputPath = Path.Combine(validFolder, "verified-edited.bin");
            PresetFileStore.SaveNewFile(edited, outputPath);
            Assert(File.Exists(outputPath), "Verified capture permits model edit and create-new save");

            byte[] changedPreset = (byte[])preset.Clone();
            changedPreset[changedPreset.Length - 1] ^= 0x01;
            File.WriteAllBytes(presetPath, changedPreset);
            var tampered = PresetFileStore.Load(presetPath, indexPath);
            Assert(tampered.ProvenanceRequired && !tampered.ProvenanceVerified && !tampered.CanEdit,
                "Preset SHA-256 mismatch forces read-only inspection");
            bool tamperEditRejected = false;
            try { tampered.ReplaceRecord(7, tampered.Records[7].WithSingle(0.5f)); }
            catch (InvalidOperationException) { tamperEditRejected = true; }
            Assert(tamperEditRejected, "Model-level edits are blocked after provenance hash mismatch");

            string missingPreset = Path.Combine(missingFolder, "legacy.bin");
            string missingIndex = Path.Combine(missingFolder, "legacy-symbols.txt");
            File.WriteAllBytes(missingPreset, preset);
            File.WriteAllText(missingIndex, indexText, new UTF8Encoding(true));
            var legacy = PresetFileStore.Load(missingPreset, missingIndex);
            Assert(legacy.IsComplete && !legacy.CanEdit && !legacy.ProvenanceVerified,
                "Files without a same-capture manifest remain readable but read-only");
            bool legacySaveRejected = false;
            try { PresetFileStore.SaveNewFile(legacy, Path.Combine(missingFolder, "should-not-exist.bin")); }
            catch (InvalidOperationException) { legacySaveRejected = true; }
            Assert(legacySaveRejected, "SaveNewFile blocks files without verified capture provenance");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static string ComputeSha256(byte[] data)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", String.Empty);
    }

    private static uint ComputeCrc32(byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        return crc ^ 0xFFFFFFFF;
    }

    private static void TestPrimitiveTypeEdits()
    {
        var bytes = new List<byte>();
        Add(bytes, 10, 1, BitConverter.GetBytes(1));
        Add(bytes, 11, 2, BitConverter.GetBytes(Int32.MinValue));
        Add(bytes, 12, 7, BitConverter.GetBytes(unchecked((int)0x89ABCDEF)));
        Add(bytes, 13, 4, Encoding.ASCII.GetBytes("Original\0"));
        var source = bytes.ToArray();
        var doc = PresetDocument.ParseForTesting(source, null);
        Assert(doc.IsComplete && doc.Records.Count == 4, "Primitive type fixture parses completely");
        bool booleanIntSetterRejected = false;
        try { doc.Records[0].WithInt32(2); }
        catch (InvalidOperationException) { booleanIntSetterRejected = true; }
        Assert(booleanIntSetterRejected, "WithInt32 rejects Boolean records");
        bool enumIntSetterRejected = false;
        try { doc.Records[2].WithInt32(2); }
        catch (InvalidOperationException) { enumIntSetterRejected = true; }
        Assert(enumIntSetterRejected, "WithInt32 rejects Enum records");

        var boolFalse = doc.ReplaceRecord(0, doc.Records[0].WithBoolean(false));
        var boolFalseParsed = PresetDocument.ParseForTesting(boolFalse.ToByteArray(), null);
        Assert(boolFalseParsed.Records[0].BooleanValue == false &&
            Equal(boolFalseParsed.Records[0].RawPayload, BitConverter.GetBytes(0)),
            "Boolean false is serialized as canonical zero");
        var boolTrue = doc.ReplaceRecord(0, doc.Records[0].WithBoolean(true));
        var boolTrueParsed = PresetDocument.ParseForTesting(boolTrue.ToByteArray(), null);
        Assert(boolTrueParsed.Records[0].BooleanValue &&
            Equal(boolTrueParsed.Records[0].RawPayload, BitConverter.GetBytes(1)),
            "Boolean true is serialized as canonical one");

        var intMin = doc.ReplaceRecord(1, doc.Records[1].WithInt32(Int32.MinValue));
        var intMax = intMin.ReplaceRecord(1, intMin.Records[1].WithInt32(Int32.MaxValue));
        var intParsed = PresetDocument.ParseForTesting(intMax.ToByteArray(), null);
        Assert(intParsed.Records[1].Int32Value == Int32.MaxValue,
            "Int32 maximum survives edit, serialization and parse");
        var intMinParsed = PresetDocument.ParseForTesting(intMin.ToByteArray(), null);
        Assert(intMinParsed.Records[1].Int32Value == Int32.MinValue,
            "Int32 minimum survives edit, serialization and parse");

        var enumValue = unchecked((int)0xFEDCBA98);
        var enumEdit = doc.ReplaceRecord(2, doc.Records[2].WithEnum(enumValue));
        var enumParsed = PresetDocument.ParseForTesting(enumEdit.ToByteArray(), null);
        Assert(enumParsed.Records[2].IsEnum && enumParsed.Records[2].Int32Value == enumValue,
            "Enum edit preserves the complete signed 32-bit payload");

        var textReplacement = doc.Records[3].WithText("X");
        Assert(textReplacement.TextValue == "X" &&
            textReplacement.RawPayload[textReplacement.RawPayload.Length - 1] == 0,
            "Text record factory creates a NUL-terminated replacement");
        bool genericTextEditRejected = false;
        try { doc.ReplaceRecord(3, textReplacement); }
        catch (InvalidOperationException) { genericTextEditRejected = true; }
        Assert(genericTextEditRejected, "Unclassified type-4 records cannot be changed through the document model");
        Assert(Equal(doc.ToByteArray(), source),
            "Rejected generic text edit leaves the original document byte-exact");
    }


    private static void TestParserBoundaryMatrix()
    {
        for (int headerLength = 1; headerLength < 6; headerLength++)
        {
            byte[] truncatedHeader = new byte[headerLength];
            for (int i = 0; i < truncatedHeader.Length; i++) truncatedHeader[i] = (byte)(0xA0 + i);
            var parsed = PresetDocument.ParseForTesting(truncatedHeader, null);
            Assert(!parsed.IsComplete && parsed.Records.Count == 0,
                "Every partial record-header length is rejected: " + headerLength);
            Assert(Equal(parsed.TrailingBytes, truncatedHeader),
                "Every partial record-header byte is preserved: " + headerLength);
            Assert(Equal(parsed.ToByteArray(), truncatedHeader),
                "Every partial record-header round-trips: " + headerLength);
        }

        for (int payloadLength = 0; payloadLength < 4; payloadLength++)
        {
            var bytes = new List<byte>();
            Add(bytes, 123, 2, new byte[payloadLength]);
            byte[] fixture = bytes.ToArray();
            var parsed = PresetDocument.ParseForTesting(fixture, null);
            Assert(!parsed.IsComplete && parsed.Records.Count == 0,
                "Every truncated fixed-width payload is rejected: " + payloadLength);
            Assert(Equal(parsed.TrailingBytes, fixture),
                "Every truncated fixed-width payload is preserved: " + payloadLength);
        }

        for (int lengthBytes = 0; lengthBytes < 4; lengthBytes++)
        {
            var bytes = new List<byte>();
            bytes.AddRange(BitConverter.GetBytes(123));
            bytes.AddRange(BitConverter.GetBytes((ushort)4));
            byte[] prefix = BitConverter.GetBytes(3);
            for (int i = 0; i < lengthBytes; i++) bytes.Add(prefix[i]);
            byte[] fixture = bytes.ToArray();
            var parsed = PresetDocument.ParseForTesting(fixture, null);
            Assert(!parsed.IsComplete && parsed.Records.Count == 0,
                "Every truncated text-length prefix is rejected: " + lengthBytes);
            Assert(Equal(parsed.TrailingBytes, fixture),
                "Every truncated text-length prefix is preserved: " + lengthBytes);
        }

        foreach (int invalidLength in new[] { -1, Int32.MinValue, 1, Int32.MaxValue })
        {
            var bytes = new List<byte>();
            bytes.AddRange(BitConverter.GetBytes(123));
            bytes.AddRange(BitConverter.GetBytes((ushort)4));
            bytes.AddRange(BitConverter.GetBytes(invalidLength));
            byte[] fixture = bytes.ToArray();
            var parsed = PresetDocument.ParseForTesting(fixture, null);
            Assert(!parsed.IsComplete && parsed.Records.Count == 0,
                "Invalid text length is rejected: " + invalidLength);
            Assert(Equal(parsed.TrailingBytes, fixture),
                "Invalid text length bytes are preserved: " + invalidLength);
        }

        var emptyTextBytes = new List<byte>();
        Add(emptyTextBytes, 200, 4, new byte[0]);
        var emptyText = PresetDocument.ParseForTesting(emptyTextBytes.ToArray(), null);
        Assert(emptyText.IsComplete && emptyText.Records.Count == 1 && emptyText.Records[0].TextValue == String.Empty,
            "Zero-length text payload parses as an empty value");
        Assert(Equal(emptyText.ToByteArray(), emptyTextBytes.ToArray()),
            "Zero-length text payload round-trips byte-for-byte");

        var unterminatedTextBytes = new List<byte>();
        Add(unterminatedTextBytes, 201, 4, Encoding.ASCII.GetBytes("ABC"));
        var unterminatedText = PresetDocument.ParseForTesting(unterminatedTextBytes.ToArray(), null);
        Assert(unterminatedText.IsComplete && unterminatedText.Records[0].TextValue == "ABC",
            "Text payload without a NUL terminator is parsed without inventing bytes");
        Assert(Equal(unterminatedText.ToByteArray(), unterminatedTextBytes.ToArray()),
            "Text payload without a NUL terminator is preserved exactly");

        var validThenUnknown = new List<byte>();
        Add(validThenUnknown, 202, 2, BitConverter.GetBytes(42));
        validThenUnknown.AddRange(BitConverter.GetBytes(203));
        validThenUnknown.AddRange(BitConverter.GetBytes((ushort)99));
        validThenUnknown.Add(0xDE);
        byte[] mixedFixture = validThenUnknown.ToArray();
        var mixed = PresetDocument.ParseForTesting(mixedFixture, null);
        Assert(!mixed.IsComplete && mixed.Records.Count == 1 && mixed.Records[0].Int32Value == 42,
            "Valid records before an unsupported record remain available");
        byte[] unsupportedTail = new byte[mixedFixture.Length - mixed.Records[0].EncodedLength];
        Array.Copy(mixedFixture, mixed.Records[0].EncodedLength, unsupportedTail, 0, unsupportedTail.Length);
        Assert(Equal(mixed.TrailingBytes, unsupportedTail),
            "Unsupported record and following bytes are preserved as the exact tail");
        Assert(Equal(mixed.ToByteArray(), mixedFixture),
            "Valid prefix plus unsupported tail round-trips byte-for-byte");

        var unknownNegativeKey = new List<byte>();
        Add(unknownNegativeKey, unchecked((int)0x81234567), 2, BitConverter.GetBytes(-7654321));
        var negativeKeyDoc = PresetDocument.ParseForTesting(unknownNegativeKey.ToArray(), null);
        Assert(negativeKeyDoc.IsComplete && negativeKeyDoc.Records[0].KeyName == "KEY:0x81234567",
            "Unknown negative key retains its unsigned hexadecimal identity");
        Assert(Equal(negativeKeyDoc.ToByteArray(), unknownNegativeKey.ToArray()),
            "Unknown negative key record round-trips byte-for-byte");
    }

    private static void TestMalformedSymbolIndexes()
    {
        bool duplicateRejected = false;
        try { SymbolTableText.ParseIndex("0000;Gain\n0000;Delay\n"); }
        catch (FormatException) { duplicateRejected = true; }
        Assert(duplicateRejected, "Duplicate symbol IDs are rejected");

        bool gapRejected = false;
        try { SymbolTableText.ParseIndex("0000;Gain\n0002;GuitarProc\n"); }
        catch (FormatException) { gapRejected = true; }
        Assert(gapRejected, "Non-contiguous symbol IDs are rejected");

        bool malformedRejected = false;
        try { SymbolTableText.ParseIndex("0000;Gain\ninvalid;Delay\n"); }
        catch (FormatException) { malformedRejected = true; }
        Assert(malformedRejected, "Malformed symbol ID is rejected");

        bool emptyRejected = false;
        try { SymbolTableText.ParseIndex(String.Empty); }
        catch (FormatException) { emptyRejected = true; }
        Assert(emptyRejected, "Empty symbol index is rejected");
    }

    private static void TestSectionEndResetsSection(IList<string> names)
    {
        var bytes = new List<byte>();
        Add(bytes, Int32.MinValue, 2, BitConverter.GetBytes(1));
        Add(bytes, Int32.MinValue + 3, 7, BitConverter.GetBytes(2));
        Add(bytes, Int32.MinValue + 2, 0, new byte[0]);
        // A BLOCK marker after SECTION_END must not inherit the old DSP section state.
        Add(bytes, Int32.MinValue + 3, 7, BitConverter.GetBytes(2));
        Add(bytes, Int32.MinValue + 2, 0, new byte[0]);
        var doc = PresetDocument.ParseForTesting(bytes.ToArray(), names);
        Assert(doc.IsComplete, "SECTION_END fixture parses completely");
        Assert(doc.Blocks.Count == 1, "SECTION_END resets the active section before later markers");
    }

    private static void TestAmbiguousSymbolResolution()
    {
        // Duplicate names are retained by ID but are not safe for named lookup.
        var names = new List<string> { "Gain", "Drive", "Drive", "Amp", "" };
        var bytes = new List<byte>();
        Add(bytes, Int32.MinValue, 2, BitConverter.GetBytes(2));
        Add(bytes, 0, 4, Encoding.ASCII.GetBytes("Known Name\0"));
        Add(bytes, Int32.MinValue + 2, 0, new byte[0]);
        Add(bytes, Int32.MinValue, 2, BitConverter.GetBytes(1));
        Add(bytes, Int32.MinValue + 3, 7, BitConverter.GetBytes(3));
        Add(bytes, Int32.MinValue + 5, 7, BitConverter.GetBytes(1));
        Add(bytes, 1, 3, BitConverter.GetBytes(0.5f));
        Add(bytes, 2, 3, BitConverter.GetBytes(0.25f));
        Add(bytes, 99, 3, BitConverter.GetBytes(0.75f));
        Add(bytes, 4, 3, BitConverter.GetBytes(0.125f));
        Add(bytes, Int32.MinValue + 2, 0, new byte[0]);

        var source = bytes.ToArray();
        var doc = PresetDocument.ParseForTesting(source, names);
        Assert(doc.IsComplete && doc.CanEdit, "Ambiguous symbol metadata does not invalidate byte structure");
        Assert(doc.Name == "Known Name", "A unique preset-name symbol remains resolvable");
        Assert(doc.Blocks.Count == 1 && doc.Blocks[0].BlockName == "Amp",
            "A unique block symbol resolves despite unrelated duplicate names");
        Assert(doc.Blocks[0].FlowName == null, "Duplicate flow symbol remains unresolved");
        Assert(doc.Records[6].SymbolName == null && doc.Records[7].SymbolName == null,
            "All IDs sharing a duplicate symbol name remain unresolved");
        Assert(doc.Records[8].SymbolName == null && doc.Records[9].SymbolName == null,
            "Out-of-range and empty-name symbol IDs remain unresolved");
        Assert(doc.Records[6].KeyName == "SYM#1" && doc.Records[8].KeyName == "SYM#99",
            "Unresolved IDs retain explicit raw-key labels");
        Assert(doc.FindParameter("Amp", "Drive") == null,
            "Named parameter lookup never picks an arbitrary duplicate symbol");
        Assert(doc.SymbolResolutionIssues.Count >= 4,
            "Duplicate, empty, and unresolved symbol mappings expose diagnostics");
        Assert(Equal(doc.ToByteArray(), source),
            "Ambiguous symbol resolution preserves all original bytes");

        bool emptyNameRejected = false;
        try { SymbolTableText.ParseIndex("0000;Gain\n0001;\n"); }
        catch (FormatException) { emptyNameRejected = true; }
        Assert(emptyNameRejected, "Text symbol index rejects an empty symbol name");
    }

    private static void TestDuplicateNamedLookupTargets()
    {
        var names = new List<string> { "Drive", "Amp", "Effect" };

        var duplicateParameters = new List<byte>();
        Add(duplicateParameters, Int32.MinValue, 2, BitConverter.GetBytes(1));
        Add(duplicateParameters, Int32.MinValue + 3, 7, BitConverter.GetBytes(1));
        Add(duplicateParameters, Int32.MinValue + 5, 7, BitConverter.GetBytes(2));
        Add(duplicateParameters, Int32.MinValue + 6, 2, BitConverter.GetBytes(2));
        Add(duplicateParameters, 0, 3, BitConverter.GetBytes(0.5f));
        Add(duplicateParameters, 0, 3, BitConverter.GetBytes(0.25f));
        Add(duplicateParameters, Int32.MinValue + 2, 0, new byte[0]);
        var parameterDoc = PresetDocument.ParseForTesting(duplicateParameters.ToArray(), names);
        Assert(parameterDoc.CanEdit, "Duplicate parameter lookup fixture remains structurally editable");
        Assert(parameterDoc.FindParameter("Amp", "Drive") == null,
            "Named lookup refuses two records with the same parameter identity");

        var duplicateBlocks = new List<byte>();
        Add(duplicateBlocks, Int32.MinValue, 2, BitConverter.GetBytes(1));
        Add(duplicateBlocks, Int32.MinValue + 3, 7, BitConverter.GetBytes(1));
        Add(duplicateBlocks, Int32.MinValue + 5, 7, BitConverter.GetBytes(2));
        Add(duplicateBlocks, Int32.MinValue + 6, 2, BitConverter.GetBytes(1));
        Add(duplicateBlocks, 0, 3, BitConverter.GetBytes(0.5f));
        Add(duplicateBlocks, Int32.MinValue + 3, 7, BitConverter.GetBytes(1));
        Add(duplicateBlocks, Int32.MinValue + 5, 7, BitConverter.GetBytes(2));
        Add(duplicateBlocks, Int32.MinValue + 6, 2, BitConverter.GetBytes(1));
        Add(duplicateBlocks, 0, 3, BitConverter.GetBytes(0.25f));
        Add(duplicateBlocks, Int32.MinValue + 2, 0, new byte[0]);
        var blockDoc = PresetDocument.ParseForTesting(duplicateBlocks.ToArray(), names);
        Assert(blockDoc.CanEdit && blockDoc.Blocks.Count == 2,
            "Duplicate block lookup fixture remains structurally editable");
        Assert(blockDoc.FindParameter("Amp", "Drive") == null,
            "Named lookup refuses two blocks with the same block identity");
    }

    private static void TestMissingSymbolIndex(byte[] source)
    {
        // Symbol metadata is optional; raw records and structural views remain usable without it.
        var doc = PresetDocument.ParseForTesting(source, null);
        Assert(doc.Records[7].SymbolName == null, "Missing symbol index leaves parameter name unresolved");
        Assert(doc.Blocks.Count == 1, "Missing symbol index preserves block structure");
        Assert(doc.Blocks[0].BlockName == null && doc.Blocks[0].FlowName == null,
            "Missing symbol index leaves block and flow names unresolved");
        Assert(doc.FindParameter("GuitarProc", "Delay") == null,
            "Named lookup safely returns no match without symbol metadata");
        Assert(doc.PresetNameRecordIndex == -1 && doc.Name == String.Empty,
            "Missing symbol metadata does not guess a preset-name record");
        bool renameWithoutSymbolsRejected = false;
        try { doc.WithName("Unsafe Guess"); }
        catch (InvalidOperationException) { renameWithoutSymbolsRejected = true; }
        Assert(renameWithoutSymbolsRejected, "Preset rename requires a uniquely identified symbol record");
    }

    private static void TestMalformedRecords(IList<string> names)
    {
        byte[] fixedTruncated = new byte[8];
        BitConverter.GetBytes(123).CopyTo(fixedTruncated, 0);
        BitConverter.GetBytes((ushort)3).CopyTo(fixedTruncated, 4);
        fixedTruncated[6] = 0xAA; fixedTruncated[7] = 0xBB;
        var fixedDoc = PresetDocument.ParseForTesting(fixedTruncated, names);
        Assert(!fixedDoc.IsComplete && fixedDoc.Records.Count == 0, "Truncated fixed-width record rejected");
        Assert(Equal(fixedDoc.TrailingBytes, fixedTruncated), "Truncated fixed-width tail preserved");

        byte[] textTruncated = new byte[10];
        BitConverter.GetBytes(123).CopyTo(textTruncated, 0);
        BitConverter.GetBytes((ushort)4).CopyTo(textTruncated, 4);
        textTruncated[6] = 8;
        var textDoc = PresetDocument.ParseForTesting(textTruncated, names);
        Assert(!textDoc.IsComplete && textDoc.Records.Count == 0, "Truncated text payload rejected");
        Assert(Equal(textDoc.TrailingBytes, textTruncated), "Truncated text tail preserved");

        byte[] textLengthTruncated = new byte[8];
        BitConverter.GetBytes(123).CopyTo(textLengthTruncated, 0);
        BitConverter.GetBytes((ushort)4).CopyTo(textLengthTruncated, 4);
        textLengthTruncated[6] = 1;
        var textLengthDoc = PresetDocument.ParseForTesting(textLengthTruncated, names);
        Assert(!textLengthDoc.IsComplete && textLengthDoc.Records.Count == 0, "Incomplete text length rejected");
        Assert(Equal(textLengthDoc.TrailingBytes, textLengthTruncated), "Incomplete length tail preserved");

        byte[] unknownType = new byte[7];
        BitConverter.GetBytes(123).CopyTo(unknownType, 0);
        BitConverter.GetBytes((ushort)9).CopyTo(unknownType, 4);
        unknownType[6] = 0xFE;
        var unknownDoc = PresetDocument.ParseForTesting(unknownType, names);
        Assert(!unknownDoc.IsComplete && unknownDoc.Records.Count == 0, "Unsupported record type rejected");
        Assert(Equal(unknownDoc.TrailingBytes, unknownType), "Unsupported type tail preserved");
    }

    private static void TestPresetNameResolution(IList<string> names)
    {
        var bytes = new List<byte>();
        // An unrelated DSP text value appears before the preset-info section.
        Add(bytes, Int32.MinValue, 2, BitConverter.GetBytes(1));
        Add(bytes, 1, 4, Encoding.ASCII.GetBytes("DSP text\0"));
        Add(bytes, Int32.MinValue + 2, 0, new byte[0]);
        Add(bytes, Int32.MinValue, 2, BitConverter.GetBytes(2));
        Add(bytes, 0, 4, Encoding.ASCII.GetBytes("Confirmed Name\0"));
        Add(bytes, Int32.MinValue + 2, 0, new byte[0]);
        var doc = PresetDocument.ParseForTesting(bytes.ToArray(), names);
        Assert(doc.IsComplete && doc.PresetNameRecordIndex == 4,
            "Preset name is identified by SYM:Gain in the PS section, not the first text record");
        Assert(doc.Name == "Confirmed Name", "Confirmed preset name is exposed");
        var renamed = doc.WithName("Renamed Tone");
        Assert(renamed.Name == "Renamed Tone", "WithName changes the confirmed PS name record");
        Assert(renamed.Records[1].TextValue == "DSP text",
            "Renaming leaves an unrelated earlier DSP text record unchanged");

        var wrongSectionBytes = new List<byte>();
        Add(wrongSectionBytes, Int32.MinValue, 2, BitConverter.GetBytes(1));
        Add(wrongSectionBytes, 0, 4, Encoding.ASCII.GetBytes("Not a preset name\0"));
        Add(wrongSectionBytes, Int32.MinValue + 2, 0, new byte[0]);
        var wrongSection = PresetDocument.ParseForTesting(wrongSectionBytes.ToArray(), names);
        Assert(wrongSection.PresetNameRecordIndex == -1 && wrongSection.Name == String.Empty,
            "SYM:Gain text outside the PS section is not treated as the preset name");

        var duplicateBytes = new List<byte>();
        Add(duplicateBytes, Int32.MinValue, 2, BitConverter.GetBytes(2));
        Add(duplicateBytes, 0, 4, Encoding.ASCII.GetBytes("First Name\0"));
        Add(duplicateBytes, 0, 4, Encoding.ASCII.GetBytes("Second Name\0"));
        Add(duplicateBytes, Int32.MinValue + 2, 0, new byte[0]);
        var duplicate = PresetDocument.ParseForTesting(duplicateBytes.ToArray(), names);
        Assert(duplicate.PresetNameRecordIndex == -1 && duplicate.Name == String.Empty,
            "Ambiguous duplicate SYM:Gain text records disable preset renaming");
        bool ambiguousRenameRejected = false;
        try { duplicate.WithName("Must Not Guess"); }
        catch (InvalidOperationException) { ambiguousRenameRejected = true; }
        Assert(ambiguousRenameRejected, "Ambiguous preset-name candidates are not renamed");
    }

    private static void TestMalformedSectionMarker(IList<string> names)
    {
        // A SECTION marker with a non-Int32 type must not throw during block-view enumeration.
        byte[] malformedSection = new byte[6];
        BitConverter.GetBytes(Int32.MinValue).CopyTo(malformedSection, 0);
        BitConverter.GetBytes((ushort)0).CopyTo(malformedSection, 4);
        var doc = PresetDocument.ParseForTesting(malformedSection, names);
        Assert(doc.IsComplete && doc.Records.Count == 1, "Malformed SECTION marker remains byte-complete");
        Assert(!doc.IsStructurallyValid && !doc.CanEdit, "Malformed SECTION marker is not editable");
        Assert(doc.Blocks.Count == 0, "Malformed SECTION marker safely resets section without throwing");
    }

    private static void TestStructureValidation(IList<string> names)
    {
        var valid = PresetDocument.ParseForTesting(CreateDspCountFixture(2, false, 2), names);
        Assert(valid.IsComplete && valid.IsStructurallyValid && valid.CanEdit,
            "DSP PARAM_COUNT matching two following parameters is valid");
        Assert(valid.Blocks.Count == 1 && valid.Blocks[0].Parameters.Count == 2,
            "Validated DSP count matches the block view parameter count");
        bool invalidCountEditRejected = false;
        try { valid.ReplaceRecord(6, valid.Records[6].WithInt32(1)); }
        catch (InvalidOperationException) { invalidCountEditRejected = true; }
        Assert(invalidCountEditRejected, "An edit that breaks PARAM_COUNT is rejected");
        var validParameterEdit = valid.ReplaceRecord(7, valid.Records[7].WithSingle(0.75f));
        Assert(validParameterEdit.CanEdit, "A parameter edit that preserves PARAM_COUNT remains editable");

        var mismatch = PresetDocument.ParseForTesting(CreateDspCountFixture(1, false, 2), names);
        Assert(mismatch.IsComplete && !mismatch.IsStructurallyValid && !mismatch.CanEdit,
            "A byte-complete DSP block with mismatched PARAM_COUNT is read-only");
        Assert(mismatch.StructureIssues.Count > 0, "PARAM_COUNT mismatch exposes a diagnostic");
        Assert(Equal(mismatch.ToByteArray(), mismatch.OriginalBytes),
            "Structurally inconsistent document remains byte-exact for read-only inspection");
        bool mismatchRenameRejected = false;
        try { mismatch.WithName("Must Not Rename"); }
        catch (InvalidOperationException) { mismatchRenameRejected = true; }
        Assert(mismatchRenameRejected, "PARAM_COUNT mismatch blocks WithName");
        bool mismatchEditRejected = false;
        try { mismatch.ReplaceRecord(7, mismatch.Records[7].WithSingle(0.25f)); }
        catch (InvalidOperationException) { mismatchEditRejected = true; }
        Assert(mismatchEditRejected, "PARAM_COUNT mismatch blocks model-level edits");

        var negative = PresetDocument.ParseForTesting(CreateDspCountFixture(-1, false, 2), names);
        Assert(!negative.IsStructurallyValid, "Negative PARAM_COUNT is invalid");

        var late = PresetDocument.ParseForTesting(CreateDspCountFixture(2, true, 2), names);
        Assert(!late.IsStructurallyValid, "PARAM_COUNT after parameters is invalid");

        var wrongType = PresetDocument.ParseForTesting(CreateDspCountFixture(2, false, 1), names);
        Assert(!wrongType.IsStructurallyValid, "PARAM_COUNT with non-Int32 type is invalid");

        var duplicateBytes = new List<byte>();
        Add(duplicateBytes, Int32.MinValue, 2, BitConverter.GetBytes(1));
        Add(duplicateBytes, Int32.MinValue + 3, 7, BitConverter.GetBytes(2));
        Add(duplicateBytes, Int32.MinValue + 6, 2, BitConverter.GetBytes(0));
        Add(duplicateBytes, Int32.MinValue + 6, 2, BitConverter.GetBytes(0));
        Add(duplicateBytes, Int32.MinValue + 2, 0, new byte[0]);
        var duplicate = PresetDocument.ParseForTesting(duplicateBytes.ToArray(), names);
        Assert(!duplicate.IsStructurallyValid, "Duplicate PARAM_COUNT markers are invalid");

        var wrongBlockTypeBytes = new List<byte>();
        Add(wrongBlockTypeBytes, Int32.MinValue, 2, BitConverter.GetBytes(1));
        Add(wrongBlockTypeBytes, Int32.MinValue + 3, 2, BitConverter.GetBytes(2));
        Add(wrongBlockTypeBytes, Int32.MinValue + 2, 0, new byte[0]);
        var wrongBlockType = PresetDocument.ParseForTesting(wrongBlockTypeBytes.ToArray(), names);
        Assert(wrongBlockType.IsComplete && !wrongBlockType.IsStructurallyValid,
            "BLOCK marker with non-enum payload is byte-complete but structurally invalid");

        var wrongFlowBytes = new List<byte>();
        Add(wrongFlowBytes, Int32.MinValue, 2, BitConverter.GetBytes(1));
        Add(wrongFlowBytes, Int32.MinValue + 3, 7, BitConverter.GetBytes(2));
        Add(wrongFlowBytes, Int32.MinValue + 5, 2, BitConverter.GetBytes(3));
        Add(wrongFlowBytes, Int32.MinValue + 2, 0, new byte[0]);
        Assert(!PresetDocument.ParseForTesting(wrongFlowBytes.ToArray(), names).IsStructurallyValid,
            "FLOW marker with non-enum payload is invalid");

        var wrongEndBytes = new List<byte>();
        Add(wrongEndBytes, Int32.MinValue, 2, BitConverter.GetBytes(1));
        Add(wrongEndBytes, Int32.MinValue + 3, 7, BitConverter.GetBytes(2));
        Add(wrongEndBytes, Int32.MinValue + 2, 2, BitConverter.GetBytes(0));
        Assert(!PresetDocument.ParseForTesting(wrongEndBytes.ToArray(), names).IsStructurallyValid,
            "SECTION_END marker with a payload is invalid");

        var multiBlockBytes = new List<byte>();
        Add(multiBlockBytes, Int32.MinValue, 2, BitConverter.GetBytes(1));
        Add(multiBlockBytes, Int32.MinValue + 3, 7, BitConverter.GetBytes(2));
        Add(multiBlockBytes, Int32.MinValue + 5, 7, BitConverter.GetBytes(3));
        Add(multiBlockBytes, Int32.MinValue + 6, 2, BitConverter.GetBytes(2));
        Add(multiBlockBytes, 0, 3, BitConverter.GetBytes(0.5f));
        Add(multiBlockBytes, unchecked((int)0x80000004), 0, new byte[0]);
        Add(multiBlockBytes, 1, 1, BitConverter.GetBytes(1));
        Add(multiBlockBytes, Int32.MinValue + 3, 7, BitConverter.GetBytes(4));
        Add(multiBlockBytes, Int32.MinValue + 5, 7, BitConverter.GetBytes(3));
        Add(multiBlockBytes, Int32.MinValue + 6, 2, BitConverter.GetBytes(1));
        Add(multiBlockBytes, 2, 3, BitConverter.GetBytes(0.25f));
        Add(multiBlockBytes, Int32.MinValue + 2, 0, new byte[0]);
        var multiBlock = PresetDocument.ParseForTesting(multiBlockBytes.ToArray(), names);
        Assert(multiBlock.IsStructurallyValid && multiBlock.Blocks.Count == 2,
            "PARAM_COUNT is checked independently for each block and unknown negative markers are not counted");
    }

    private static byte[] CreateDspCountFixture(int declaredCount, bool placeCountAfterParameters, ushort countType)
    {
        var bytes = new List<byte>();
        Add(bytes, Int32.MinValue, 2, BitConverter.GetBytes(2));
        Add(bytes, 0, 4, Encoding.ASCII.GetBytes("Structure Fixture\0"));
        Add(bytes, Int32.MinValue + 2, 0, new byte[0]);
        Add(bytes, Int32.MinValue, 2, BitConverter.GetBytes(1));
        Add(bytes, Int32.MinValue + 3, 7, BitConverter.GetBytes(2));
        Add(bytes, Int32.MinValue + 5, 7, BitConverter.GetBytes(3));
        if (!placeCountAfterParameters)
            Add(bytes, Int32.MinValue + 6, countType, BitConverter.GetBytes(declaredCount));
        Add(bytes, 0, 3, BitConverter.GetBytes(0.5f));
        Add(bytes, 1, 1, BitConverter.GetBytes(1));
        if (placeCountAfterParameters)
            Add(bytes, Int32.MinValue + 6, countType, BitConverter.GetBytes(declaredCount));
        Add(bytes, Int32.MinValue + 2, 0, new byte[0]);
        return bytes.ToArray();
    }

    private static void Add(List<byte> target, int key, ushort type, byte[] payload)
    {
        target.AddRange(BitConverter.GetBytes(key));
        target.AddRange(BitConverter.GetBytes(type));
        if (type == 4) target.AddRange(BitConverter.GetBytes(payload.Length));
        target.AddRange(payload);
    }
    private static void AssertSingleRejected(PresetRecord record, float value, string name)
    {
        bool rejected = false;
        try { record.WithSingle(value); }
        catch (ArgumentOutOfRangeException) { rejected = true; }
        Assert(rejected, name);
    }
    private static bool SameSingle(float a, float b)
    {
        return BitConverter.ToInt32(BitConverter.GetBytes(a), 0) ==
            BitConverter.ToInt32(BitConverter.GetBytes(b), 0);
    }
    private static bool Equal(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }
    private static void Assert(bool ok, string name)
    {
        if (!ok) throw new Exception("Preset codec self-test failed: " + name);
    }
}
