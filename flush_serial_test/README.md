# Serial Monitor (WPF)

A lightweight WPF serial monitor that streams `SerialPort` data to the UI in real time. It uses async reads and batched UI updates to keep performance high while always showing the latest data.

## Features

- Async `SerialPort` reading (`BaseStream.ReadAsync`)
- Efficient UI updates with `Dispatcher.BeginInvoke`
- Auto-scroll like a terminal (always shows newest data)
- Output trimming to keep memory usage stable
- Frame detection by 5 ms idle gap (no data for 5 ms = frame end)
- Per-frame hex output with newline separators

## Usage

1. Build and run the app.
2. Select a COM port and baud rate.
3. Click **Start** to begin streaming.
4. Click **Stop** to close the port.

## Notes

- Default encoding is UTF-8. If your device uses another encoding, adjust `Encoding` in `MainWindow.xaml.cs`.
- Output is capped at 200,000 characters. Older text is trimmed automatically.
- Frame output format is space-separated hex bytes, one frame per line.
