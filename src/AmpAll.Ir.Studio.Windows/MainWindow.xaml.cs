using System.ComponentModel;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AmpAll.Ir.Audio.Windows;
using AmpAll.Ir.Dsp;
using Microsoft.Win32;

namespace AmpAll.Ir.Studio.Windows;

public partial class MainWindow : Window
{
    private WasapiAudioHost? _host;
    private WaveAudioData? _loadedIr;
    private string? _loadedIrPath;
    private readonly DispatcherTimer _metricsTimer;
    private readonly DispatcherTimer _endpointMonitor;
    private string? _activeCaptureDeviceId;
    private string? _activeRenderDeviceId;
    private bool _handlingAudioFailure;
    private bool _closingAfterStop;
    private readonly string? _initialPresetPath;
    private string? _initialPresetId;
    private IrLibraryIndex? _loadedLibrary;
    private IReadOnlyList<IrLibraryValidationResult> _libraryValidationResults = Array.Empty<IrLibraryValidationResult>();

    public MainWindow(string? initialPresetPath = null)
    {
        _initialPresetPath = initialPresetPath;
        InitializeComponent();
        _metricsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _metricsTimer.Tick += (_, _) => UpdateMetrics();
        _metricsTimer.Start();
        _endpointMonitor = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _endpointMonitor.Tick += EndpointMonitor_Tick;
        _endpointMonitor.Start();
        Loaded += (_, _) =>
        {
            RefreshDevices();
            LoadInitialPresetContext();
        };
        Closing += OnWindowClosing;
    }

