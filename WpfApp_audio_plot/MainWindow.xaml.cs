using System.IO.Ports;
using System.Windows;

namespace WpfApp_audio_plot
{
    public partial class MainWindow : Window
    {
        private SerialPort? _serialPort;
        private CancellationTokenSource? _readCts;

        private readonly object _frameLock = new();
        private readonly List<byte> _frameBuffer = new(4096);

        // Frame: 55AA + energy(2B) + min(2B) + max(2B) + mean(2B) + p2p(2B) + Data1(1B)+Data2(1B)+Data3(1B)+Data4(1B) + pcm[256×2B LE] + checksum(2B) = 530 bytes
        private const int FrameLength = 530;
        private const int FrameSync0 = 0x55;
        private const int FrameSync1 = 0xAA;
        private const int PcmSampleCount = 256;

        private long _totalFrames;
        private long _frameCountWindow;
        private DateTime _fpsWindowStart = DateTime.UtcNow;
        private readonly System.Windows.Threading.DispatcherTimer _statsTimer;
        private readonly short[] _pcmBuf = new short[PcmSampleCount];

        public MainWindow()
        {
            InitializeComponent();
            Loaded += (_, _) => RefreshPorts();

            _statsTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _statsTimer.Tick += (_, _) => UpdateStats();
            _statsTimer.Start();

            Closing += (_, _) =>
            {
                _statsTimer.Stop();
                StopSerial();
            };
        }

        private void UpdateStats()
        {
            double elapsed = (DateTime.UtcNow - _fpsWindowStart).TotalSeconds;
            double fps = elapsed > 0 ? _frameCountWindow / elapsed : 0;
            Dispatcher.Invoke(() =>
            {
                FrameCountText.Text = $"Frames: {_totalFrames}";
                FrameRateText.Text = $"Rate: {fps:F1} fps";
            });
            _frameCountWindow = 0;
            _fpsWindowStart = DateTime.UtcNow;
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e) => RefreshPorts();

        private void RefreshPorts()
        {
            var ports = SerialPort.GetPortNames();
            PortComboBox.ItemsSource = ports;
            if (ports.Length > 0) PortComboBox.SelectedIndex = 0;
        }

        private void StartButton_Click(object sender, RoutedEventArgs e)
        {
            if (PortComboBox.SelectedItem is not string portName)
            {
                MessageBox.Show("Please select a serial port.", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (!int.TryParse(BaudTextBox.Text, out int baud) || baud <= 0)
            {
                MessageBox.Show("Please enter a valid baud rate.", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                PlotControl.ClearAll();
                PlotControl.IsRunning = true;
                _totalFrames = 0;
                _frameCountWindow = 0;
                _fpsWindowStart = DateTime.UtcNow;

                StartSerial(portName, baud);
                StartButton.IsEnabled = false;
                StopButton.IsEnabled = true;
                StatusText.Text = $"Connected to {portName} @ {baud}";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to open serial port: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                StopSerial();
            }
        }

        private void StopButton_Click(object sender, RoutedEventArgs e)
        {
            StopSerial();
            PlotControl.IsRunning = false;
            StartButton.IsEnabled = true;
            StopButton.IsEnabled = false;
            StatusText.Text = "已暂停 — 滚轮=缩放 拖拽=平移";
        }

        private void StartSerial(string portName, int baudRate)
        {
            StopSerial();

            _serialPort = new SerialPort(portName, baudRate)
            {
                ReadTimeout = 500
            };
            _serialPort.Open();

            _readCts = new CancellationTokenSource();
            _ = Task.Run(() => ReadLoop(_readCts.Token));
        }

        private void StopSerial()
        {
            _readCts?.Cancel();
            _readCts = null;

            if (_serialPort != null)
            {
                try { if (_serialPort.IsOpen) _serialPort.Close(); }
                catch { /* ignore */ }
                finally { _serialPort.Dispose(); _serialPort = null; }
            }
        }

        private async Task ReadLoop(CancellationToken token)
        {
            if (_serialPort == null) return;
            var buffer = new byte[4096];

            try
            {
                while (!token.IsCancellationRequested && _serialPort.IsOpen)
                {
                    int bytesRead = await _serialPort.BaseStream.ReadAsync(buffer, 0, buffer.Length, token);
                    if (bytesRead <= 0) continue;

                    lock (_frameLock)
                    {
                        for (int i = 0; i < bytesRead; i++)
                            _frameBuffer.Add(buffer[i]);
                    }

                    ProcessFrames();
                }
            }
            catch (OperationCanceledException) { /* expected */ }
            catch (Exception ex)
            {
                Dispatcher.Invoke(() =>
                    StatusText.Text = $"Error: {ex.Message}");
            }
        }

        /// <summary>
        /// Scan buffer for sync header 55 AA, extract complete 518-byte frames.
        /// </summary>
        private void ProcessFrames()
        {
            lock (_frameLock)
            {
                while (true)
                {
                    int syncIdx = -1;
                    for (int i = 0; i <= _frameBuffer.Count - 2; i++)
                    {
                        if (_frameBuffer[i] == FrameSync0 && _frameBuffer[i + 1] == FrameSync1)
                        {
                            syncIdx = i;
                            break;
                        }
                    }

                    if (syncIdx < 0)
                    {
                        if (_frameBuffer.Count > 1)
                            _frameBuffer.RemoveRange(0, _frameBuffer.Count - 1);
                        return;
                    }

                    if (syncIdx > 0)
                        _frameBuffer.RemoveRange(0, syncIdx);

                    if (_frameBuffer.Count < FrameLength) return;

                    var frame = _frameBuffer.GetRange(0, FrameLength).ToArray();
                    _frameBuffer.RemoveRange(0, FrameLength);

                    ParseAndPushFrame(frame);
                }
            }
        }

        private void ParseAndPushFrame(byte[] frame)
        {
            if (frame.Length != FrameLength) return;

            // Metrics: bytes 2-11, 5 × uint16 little-endian
            int energy = frame[2] | (frame[3] << 8);
            int min    = frame[4] | (frame[5] << 8);
            int max    = frame[6] | (frame[7] << 8);
            int mean   = frame[8] | (frame[9] << 8);
            int p2p    = frame[10] | (frame[11] << 8);

            // Data1~Data4: bytes 12-15, 4 × uint8
            int data1 = frame[12];
            int data2 = frame[13];
            int data3 = frame[14];
            int data4 = frame[15];

            // PCM: bytes 16-527, 256 × int16 little-endian
            for (int i = 0; i < PcmSampleCount; i++)
            {
                int offset = 16 + i * 2;
                _pcmBuf[i] = (short)(frame[offset] | (frame[offset + 1] << 8));
            }

            // 必须拷贝 PCM 数据 — Dispatcher.BeginInvoke 是异步的，
            // 回调执行时 _pcmBuf 可能已被后续帧覆盖，导致所有帧绘制相同数据
            var pcmCopy = new short[PcmSampleCount];
            Array.Copy(_pcmBuf, pcmCopy, PcmSampleCount);

            Dispatcher.BeginInvoke(() =>
            {
                PlotControl.AddFrame(energy, min, max, mean, p2p, data1, data2, data3, data4, pcmCopy);
                _totalFrames++;
                _frameCountWindow++;
            });
        }
    }
}