using System.Collections.Generic;
using System.IO.Ports;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace flush_serial_test
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
    private readonly StringBuilder _buffer = new();
    private readonly object _bufferLock = new();
    private readonly object _frameLock = new();
    private readonly List<byte> _frameBuffer = new();
    private long _lastReceiveTicks;
        private SerialPort? _serialPort;
        private CancellationTokenSource? _readCts;
        private int _pendingUiFlush;

        private const int MaxTextChars = 200_000;

        public MainWindow()
        {
            InitializeComponent();
            Loaded += MainWindow_Loaded;
            Closing += MainWindow_Closing;
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            RefreshPorts();
        }

        private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            StopSerial();
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            RefreshPorts();
        }

        private void RefreshPorts()
        {
            var ports = SerialPort.GetPortNames();
            PortComboBox.ItemsSource = ports;
            if (ports.Length > 0)
            {
                PortComboBox.SelectedIndex = 0;
            }
        }

        private void StartButton_Click(object sender, RoutedEventArgs e)
        {
            if (PortComboBox.SelectedItem is not string portName)
            {
                MessageBox.Show("请选择串口端口。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (!int.TryParse(BaudTextBox.Text, out var baudRate) || baudRate <= 0)
            {
                MessageBox.Show("请输入有效的波特率。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                StartSerial(portName, baudRate);
                StartButton.IsEnabled = false;
                StopButton.IsEnabled = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"打开串口失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                StopSerial();
            }
        }

        private void StopButton_Click(object sender, RoutedEventArgs e)
        {
            StopSerial();
            StartButton.IsEnabled = true;
            StopButton.IsEnabled = false;
        }

        private void StartSerial(string portName, int baudRate)
        {
            StopSerial();

            _serialPort = new SerialPort(portName, baudRate)
            {
                Encoding = Encoding.UTF8,
                NewLine = "\n",
                ReadTimeout = 500
            };
            _serialPort.Open();

            _readCts = new CancellationTokenSource();
            _ = Task.Run(() => ReadLoopAsync(_readCts.Token));
            _ = Task.Run(() => FrameMonitorAsync(_readCts.Token));
        }

        private void StopSerial()
        {
            _readCts?.Cancel();
            _readCts = null;

            if (_serialPort != null)
            {
                try
                {
                    if (_serialPort.IsOpen)
                    {
                        _serialPort.Close();
                    }
                }
                catch
                {
                    // Ignore close errors
                }
                finally
                {
                    _serialPort.Dispose();
                    _serialPort = null;
                }
            }
        }

        private async Task ReadLoopAsync(CancellationToken token)
        {
            if (_serialPort == null)
            {
                return;
            }

            var buffer = new byte[4096];

            try
            {
                while (!token.IsCancellationRequested && _serialPort.IsOpen)
                {
                    var bytesRead = await _serialPort.BaseStream.ReadAsync(buffer, 0, buffer.Length, token);
                    if (bytesRead <= 0)
                    {
                        continue;
                    }

                    lock (_frameLock)
                    {
                        for (var i = 0; i < bytesRead; i++)
                        {
                            _frameBuffer.Add(buffer[i]);
                        }

                        _lastReceiveTicks = DateTime.UtcNow.Ticks;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Expected on stop
            }
            catch (Exception ex)
            {
                _ = Dispatcher.BeginInvoke(() =>
                {
                    AppendToOutput($"\n[串口错误] {ex.Message}\n");
                });
            }
        }

        private async Task FrameMonitorAsync(CancellationToken token)
        {
            var idleThreshold = TimeSpan.FromMilliseconds(5);

            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(1, token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                byte[]? frameBytes = null;
                lock (_frameLock)
                {
                    if (_frameBuffer.Count == 0)
                    {
                        continue;
                    }

                    var lastReceive = new DateTime(_lastReceiveTicks, DateTimeKind.Utc);
                    if (DateTime.UtcNow - lastReceive < idleThreshold)
                    {
                        continue;
                    }

                    frameBytes = _frameBuffer.ToArray();
                    _frameBuffer.Clear();
                }

                if (frameBytes != null && frameBytes.Length > 0)
                {
                    var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss:fff");
                    var frameText = $"{timestamp}: {ConvertToHex(frameBytes)}" + Environment.NewLine;
                    lock (_bufferLock)
                    {
                        _buffer.Append(frameText);
                    }

                    RequestUiFlush();
                }
            }
        }

        private static string ConvertToHex(byte[] data)
        {
            if (data.Length == 0)
            {
                return string.Empty;
            }

            var sb = new StringBuilder(data.Length * 3);
            for (var i = 0; i < data.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(' ');
                }

                sb.Append(data[i].ToString("X2"));
            }

            return sb.ToString();
        }

        private void RequestUiFlush()
        {
            if (Interlocked.Exchange(ref _pendingUiFlush, 1) == 1)
            {
                return;
            }

            _ = Dispatcher.BeginInvoke(() =>
            {
                FlushBufferToUi();
                Interlocked.Exchange(ref _pendingUiFlush, 0);

                lock (_bufferLock)
                {
                    if (_buffer.Length > 0)
                    {
                        RequestUiFlush();
                    }
                }
            });
        }

        private void FlushBufferToUi()
        {
            string text;
            lock (_bufferLock)
            {
                if (_buffer.Length == 0)
                {
                    return;
                }

                text = _buffer.ToString();
                _buffer.Clear();
            }

            AppendToOutput(text);
        }

        private void AppendToOutput(string text)
        {
            OutputTextBox.AppendText(text);
            TrimOutputIfNeeded();
            OutputTextBox.ScrollToEnd();
        }

        private void TrimOutputIfNeeded()
        {
            var excess = OutputTextBox.Text.Length - MaxTextChars;
            if (excess <= 0)
            {
                return;
            }

            OutputTextBox.Text = OutputTextBox.Text.Substring(excess);
            OutputTextBox.CaretIndex = OutputTextBox.Text.Length;
        }
    }
}