using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AmpAll.PresetFormat;

namespace AMPLIFiRemoteTest
{
    /// <summary>
    /// Local-only editor for captured AMPLIFi active-preset binaries.
    /// It has no reference to SerialPort, SPP, Editor or Librarian transport.
    /// </summary>
    public sealed class PresetBinaryEditorForm : Form
    {
        private readonly TextBox _name = new TextBox { Dock = DockStyle.Fill };
        private readonly DataGridView _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            RowHeadersVisible = false,
            EditMode = DataGridViewEditMode.EditOnEnter
        };
        private readonly Label _status = new Label { AutoSize = true, Dock = DockStyle.Fill };
        private PresetDocument _document;
        private string _sourcePath;
        private bool _loading;
        private bool _canEdit;
        private readonly Button _saveButton = new Button { Text = "Salvar como novo arquivo...", AutoSize = true };

        public PresetBinaryEditorForm(string presetPath, string symbolIndexPath)
        {
            Text = "AmpAll — Editor local de preset binário";
            Width = 1050;
            Height = 720;
            MinimumSize = new System.Drawing.Size(780, 500);
            StartPosition = FormStartPosition.CenterParent;

            var header = new TableLayoutPanel { Dock = DockStyle.Top, Height = 76, ColumnCount = 2, RowCount = 2, Padding = new Padding(8) };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 105));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.Controls.Add(new Label { Text = "Nome do preset:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            header.Controls.Add(_name, 1, 0);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
            var save = _saveButton;
            var close = new Button { Text = "Fechar", AutoSize = true };
            buttons.Controls.Add(save);
            buttons.Controls.Add(close);
            header.Controls.Add(buttons, 1, 1);
            header.Controls.Add(new Label { Text = "Somente local:", AutoSize = true, ForeColor = System.Drawing.Color.DarkGreen, Anchor = AnchorStyles.Left }, 0, 1);
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(8) };
            footer.Controls.Add(_status);
            Controls.Add(_grid);
            Controls.Add(footer);
            Controls.Add(header);

            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "RecordIndex", Visible = false });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Block", HeaderText = "Bloco", ReadOnly = true, FillWeight = 95 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Flow", HeaderText = "Modelo / Flow", ReadOnly = true, FillWeight = 125 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Parameter", HeaderText = "Parâmetro", ReadOnly = true, FillWeight = 125 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Type", HeaderText = "Tipo", ReadOnly = true, FillWeight = 45 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Value", HeaderText = "Valor", FillWeight = 110 });

            save.Click += (_, _) => SaveAsNewFile();
            close.Click += (_, _) => Close();
            _name.TextChanged += (_, _) => { if (!_loading) _status.Text = "Nome alterado em memória. Salve como um novo arquivo para persistir."; };
            _grid.CellEndEdit += GridCellEndEdit;

            LoadDocument(presetPath, symbolIndexPath);
        }

        private void LoadDocument(string presetPath, string symbolIndexPath)
        {
            _document = PresetFileStore.Load(presetPath, symbolIndexPath);
            _sourcePath = presetPath;
            _canEdit = _document.IsComplete;
            _loading = true;
            _name.Text = _document.Name;
            _name.ReadOnly = !_canEdit;
            _loading = false;
            _saveButton.Enabled = _canEdit;
            PopulateGrid();
            byte[] tail = _document.TrailingBytes;
            string tailHex = BitConverter.ToString(tail.Take(16).ToArray()).Replace("-", " ");
            _status.Text = String.Format(CultureInfo.InvariantCulture,
                "Arquivo: {0} | Índice: {1} | Registros: {2} | Offset analisado: {3}/{4} | Bytes restantes: {5} [{6}] | Blocos: {7} | {8}",
                Path.GetFullPath(presetPath), Path.GetFullPath(symbolIndexPath), _document.Records.Count,
                _document.ParsedLength, _document.OriginalBytes.Length, tail.Length, tailHex,
                _document.Blocks.Count, _canEdit ? "EDIÇÃO LOCAL HABILITADA" : "SOMENTE LEITURA: estrutura incompleta; edição e salvamento bloqueados.");
            if (!_canEdit)
                MessageBox.Show(this, _status.Text + "\n\nO conteúdo reconhecido permanece visível, mas não será alterado.",
                    "Diagnóstico de leitura — AmpAll", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void PopulateGrid()
        {
            _grid.Rows.Clear();
            var blocks = _document.Blocks;
            int presetNameRecord = -1;
            for (int n = 0; n < _document.Records.Count; n++)
                if (_document.Records[n].HasText) { presetNameRecord = n; break; }

            for (int i = 0; i < _document.Records.Count; i++)
            {
                var record = _document.Records[i];
                if (record.Key < 0 || i == presetNameRecord) continue;
                PresetBlock owner = blocks.FirstOrDefault(b => i >= b.StartRecordIndex && i < b.EndRecordIndexExclusive);
                string blockName = owner == null ? "Geral" : (owner.BlockName ?? ("BLOCK #" + owner.BlockSymbolId));
                string flowName = owner == null ? "" : (owner.FlowName ?? (owner.FlowSymbolId >= 0 ? "FLOW #" + owner.FlowSymbolId : ""));
                string parameter = record.SymbolName ?? ("SYM #" + record.Key.ToString(CultureInfo.InvariantCulture));
                string value = FormatValue(record);
                int row = _grid.Rows.Add(i, blockName, flowName, parameter, record.Type.ToString(CultureInfo.InvariantCulture), value);
                _grid.Rows[row].Cells["Value"].ReadOnly = !_canEdit || !(record.IsBoolean || record.IsInteger || record.HasSingle || record.IsEnum || record.HasText);
                if (_grid.Rows[row].Cells["Value"].ReadOnly)
                    _grid.Rows[row].Cells["Value"].ToolTipText = "Tipo ainda não suportado para edição; conteúdo bruto será preservado.";
            }
        }

        private static string FormatValue(PresetRecord record)
        {
            if (record.IsBoolean) return record.BooleanValue ? "True" : "False";
            if (record.IsInteger || record.IsEnum) return record.Int32Value.ToString(CultureInfo.InvariantCulture);
            if (record.HasSingle) return record.SingleValue.ToString("R", CultureInfo.InvariantCulture);
            if (record.HasText) return record.TextValue;
            return BitConverter.ToString(record.RawPayload).Replace("-", " ");
        }

        private void GridCellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            if (!_canEdit || e.RowIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Value") return;
            try
            {
                int recordIndex = Convert.ToInt32(_grid.Rows[e.RowIndex].Cells["RecordIndex"].Value, CultureInfo.InvariantCulture);
                PresetRecord original = _document.Records[recordIndex];
                string value = Convert.ToString(_grid.Rows[e.RowIndex].Cells["Value"].Value, CultureInfo.InvariantCulture) ?? "";
                PresetRecord replacement;
                if (original.IsBoolean)
                {
                    bool boolean;
                    if (String.Equals(value, "1", StringComparison.Ordinal)) boolean = true;
                    else if (String.Equals(value, "0", StringComparison.Ordinal)) boolean = false;
                    else if (!Boolean.TryParse(value, out boolean)) throw new FormatException("Informe True/False ou 1/0.");
                    replacement = original.WithBoolean(boolean);
                }
                else if (original.IsInteger)
                {
                    int number;
                    if (!Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) throw new FormatException("Informe um número inteiro válido.");
                    replacement = original.WithInt32(number);
                }
                else if (original.IsEnum)
                {
                    int number;
                    if (!Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) throw new FormatException("Informe o ID numérico da opção.");
                    replacement = original.WithEnum(number);
                }
                else if (original.HasSingle)
                {
                    float number;
                    if (!Single.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) || Single.IsNaN(number) || Single.IsInfinity(number))
                        throw new FormatException("Informe um número decimal válido (use ponto como separador).");
                    replacement = original.WithSingle(number);
                }
                else if (original.HasText)
                {
                    replacement = original.WithText(value);
                }
                else return;

                _document = _document.ReplaceRecord(recordIndex, replacement);
                _status.Text = "Alteração em memória. O arquivo original permanece intacto; use Salvar como novo arquivo.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Valor inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                PopulateGrid();
            }
        }

        private void SaveAsNewFile()
        {
            if (!_canEdit)
            {
                MessageBox.Show(this, "Salvamento bloqueado: o arquivo não foi completamente analisado. Consulte o diagnóstico de leitura.",
                    "Somente leitura", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                PresetDocument output = _document;
                if (!String.Equals(_name.Text, _document.Name, StringComparison.Ordinal))
                    output = output.WithName(_name.Text);

                using (var dialog = new SaveFileDialog
                {
                    Title = "Salvar cópia local do preset",
                    Filter = "Preset binário (*.bin)|*.bin|Todos os arquivos (*.*)|*.*",
                    FileName = Path.GetFileNameWithoutExtension(_sourcePath) + "_edited.bin",
                    OverwritePrompt = false
                })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    PresetFileStore.SaveNewFile(output, dialog.FileName);
                    _status.Text = "Nova cópia salva: " + dialog.FileName;
                    MessageBox.Show(this, "Preset salvo em um novo arquivo local.\nO arquivo original não foi sobrescrito e nada foi enviado ao amplificador.",
                        "Salvamento concluído", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (IOException ex)
            {
                MessageBox.Show(this, "O destino já existe ou não pôde ser criado. Escolha outro nome.\n\n" + ex.Message,
                    "Não foi possível salvar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Erro ao salvar", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}