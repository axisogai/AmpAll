using System.ComponentModel;
using System.IO;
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
    private bool _closingAfterStop;

    public MainWindow()
    {
        InitializeComponent();
        _metricsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _metricsTimer.Tick += (_, _) => UpdateMetrics();
        _metricsTimer.Start();
        Loaded += (_, _) => RefreshDevices();
        Closing += OnWindowClosing;
    }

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
            candidate.SetMuted(true);
            candidate.SetOutputGain((float)OutputGainSlider.Value);
            candidate.Start();
            _host = candidate;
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
                candidate.DisposeAsync().AsTask().GetAwaiter().GetResult();
            StatusText.Text = "Falha ao iniciar a rota de áudio.";
            MessageBox.Show(this, ex.Message, "Falha WASAPI", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Stop_Click(object sender, RoutedEventArgs e) => await StopAudioAsync();

    private async Task StopAudioAsync()
    {
        if (_host is not null)
        {
            var host = _host;
            _host = null;
            await host.DisposeAsync();
        }

        CaptureDeviceCombo.IsEnabled = true;
        RenderDeviceCombo.IsEnabled = true;
        StartButton.IsEnabled = true;
        StopButton.IsEnabled = false;
        MuteCheckBox.IsEnabled = false;
        MuteCheckBox.IsChecked = true;
        StatusText.Text = "Parado. Dispositivos liberados.";
        MetricsText.Text = "Nenhuma captura ou reprodução em andamento.";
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
        MetricsText.Text = $"IR: {irName} | Pico entrada: {_host.InputPeak:0.000} | Pico saída: {_host.OutputPeak:0.000} | DSP: {_host.DspLatencySamples} amostras ({_host.DspLatencyMilliseconds:F1} ms) | Buffer: {_host.BufferedFrames} frames | Descartados: {_host.DroppedCaptureFrames} | Underruns: {_host.RenderUnderrunFrames} | IR em transição: {_host.IsIrTransitioning} | Pacotes inválidos: {_host.InvalidCapturePackets}";
    }

    private async void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        _metricsTimer.Stop();
        if (_host is null || _closingAfterStop)
            return;
        e.Cancel = true;
        await StopAudioAsync();
        _closingAfterStop = true;
        Close();
    }
}
