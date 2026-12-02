using System;
using System.IO;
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
            return PresetDocument.Parse(bytes, symbols);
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
                    : "Structurally inconsistent preset documents are read-only and cannot be saved.");
            byte[] bytes = document.ToByteArray();
            using (var stream = new FileStream(destinationPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
        }
    }
}
