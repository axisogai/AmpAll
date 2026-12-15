#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Web.Script.Serialization;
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
        private readonly Label _status = new Label { AutoSize = false, Dock = DockStyle.Top, Height = 24, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
        private readonly Label _diagnostics = new Label { AutoSize = false, Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
        private readonly ToolTip _toolTip = new ToolTip();
        private PresetDocument _document = null!;
        private string _sourcePath = String.Empty;
        private bool _loading;
        private bool _canEdit;
        private bool _hasUnsavedChanges;
        private readonly Button _saveButton = new Button { Text = "Salvar como novo arquivo...", AutoSize = true };
        private readonly Button _registryButton = new Button { Text = "Catálogo de efeitos JSON...", AutoSize = true };
        private readonly Button _irStudioButton = new Button { Text = "Abrir IR Studio...", AutoSize = true };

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
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
            var save = _saveButton;
            var close = new Button { Text = "Fechar", AutoSize = true };
            buttons.Controls.Add(save);
            buttons.Controls.Add(_registryButton);
            buttons.Controls.Add(_irStudioButton);
            buttons.Controls.Add(close);
            header.Controls.Add(buttons, 1, 1);
            header.Controls.Add(new Label { Text = "Somente local:", AutoSize = true, ForeColor = System.Drawing.Color.DarkGreen, Anchor = AnchorStyles.Left }, 0, 1);
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 66, Padding = new Padding(8) };
            footer.Controls.Add(_diagnostics);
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
            _registryButton.Click += (_, _) => OpenEffectRegistry();
            _irStudioButton.Click += (_, _) => LaunchIrStudio();
            close.Click += (_, _) => Close();
            FormClosing += ConfirmDiscardUnsavedChanges;
            _name.TextChanged += (_, _) =>
            {
                if (!_loading)
                {
                    _hasUnsavedChanges = true;
                    _status.Text = "Nome alterado em memória. Salve como um novo arquivo para persistir.";
                }
            };
            _grid.CellEndEdit += GridCellEndEdit;

            LoadDocument(presetPath, symbolIndexPath);
        }

        private void LoadDocument(string presetPath, string symbolIndexPath)
        {
            _document = PresetFileStore.Load(presetPath, symbolIndexPath);
            _sourcePath = presetPath;
            _canEdit = _document.CanEdit;
            _loading = true;
            _name.Text = _document.Name;
            _name.ReadOnly = !_canEdit || _document.PresetNameRecordIndex < 0;
            _loading = false;
            _saveButton.Enabled = _canEdit;
            PopulateGrid();
            byte[] tail = _document.TrailingBytes;
            string tailHex = BitConverter.ToString(tail.Take(16).ToArray()).Replace("-", " ");
            _diagnostics.Text = String.Format(CultureInfo.InvariantCulture,
                "Registros: {0} | Analisado: {1}/{2} bytes | Restantes: {3} [{4}] | Blocos: {5} | {6}",
                _document.Records.Count, _document.ParsedLength, _document.OriginalBytes.Length, tail.Length, tailHex,
                _document.Blocks.Count, _canEdit ? "EDIÇÃO LOCAL HABILITADA" :
                    !_document.IsComplete ? "SOMENTE LEITURA: arquivo incompleto; edição e salvamento bloqueados." :
                    !_document.IsStructurallyValid ? "SOMENTE LEITURA: estrutura inconsistente; edição e salvamento bloqueados." :
                    "SOMENTE LEITURA: proveniência da captura não verificada; edição e salvamento bloqueados.");
            if (_document.StructureIssues.Count > 0)
                _diagnostics.Text += " | " + String.Join(" ", _document.StructureIssues);
            if (_document.ProvenanceRequired && !_document.ProvenanceVerified)
                _diagnostics.Text += " | PROVENIÊNCIA NÃO VERIFICADA: " + String.Join(" ", _document.ProvenanceIssues);
            else if (_document.ProvenanceVerified)
                _diagnostics.Text += " | Proveniência da captura verificada (manifesto + SHA-256 + CRC32 + firmware).";
            if (_document.PresetNameRecordIndex < 0)
                _diagnostics.Text += " | Nome não identificado com segurança (SYM:Gain na seção PS); renomeação bloqueada.";
            if (_document.SymbolResolutionIssues.Count > 0)
                _diagnostics.Text += String.Format(CultureInfo.InvariantCulture,
                    " | Símbolos: {0} aviso(s); IDs sem nome único são exibidos como SYM #, BLOCK # ou FLOW #.",
                    _document.SymbolResolutionIssues.Count);
            _status.Text = "Preset: " + Path.GetFileName(presetPath) + " | Índice: " + Path.GetFileName(symbolIndexPath);
            _toolTip.SetToolTip(_status, "Arquivo: " + Path.GetFullPath(presetPath) + Environment.NewLine + "Índice: " + Path.GetFullPath(symbolIndexPath));
            if (_document.SymbolResolutionIssues.Count > 0)
                _toolTip.SetToolTip(_diagnostics, "Diagnósticos de resolução de símbolos:" + Environment.NewLine +
                    String.Join(Environment.NewLine, _document.SymbolResolutionIssues));
            if (!_canEdit)
                MessageBox.Show(this, _status.Text + "\n\n" + String.Join("\n", _document.ProvenanceIssues) +
                    "\n\nO conteúdo reconhecido permanece visível, mas edição e salvamento estão bloqueados.",
                    "Diagnóstico de leitura — AmpAll", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void PopulateGrid()
        {
            _grid.Rows.Clear();
            var blocks = _document.Blocks;
            int presetNameRecord = _document.PresetNameRecordIndex;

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
                _grid.Rows[row].Cells["Value"].ReadOnly = !_canEdit || !(record.IsBoolean || record.IsInteger || record.HasSingle || record.IsEnum);
                if (record.SymbolName == null)
                    _grid.Rows[row].Cells["Parameter"].ToolTipText =
                        "Nome de símbolo não resolvido de forma única. ID bruto: " + record.Key.ToString(CultureInfo.InvariantCulture) + ".";
                if (owner != null && owner.BlockName == null)
                    _grid.Rows[row].Cells["Block"].ToolTipText =
                        "Nome do bloco não resolvido. ID bruto: " + owner.BlockSymbolId.ToString(CultureInfo.InvariantCulture) + ".";
                if (owner != null && owner.FlowSymbolId >= 0 && owner.FlowName == null)
                    _grid.Rows[row].Cells["Flow"].ToolTipText =
                        "Nome do flow não resolvido. ID bruto: " + owner.FlowSymbolId.ToString(CultureInfo.InvariantCulture) + ".";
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
                else return;

                _document = _document.ReplaceRecord(recordIndex, replacement);
                _hasUnsavedChanges = true;
                _status.Text = "Alteração em memória. O arquivo original permanece intacto; use Salvar como novo arquivo.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Valor inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                PopulateGrid();
            }
        }


        private void LaunchIrStudio()
        {
            if (_hasUnsavedChanges)
            {
                MessageBox.Show(this,
                    "Existem alterações em memória que ainda não foram salvas. Salve a cópia local como um novo arquivo, feche este editor e reabra a cópia antes de iniciar o IR Studio. Assim, a associação será vinculada exatamente aos bytes do arquivo salvo.",
                    "Preset com alterações não salvas", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var dialog = new OpenFileDialog
            {
                Title = "Localizar AmpAll IR Studio",
                Filter = "AmpAll IR Studio (AmpAll.Ir.Studio.Windows.exe)|AmpAll.Ir.Studio.Windows.exe|Executáveis (*.exe)|*.exe",
                CheckFileExists = true,
                Multiselect = false
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var presetPath = Path.GetFullPath(_sourcePath);
                    var executablePath = Path.GetFullPath(dialog.FileName);
                    var startInfo = new ProcessStartInfo
                    {
                        FileName = executablePath,
                        Arguments = "--preset-file \"" + presetPath + "\"",
                        WorkingDirectory = Path.GetDirectoryName(executablePath) ?? AppDomain.CurrentDomain.BaseDirectory,
                        UseShellExecute = false
                    };
                    Process.Start(startInfo);
                    _status.Text = "IR Studio iniciado com a identidade do arquivo local. Nenhum dispositivo foi aberto pelo editor.";
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Não foi possível iniciar o IR Studio.\n\n" + ex.Message,
                        "Falha ao iniciar IR Studio", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void OpenEffectRegistry()
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "Abrir catálogo AmpAll Effect Registry",
                Filter = "Catálogo JSON (*.json)|*.json|Todos os arquivos (*.*)|*.*"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var serializer = new JavaScriptSerializer();
                    serializer.MaxJsonLength = Int32.MaxValue;
                    object? root = serializer.DeserializeObject(File.ReadAllText(dialog.FileName));
                    var registry = root as Dictionary<string, object>;
                    if (registry == null) throw new FormatException("A raiz do JSON deve ser um objeto.");
                    EffectRegistryViewerForm.ShowRegistry(this, registry, _document, dialog.FileName);
                    _status.Text = "Catálogo consultado localmente: " + dialog.FileName + ". Nenhum dado foi enviado ao amplificador.";
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Não foi possível carregar o catálogo.\n\n" + ex.Message,
                        "Catálogo de efeitos", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void ConfirmDiscardUnsavedChanges(object? sender, FormClosingEventArgs e)
        {
            // Commit an active grid edit before checking the dirty flag. Otherwise,
            // closing the form while a cell is still being edited could bypass the warning.
            if (_grid.IsCurrentCellInEditMode)
            {
                _grid.EndEdit();
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
            Validate();
            if (!_hasUnsavedChanges) return;
            DialogResult choice = MessageBox.Show(this,
                "Existem alterações que ainda não foram salvas em um novo arquivo.\n\nDeseja descartar essas alterações e fechar o editor?",
                "Alterações não salvas", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (choice != DialogResult.Yes) e.Cancel = true;
        }

        private void SaveAsNewFile()
        {
            if (!_canEdit)
            {
                MessageBox.Show(this, "Salvamento bloqueado. O arquivo precisa estar completo, estruturalmente válido e ter a proveniência da captura verificada. Consulte o diagnóstico de leitura.",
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
                    _hasUnsavedChanges = false;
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

    /// <summary>
    /// Read-only viewer for an externally generated effect registry. Matching is
    /// deliberately strict: block + effect/flow + parameter key + record type.
    /// The registry never changes preset bytes or communicates with the amplifier.
    /// </summary>
    internal sealed class EffectRegistryViewerForm : Form
    {
        private readonly DataGridView _grid = new DataGridView
        {
            Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            ReadOnly = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
            RowHeadersVisible = false
        };

        private EffectRegistryViewerForm()
        {
            Text = "AmpAll — Catálogo de efeitos (somente leitura)";
            Width = 1120; Height = 680; MinimumSize = new System.Drawing.Size(850, 480);
            StartPosition = FormStartPosition.CenterParent;
            var footer = new Label { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(8),
                AutoSize = false, Text = "Associação observacional por bloco, efeito, chave e tipo. Sem inferência de faixa, unidade ou opções de enum." };
            Controls.Add(_grid); Controls.Add(footer);
            _grid.Columns.Add("Block", "Bloco");
            _grid.Columns.Add("Effect", "Efeito / Flow");
            _grid.Columns.Add("Parameter", "Parâmetro");
            _grid.Columns.Add("Key", "Chave");
            _grid.Columns.Add("Type", "Tipo");
            _grid.Columns.Add("Observed", "Presets observados");
            _grid.Columns.Add("Match", "Correspondência no preset aberto");
        }

        public static void ShowRegistry(IWin32Window owner, Dictionary<string, object> registry,
            PresetDocument document, string path)
        {
            object rawProfiles;
            if (!registry.TryGetValue("Profiles", out rawProfiles) || !(rawProfiles is IList))
                throw new FormatException("O campo Profiles deve ser uma lista.");
            var profiles = (IList)rawProfiles;
            int declaredProfiles = ReadInt(registry, "ProfileCount");
            int declaredParameters = ReadInt(registry, "ParameterCount");
            if (profiles.Count != declaredProfiles)
                throw new FormatException("ProfileCount não corresponde à quantidade de perfis.");

            var form = new EffectRegistryViewerForm();
            int total = 0;
            foreach (object rawProfile in profiles)
            {
                var profile = rawProfile as Dictionary<string, object>;
                if (profile == null) throw new FormatException("Perfil inválido no catálogo.");
                string block = ReadString(profile, "Block");
                string effect = ReadString(profile, "Effect");
                object rawParameters;
                if (!profile.TryGetValue("Parameters", out rawParameters) || !(rawParameters is IList))
                    throw new FormatException("Parameters deve ser uma lista em " + block + "/" + effect + ".");
                var parameters = (IList)rawParameters;
                if (parameters.Count != ReadInt(profile, "ParameterCount"))
                    throw new FormatException("ParameterCount inválido em " + block + "/" + effect + ".");
                string observed = ReadStringList(profile, "ObservedIn");
                PresetBlock? activeBlock = null;
                bool ambiguousBlock = false;
                if (document != null)
                {
                    var matchingBlocks = document.Blocks.Where(b =>
                        String.Equals(b.BlockName, block, StringComparison.Ordinal) &&
                        String.Equals(b.FlowName, effect, StringComparison.Ordinal)).Take(2).ToList();
                    if (matchingBlocks.Count == 1) activeBlock = matchingBlocks[0];
                    else if (matchingBlocks.Count > 1) ambiguousBlock = true;
                }

                foreach (object rawParameter in parameters)
                {
                    var parameter = rawParameter as Dictionary<string, object>;
                    if (parameter == null) throw new FormatException("Parâmetro inválido em " + block + "/" + effect + ".");
                    int key = ReadInt(parameter, "Key");
                    int type = ReadInt(parameter, "Type");
                    string symbol = ReadString(parameter, "SymbolName");
                    int matchCount = activeBlock == null ? 0 : activeBlock.Parameters.Count(p =>
                        p.Key == key && p.Type == type &&
                        String.Equals(p.SymbolName, symbol, StringComparison.Ordinal));
                    bool found = matchCount == 1;
                    string matchStatus = ambiguousBlock
                        ? "Bloco/modelo duplicado no preset (comparação ambígua)"
                        : activeBlock == null ? "Perfil não está no preset aberto"
                        : matchCount > 1 ? "Parâmetro duplicado no preset (comparação ambígua)"
                        : found ? "Encontrado" : "Não encontrado (chave/tipo/nome)";
                    int row = form._grid.Rows.Add(block, effect, symbol, key, type, observed, matchStatus);
                    if (found)
                        form._grid.Rows[row].DefaultCellStyle.ForeColor = System.Drawing.Color.DarkGreen;
                    total++;
                }
            }
            if (total != declaredParameters)
                throw new FormatException("ParameterCount global não corresponde à soma dos parâmetros.");
            form.Text = String.Format(CultureInfo.InvariantCulture,
                "AmpAll — {0} perfis / {1} parâmetros | {2}", declaredProfiles, total, Path.GetFileName(path));
            form.ShowDialog(owner);
        }

        private static int ReadInt(Dictionary<string, object> item, string key)
        {
            object value; int result;
            if (!item.TryGetValue(key, out value) ||
                !Int32.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out result))
                throw new FormatException("Campo inteiro ausente ou inválido: " + key);
            return result;
        }

        private static string ReadString(Dictionary<string, object> item, string key)
        {
            object value;
            if (!item.TryGetValue(key, out value) || value == null)
                throw new FormatException("Campo textual ausente: " + key);
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? throw new FormatException("Campo textual inválido: " + key);
        }

        private static string ReadStringList(Dictionary<string, object> item, string key)
        {
            object value;
            if (!item.TryGetValue(key, out value) || !(value is IList))
                throw new FormatException("Lista ausente ou inválida: " + key);
            return String.Join("; ", ((IList)value).Cast<object>()
                .Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)).ToArray());
        }
    }
}
