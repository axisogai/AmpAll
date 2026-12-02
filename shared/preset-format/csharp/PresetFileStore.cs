using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace AmpAll.PresetFormat
{
    /// <summary>
    /// Local-only preset file operations. SaveNewFile never overwrites an existing file
    /// and has no transport or amplifier dependency.
    /// </summary>
    public static class PresetFileStore
    {
        public static PresetDocument Load(string presetPath, string symbolIndexPath)
        {
            if (String.IsNullOrWhiteSpace(presetPath)) throw new ArgumentException("Preset path is required.", "presetPath");
            if (String.IsNullOrWhiteSpace(symbolIndexPath)) throw new ArgumentException("Symbol index path is required.", "symbolIndexPath");
            byte[] bytes = File.ReadAllBytes(presetPath);
            string index = File.ReadAllText(symbolIndexPath, Encoding.UTF8);
            var symbols = SymbolTableText.ParseIndex(index);
            var document = PresetDocument.Parse(bytes, symbols);

            string provenanceIssue;
            bool verified = VerifyCaptureManifest(presetPath, symbolIndexPath, symbols.Count, out provenanceIssue);
            return document.WithProvenanceVerification(verified, provenanceIssue);
        }

        private static bool VerifyCaptureManifest(string presetPath, string symbolIndexPath, int symbolCount, out string issue)
        {
            issue = "Nenhum manifesto AmpAll_CaptureManifest_*.txt foi encontrado para comprovar que preset e índice pertencem à mesma captura.";
            string presetFull = Path.GetFullPath(presetPath);
            string symbolFull = Path.GetFullPath(symbolIndexPath);
            string folder = Path.GetDirectoryName(presetFull) ?? String.Empty;
            string symbolFolder = Path.GetDirectoryName(symbolFull) ?? String.Empty;
            if (!String.Equals(folder, symbolFolder, StringComparison.OrdinalIgnoreCase))
            {
                issue = "Preset e índice de símbolos estão em pastas diferentes; a proveniência não pode ser comprovada.";
                return false;
            }

            string[] manifests;
            try { manifests = Directory.GetFiles(folder, "AmpAll_CaptureManifest_*.txt", SearchOption.TopDirectoryOnly); }
            catch (Exception ex) { issue = "Não foi possível localizar o manifesto: " + ex.Message; return false; }
            if (manifests.Length == 0) return false;

            int validMatches = 0;
            string lastFailure = String.Empty;
            foreach (string manifestPath in manifests)
            {
                try
                {
                    Dictionary<string, string> values = ReadManifest(manifestPath);
                    string presetName = Required(values, "PresetFile");
                    string indexName = Required(values, "SymbolIndexFile");
                    string rawName = Required(values, "SymbolTableRawFile");
                    if (!IsSimpleFileName(presetName) || !IsSimpleFileName(indexName) || !IsSimpleFileName(rawName))
                        throw new FormatException("O manifesto contém um nome de arquivo inválido.");

                    if (!String.Equals(presetName, Path.GetFileName(presetFull), StringComparison.OrdinalIgnoreCase) ||
                        !String.Equals(indexName, Path.GetFileName(symbolFull), StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (Required(values, "SchemaVersion") != "1")
                        throw new FormatException("Versão de esquema do manifesto não suportada.");
                    if (Required(values, "ActivePresetIndex") != "-1")
                        throw new FormatException("O manifesto não identifica a leitura do preset ativo (-1).");
                    if (String.IsNullOrWhiteSpace(Required(values, "ComPort")))
                        throw new FormatException("Porta COM ausente no manifesto.");

                    uint librarianVersion = ParseHexUInt32(Required(values, "LibrarianFirmware"), "LibrarianFirmware");
                    uint editorVersion = ParseHexUInt32(Required(values, "EditorFirmware"), "EditorFirmware");
                    uint declaredVersion;
                    if (librarianVersion != editorVersion ||
                        !UInt32.TryParse(Required(values, "FirmwareVersionUInt32"), NumberStyles.None,
                            CultureInfo.InvariantCulture, out declaredVersion) || declaredVersion != librarianVersion)
                        throw new FormatException("As versões de firmware do manifesto são divergentes ou inválidas.");

                    int declaredSymbols;
                    if (!Int32.TryParse(Required(values, "SymbolCount"), NumberStyles.None,
                        CultureInfo.InvariantCulture, out declaredSymbols) || declaredSymbols != symbolCount || declaredSymbols < 1)
                        throw new FormatException("A contagem de símbolos do manifesto não corresponde ao índice selecionado.");

                    string presetPathOnDisk = Path.Combine(folder, presetName);
                    string indexPathOnDisk = Path.Combine(folder, indexName);
                    string rawPathOnDisk = Path.Combine(folder, rawName);
                    VerifyFile(presetPathOnDisk, Required(values, "PresetLength"), Required(values, "PresetSha256"), "preset");
                    VerifyFile(indexPathOnDisk, Required(values, "SymbolIndexLength"), Required(values, "SymbolIndexSha256"), "índice de símbolos");
                    VerifyFile(rawPathOnDisk, Required(values, "SymbolTableRawLength"), Required(values, "SymbolTableRawSha256"), "tabela de símbolos binária");

                    string crcText = Required(values, "SymbolTableCrc32");
                    uint expectedCrc = ParseHexUInt32(crcText, "SymbolTableCrc32");
                    uint actualCrc = ComputeCrc32(File.ReadAllBytes(rawPathOnDisk));
                    if (actualCrc != expectedCrc)
                        throw new FormatException("CRC32 da tabela de símbolos binária não confere com o manifesto.");

                    validMatches++;
                }
                catch (Exception ex)
                {
                    lastFailure = ex.Message;
                }
            }

            if (validMatches == 1)
            {
                issue = String.Empty;
                return true;
            }
            if (validMatches > 1)
                issue = "Mais de um manifesto válido corresponde aos mesmos arquivos; proveniência ambígua. Gere uma captura em pasta limpa.";
            else if (!String.IsNullOrEmpty(lastFailure))
                issue = "O manifesto correspondente foi encontrado, mas a validação falhou: " + lastFailure;
            else
                issue = "Não existe manifesto que vincule exatamente os nomes do preset e do índice selecionados.";
            return false;
        }

        private static Dictionary<string, string> ReadManifest(string path)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (String.IsNullOrWhiteSpace(line)) continue;
                int separator = line.IndexOf('=');
                if (separator <= 0) throw new FormatException("Linha inválida no manifesto: " + line);
                string key = line.Substring(0, separator).Trim();
                string value = line.Substring(separator + 1).Trim();
                if (values.ContainsKey(key)) throw new FormatException("Chave duplicada no manifesto: " + key);
                values.Add(key, value);
            }
            return values;
        }

        private static string Required(IDictionary<string, string> values, string key)
        {
            string value;
            if (!values.TryGetValue(key, out value) || String.IsNullOrWhiteSpace(value))
                throw new FormatException("Campo obrigatório ausente no manifesto: " + key);
            return value;
        }

        private static bool IsSimpleFileName(string value)
        {
            return !String.IsNullOrWhiteSpace(value) && value == Path.GetFileName(value) &&
                value != "." && value != "..";
        }

        private static uint ParseHexUInt32(string value, string field)
        {
            if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) value = value.Substring(2);
            uint parsed;
            if (value.Length != 8 || !UInt32.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsed))
                throw new FormatException("Campo hexadecimal inválido no manifesto: " + field);
            return parsed;
        }

        private static void VerifyFile(string path, string lengthText, string expectedHash, string label)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Arquivo da captura ausente: " + label, path);
            long expectedLength;
            if (!Int64.TryParse(lengthText, NumberStyles.None, CultureInfo.InvariantCulture, out expectedLength))
                throw new FormatException("Tamanho inválido no manifesto: " + label);
            var info = new FileInfo(path);
            if (info.Length != expectedLength) throw new FormatException("Tamanho não confere para " + label + ".");
            if (expectedHash.Length != 64) throw new FormatException("SHA-256 inválido no manifesto: " + label);
            string actualHash;
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
                actualHash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", String.Empty);
            if (!String.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new FormatException("SHA-256 não confere para " + label + ".");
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

        /// <summary>
        /// Creates a new local file. Existing files are never replaced.
        /// The caller must explicitly choose a new destination path.
        /// </summary>
        public static void SaveNewFile(PresetDocument document, string destinationPath)
        {
            if (document == null) throw new ArgumentNullException("document");
            if (String.IsNullOrWhiteSpace(destinationPath)) throw new ArgumentException("Destination path is required.", "destinationPath");
            if (!document.CanEdit)
                throw new InvalidOperationException(!document.IsComplete
                    ? "Incomplete preset documents are read-only and cannot be saved."
                    : !document.IsStructurallyValid
                        ? "Structurally inconsistent preset documents are read-only and cannot be saved."
                        : "Capture provenance is unverified; preset and symbol index are read-only and cannot be saved.");
            byte[] bytes = document.ToByteArray();
            using (var stream = new FileStream(destinationPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
        }
    }
}