    private void LoadInitialPresetContext()
    {
        if (_initialPresetPath is null)
            return;

        try
        {
            var info = new FileInfo(_initialPresetPath);
            const long maximumPresetBytes = 16 * 1024 * 1024;
            if (!info.Exists)
                throw new FileNotFoundException("O arquivo de preset informado não existe.", _initialPresetPath);
            if (info.Length <= 0 || info.Length > maximumPresetBytes)
                throw new InvalidDataException($"O arquivo de preset deve ter entre 1 byte e {maximumPresetBytes:N0} bytes.");

            var bytes = File.ReadAllBytes(_initialPresetPath);
            if (bytes.Length == 0 || bytes.Length > maximumPresetBytes)
                throw new InvalidDataException("O tamanho do arquivo de preset mudou durante a leitura ou está fora do limite.");

            var presetId = LocalPresetIdentity.FromBytes(bytes);
            _initialPresetId = presetId;
            PresetContextText.Text = $"Arquivo: {Path.GetFileName(_initialPresetPath)}\nIdentidade local: {presetId}\nA identidade representa os bytes exatos do arquivo; sua estrutura ainda não foi validada nesta tela.";
            PresetContextText.ToolTip = Path.GetFullPath(_initialPresetPath);
            StatusText.Text = "Contexto de preset local recebido. Nenhum preset foi alterado e nenhum dispositivo de áudio foi aberto.";
        }
        catch (Exception ex)
        {
            PresetContextText.Text = "Não foi possível identificar o preset local recebido. Nenhuma associação será aplicada.";
            StatusText.Text = "Falha ao ler o contexto de preset local.";
            MessageBox.Show(this, ex.Message, "Preset local indisponível", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void LoadLibrary_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog {
            Title = "Selecionar índice da biblioteca IR",
            Filter = "Índice de biblioteca IR (ir-library.json)|ir-library.json|Arquivos JSON (*.json)|*.json",
            CheckFileExists = true, Multiselect = false
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var info = new FileInfo(dialog.FileName);
            if (info.Length <= 0 || info.Length > IrLibraryIndexReader.MaximumIndexBytes)
                throw new InvalidDataException("O índice da biblioteca está vazio ou excede o limite permitido.");
            var index = IrLibraryIndexReader.Read(File.ReadAllBytes(dialog.FileName));
            var root = Path.GetDirectoryName(Path.GetFullPath(dialog.FileName))
                ?? throw new InvalidDataException("Não foi possível determinar a pasta da biblioteca.");
            var validation = IrLibraryIndexReader.ValidateFiles(index, root);
            _loadedLibrary = index;
            _libraryValidationResults = validation;
            var valid = validation.Where(item => item.Status == IrLibraryEntryStatus.Valid).ToArray();
            LibraryIrCombo.ItemsSource = valid;
            LibraryIrCombo.IsEnabled = valid.Length > 0;
            LibraryIrCombo.SelectedIndex = valid.Length == 0 ? -1 : 0;
            AssociationEnabledCheckBox.IsEnabled = valid.Length > 0 && _initialPresetId is not null;
            SaveAssociationButton.IsEnabled = valid.Length > 0 && _initialPresetId is not null;
            var invalidCount = validation.Count(item => item.Status != IrLibraryEntryStatus.Valid);
            LibraryInfoText.Text = $"{index.Entries.Count:N0} IR(s); {valid.Length:N0} validada(s); {invalidCount:N0} indisponível(is). ID: {index.LibraryId}";
            AssociationStatusText.Text = valid.Length == 0 ? "Nenhuma IR passou pela validação integral."
                : _initialPresetId is null ? "Abra o IR Studio a partir de um preset local para criar associação."
                : "Selecione uma IR validada e salve a associação local.";
            LoadExistingAssociation();
        }
        catch (Exception ex)
        {
            _loadedLibrary = null;
            _libraryValidationResults = Array.Empty<IrLibraryValidationResult>();
            LibraryIrCombo.ItemsSource = null;
            LibraryIrCombo.IsEnabled = false;
            AssociationEnabledCheckBox.IsEnabled = false;
            SaveAssociationButton.IsEnabled = false;
            LibraryInfoText.Text = "Biblioteca não carregada.";
            AssociationStatusText.Text = "Nenhuma associação foi alterada.";
            MessageBox.Show(this, ex.Message, "Biblioteca IR inválida", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void LoadExistingAssociation()
    {
        if (_initialPresetId is null || _loadedLibrary is null) return;
        try
        {
            var matches = PresetIrAssociationStore.ReadDirectory(GetAssociationDirectory())
                .Where(item => item.PresetId.Equals(_initialPresetId, StringComparison.Ordinal)).ToArray();
            if (matches.Length > 1) throw new InvalidDataException("Há mais de uma associação para esta identidade de preset.");
            if (matches.Length == 0)
            {
                AssociationEnabledCheckBox.IsChecked = false;
                AssociationStatusText.Text = "Ainda não existe associação salva para este preset.";
                return;
            }
            var association = matches[0];
            var resolved = PresetIrAssociationReader.Resolve(association, _initialPresetId, _loadedLibrary, _libraryValidationResults);
            var selected = _libraryValidationResults.FirstOrDefault(item => item.Entry.Id == association.IrId && item.Status == IrLibraryEntryStatus.Valid);
            if (selected is not null) LibraryIrCombo.SelectedItem = selected;
            AssociationEnabledCheckBox.IsChecked = association.Enabled && resolved.CanActivate;
            if (resolved.CanActivate && resolved.Entry is not null)
                ApplyValidatedIr(selected!);
            AssociationStatusText.Text = resolved.CanActivate ? "Associação existente validada e IR carregada em bypass até iniciar áudio."
                : $"Associação existente inativa: {resolved.Message ?? resolved.Status.ToString()}";
        }
        catch (Exception ex)
        {
            AssociationEnabledCheckBox.IsChecked = false;
            AssociationStatusText.Text = $"Associação não carregada; permanece inativa: {ex.Message}";
        }
    }

    private void SaveAssociation_Click(object sender, RoutedEventArgs e)
    {
        if (_initialPresetId is null || _loadedLibrary is null ||
            LibraryIrCombo.SelectedItem is not IrLibraryValidationResult selected || selected.Status != IrLibraryEntryStatus.Valid)
        {
            MessageBox.Show(this, "É necessário um preset local e uma IR validada.", "Associação indisponível",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            var association = new PresetIrAssociation(1,
                "preset-" + _initialPresetId["sha256-".Length..], _initialPresetId,
                _loadedLibrary.LibraryId, selected.Entry.Id, selected.Entry.Sha256,
                AssociationEnabledCheckBox.IsChecked == true, null);
            var path = PresetIrAssociationStore.WriteAtomic(GetAssociationDirectory(), association);
            var resolved = PresetIrAssociationReader.Resolve(association, _initialPresetId, _loadedLibrary, _libraryValidationResults);
            if (resolved.CanActivate) ApplyValidatedIr(selected);
            else if (!association.Enabled) ClearIr_Click(this, new RoutedEventArgs());
            AssociationStatusText.Text = !association.Enabled ? "Associação salva desativada; processamento em bypass."
                : resolved.CanActivate ? $"Associação salva e IR carregada: {selected.Entry.Name}."
                : $"Salva, mas inativa: {resolved.Message ?? resolved.Status.ToString()}.";
            StatusText.Text = $"Metadados locais salvos em: {path}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Falha ao salvar associação", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ApplyValidatedIr(IrLibraryValidationResult validation)
    {
        if (validation.Status != IrLibraryEntryStatus.Valid || string.IsNullOrWhiteSpace(validation.ResolvedPath))
            throw new InvalidDataException("A IR não passou pela validação completa; permanece em bypass.");
        var info = new FileInfo(validation.ResolvedPath);
        if (!info.Exists || info.Length <= 0 || info.Length > WaveReader.DefaultMaximumDataBytes + 1_048_576)
            throw new InvalidDataException("O arquivo IR mudou ou excede o limite de tamanho após a validação.");
        var bytes = File.ReadAllBytes(validation.ResolvedPath);
        var actualHash = Convert.ToHexString(SHA256.HashData(bytes));
        if (!actualHash.Equals(validation.Entry.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("O SHA-256 da IR mudou após a validação da biblioteca; associação mantida em bypass.");
        var audio = WaveReader.Read(bytes);
        if (audio.SampleRate != validation.Entry.SampleRate || audio.Channels != validation.Entry.Channels || audio.FrameCount != validation.Entry.Frames)
            throw new InvalidDataException("Os metadados WAV mudaram após a validação da biblioteca; associação mantida em bypass.");
        _host?.SetImpulseResponse(audio);
        _loadedIr = audio;
        _loadedIrPath = validation.ResolvedPath;
        IrInfoText.Text = $"{validation.Entry.Name} — {audio.SampleRate:N0} Hz, {audio.Channels} canal(is), {audio.FrameCount:N0} frames";
        StatusText.Text = "IR associada ao preset local e carregada no DSP; áudio permanece parado ou em mute.";
    }

    private static string GetAssociationDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AmpAll", "Associations");

    private void RefreshDevices_Click(object sender, RoutedEventArgs e) => RefreshDevices();

    private void RefreshDevices()
    {
        try
        {
            CaptureDeviceCombo.ItemsSource = AudioEndpointCatalog.EnumerateCaptureDevices();
            RenderDeviceCombo.ItemsSource = AudioEndpointCatalog.EnumerateRenderDevices();
            CaptureDeviceCombo.SelectedIndex = -1;
            RenderDeviceCombo.SelectedIndex = -1;
            StatusText.Text = "Dispositivos listados. Selecione explicitamente entrada e saída.";
            MetricsText.Text = "A enumeração não inicia captura nem reprodução.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Não foi possível enumerar dispositivos.";
            MessageBox.Show(this, ex.Message, "AmpAll IR Studio", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LoadIr_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Selecionar resposta ao impulso",
            Filter = "Arquivos WAV (*.wav)|*.wav",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            var info = new FileInfo(dialog.FileName);
            if (info.Length <= 0 || info.Length > WaveReader.DefaultMaximumDataBytes + 1_048_576)
                throw new InvalidDataException("O arquivo WAV excede o limite de tamanho permitido.");

            var audio = WaveReader.Read(File.ReadAllBytes(dialog.FileName));
            if (audio.FrameCount > PartitionedFftConvolver.MaximumImpulseTaps)
                throw new InvalidDataException($"A IR não pode exceder {PartitionedFftConvolver.MaximumImpulseTaps:N0} frames por canal.");
            _host?.SetImpulseResponse(audio);
            _loadedIr = audio;
            _loadedIrPath = dialog.FileName;
            IrInfoText.Text = $"{Path.GetFileName(dialog.FileName)} — {audio.SampleRate:N0} Hz, {audio.Channels} canal(is), {audio.FrameCount:N0} frames";
            StatusText.Text = _host is null
                ? "IR validada e preparada para carregamento."
                : "Nova IR preparada; transição gradual solicitada sem interromper o áudio.";
        }
        catch (Exception ex)
        {
            IrInfoText.Text = _loadedIrPath is null
                ? "Nenhuma IR selecionada."
                : $"IR anterior mantida: {Path.GetFileName(_loadedIrPath)}";
            MessageBox.Show(this, ex.Message, "IR inválida", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ClearIr_Click(object sender, RoutedEventArgs e)
    {
        _host?.SetImpulseResponse(null);
        _loadedIr = null;
        _loadedIrPath = null;
        IrInfoText.Text = "Sem IR selecionada — modo direto (bypass de convolução).";
        StatusText.Text = _host is null
            ? "IR removida. O áudio permanece parado."
            : "Bypass solicitado com transição gradual; o áudio continua ativo.";
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        if (CaptureDeviceCombo.SelectedItem is not AudioEndpointDescriptor capture ||
            RenderDeviceCombo.SelectedItem is not AudioEndpointDescriptor render)
        {
            MessageBox.Show(this, "Selecione explicitamente um dispositivo de entrada e outro de saída.", "Dispositivos necessários", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var sampleRate = SampleRateCombo.SelectedItem is ComboBoxItem selected &&
                         int.TryParse(selected.Tag?.ToString(), out var rate) ? rate : 48_000;

        WasapiAudioHost? candidate = null;
        try
        {
            MuteCheckBox.IsChecked = true;
            candidate = new WasapiAudioHost(capture.Id, render.Id, sampleRate, bufferMilliseconds: 40,
                ringBufferFrames: 4_096, impulseResponse: _loadedIr, fftBlockSize: 256);
            candidate.AudioFaulted += OnAudioFaulted;
            _host = candidate;
            candidate.SetMuted(true);
            candidate.SetOutputGain((float)OutputGainSlider.Value);
            candidate.Start();
            _activeCaptureDeviceId = capture.Id;
            _activeRenderDeviceId = render.Id;
            candidate = null;

            CaptureDeviceCombo.IsEnabled = false;
            RenderDeviceCombo.IsEnabled = false;
            StartButton.IsEnabled = false;
            StopButton.IsEnabled = true;
            MuteCheckBox.IsEnabled = true;
            StatusText.Text = "Áudio iniciado em mute. Desative Mute somente após conferir a rota e o volume.";
            UpdateMetrics();
        }
        catch (Exception ex)
        {
            if (candidate is not null)
            {
                if (ReferenceEquals(_host, candidate))
                    _host = null;
                candidate.AudioFaulted -= OnAudioFaulted;
                candidate.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            StatusText.Text = "Falha ao iniciar a rota de áudio.";
            MessageBox.Show(this, ex.Message, "Falha WASAPI", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Stop_Click(object sender, RoutedEventArgs e) => await StopAudioAsync();

    private async Task StopAudioAsync()
    {
        string? shutdownWarning = null;
        if (_host is not null)
        {
            var host = _host;
            _host = null;
            host.AudioFaulted -= OnAudioFaulted;
            await host.DisposeAsync();
            shutdownWarning = host.ShutdownError;
        }

        _activeCaptureDeviceId = null;
        _activeRenderDeviceId = null;
        CaptureDeviceCombo.IsEnabled = true;
        RenderDeviceCombo.IsEnabled = true;
        StartButton.IsEnabled = true;
        StopButton.IsEnabled = false;
        MuteCheckBox.IsEnabled = false;
        MuteCheckBox.IsChecked = true;
        StatusText.Text = shutdownWarning is null
            ? "Parado. Dispositivos liberados."
            : $"Parado. Aviso durante a liberação de recursos: {shutdownWarning}";
        MetricsText.Text = "Nenhuma captura ou reprodução em andamento.";
    }

    private void OnAudioFaulted(string message)
    {
        Dispatcher.BeginInvoke(new Action(async () =>
        {
            if (_host is null || _handlingAudioFailure)
                return;

            _handlingAudioFailure = true;
            try
            {
                _host.SetMuted(true);
                await StopAudioAsync();
                RefreshDevices();
                StatusText.Text = $"{message} A rota foi silenciada e encerrada; confira os dispositivos e inicie novamente de forma manual.";
            }
            finally
            {
                _handlingAudioFailure = false;
            }
        }));
    }

    private async void EndpointMonitor_Tick(object? sender, EventArgs e)
    {
        if (_host is null || _handlingAudioFailure ||
            _activeCaptureDeviceId is null || _activeRenderDeviceId is null)
            return;

        var captureActive = AudioEndpointCatalog.IsEndpointActive(_activeCaptureDeviceId);
        var renderActive = AudioEndpointCatalog.IsEndpointActive(_activeRenderDeviceId);
        if (captureActive && renderActive)
            return;

        _handlingAudioFailure = true;
        try
        {
            _host.SetMuted(true);
            await StopAudioAsync();
            RefreshDevices();
            StatusText.Text = "Dispositivo de áudio desconectado ou desativado. A rota foi parada e silenciada; reconecte, atualize a lista e selecione novamente os dispositivos.";
        }
        finally
        {
            _handlingAudioFailure = false;
        }
    }

    private void MuteCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_host is null)
            return;
        var muted = MuteCheckBox.IsChecked != false;
        _host.SetMuted(muted);
        StatusText.Text = muted ? "Saída em mute." : "Saída habilitada pelo usuário.";
    }

    private void OutputGainSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OutputGainText is not null)
            OutputGainText.Text = e.NewValue.ToString("0.00");
        _host?.SetOutputGain((float)e.NewValue);
    }

    private void UpdateMetrics()
    {
        if (_host is null)
            return;
        var irName = _loadedIrPath is null ? "bypass" : Path.GetFileName(_loadedIrPath);
        MetricsText.Text = $"IR: {irName} | Pico entrada: {_host.InputPeak:0.000} | Pico saída: {_host.OutputPeak:0.000} | DSP: {_host.DspLatencySamples} amostras ({_host.DspLatencyMilliseconds:F1} ms) | Latência software estimada: {_host.EstimatedSoftwarePathLatencyMilliseconds:F1} ms (captura {_host.CaptureEndpointQueueLatencyMilliseconds:F1} + ring {_host.RingBufferQueueLatencyMilliseconds:F1} + saída {_host.RenderEndpointQueueLatencyMilliseconds:F1}) | Buffer: {_host.BufferedFrames} frames | Captura descartada: {_host.DroppedCaptureFrames:N0} frames | Reprodução em silêncio por falta de dados: {_host.RenderUnderrunFrames:N0} frames | IR em transição: {_host.IsIrTransitioning} | Pacotes inválidos: {_host.InvalidCapturePackets} | Descontinuidades WASAPI: {_host.CaptureDiscontinuityPackets} pacotes | Erros de timestamp WASAPI: {_host.CaptureTimestampErrorPackets} pacotes";
    }

    private async void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        _metricsTimer.Stop();
        _endpointMonitor.Stop();
        if (_host is null || _closingAfterStop)
            return;
        e.Cancel = true;
        await StopAudioAsync();
        _closingAfterStop = true;
        Close();
    }
}
