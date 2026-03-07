using serial_scope_wpf.ViewModels;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace serial_scope_wpf.Views
{
    public partial class DbcSendView : UserControl
    {
        private DbcSendViewModel? _viewModel;
        // 存储 CollectionChanged 事件处理器，避免 lambda 无法退订
        private System.Collections.Specialized.NotifyCollectionChangedEventHandler? _sendFramesChangedHandler;

        public DbcSendView()
        {
            InitializeComponent();
        }

        private void ListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var listView = sender as ListView;
            if (listView == null) return;

            var viewModel = DataContext as DbcSendViewModel;
            if (viewModel != null)
            {
                viewModel.SelectedDbcMessage = listView.SelectedItem as DbcMessageViewModel;
            }
        }

        private void SendFramesDataGrid_Loaded(object sender, System.Windows.RoutedEventArgs e)
        {
            var dataGrid = sender as DataGrid;
            if (dataGrid == null) return;

            // 获取ViewModel
            _viewModel = DataContext as DbcSendViewModel;
            if (_viewModel != null)
            {
                // 无边框显示：移除内置网格线并设置无边框单元格样式
                dataGrid.GridLinesVisibility = DataGridGridLinesVisibility.None;
                var cellStyle = new Style(typeof(DataGridCell));
                cellStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
                cellStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(2, 4, 2, 4)));
                cellStyle.Setters.Add(new Setter(Control.BorderBrushProperty, System.Windows.Media.Brushes.Transparent));
                dataGrid.CellStyle = cellStyle;

                // 创建常用 Element/Editing 样式以应用到每一列
                var textBlockStyle = new Style(typeof(TextBlock));
                textBlockStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(2, 4, 2, 4)));
                textBlockStyle.Setters.Add(new Setter(TextBlock.BackgroundProperty, System.Windows.Media.Brushes.Transparent));

                var textBoxStyle = new Style(typeof(TextBox));
                textBoxStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
                textBoxStyle.Setters.Add(new Setter(Control.BackgroundProperty, System.Windows.Media.Brushes.Transparent));
                textBoxStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(2, 2, 2, 2)));

                // 监听SendFrames集合的变化（使用命名方法以支持退订）
                _sendFramesChangedHandler = (s, args) => GenerateByteColumns(dataGrid, textBlockStyle, textBoxStyle);
                _viewModel.SendFrames.CollectionChanged += _sendFramesChangedHandler;

                // 初始生成列
                GenerateByteColumns(dataGrid, textBlockStyle, textBoxStyle);
            }
        }

        private void GenerateByteColumns(DataGrid dataGrid, Style? textBlockStyle = null, Style? textBoxStyle = null)
        {
            if (_viewModel == null || dataGrid == null)
                return;

            // 移除现有的字节列（保留前面的固定列）
            var columnsToRemove = dataGrid.Columns.Where(c => c.Header is string header && header.StartsWith("B")).ToList();
            foreach (var column in columnsToRemove)
            {
                dataGrid.Columns.Remove(column);
            }

            // 找到最大DLC
            int maxDlc = 8; // 默认8字节
            foreach (var frame in _viewModel.SendFrames)
            {
                if (int.TryParse(frame.Dlc, out int dlc) && dlc > maxDlc)
                {
                    maxDlc = dlc;
                }
            }

            // 生成字节列
            // 使用 Converter 从 Bytes[] 中安全读取指定索引并显示；对编辑操作在 CellEditEnding 事件中处理写回
            for (int i = 0; i < maxDlc; i++)
            {
                // 尝试绑定到显式的 B1..B64 属性，这样可以支持双向绑定和直接编辑
                var propertyName = $"B{i + 1}";
                var binding = new Binding(propertyName) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus };
                var column = new DataGridTextColumn
                {
                    Header = $"B{i + 1}",
                    Width = 40,
                    Binding = binding
                };

                if (textBlockStyle != null) column.ElementStyle = textBlockStyle;
                if (textBoxStyle != null) column.EditingElementStyle = textBoxStyle;

                dataGrid.Columns.Add(column);
            }
        }

        private void SendFramesDataGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            if (_viewModel == null) return;

            // 仅处理字节列（Header 以 B 开头）
            if (e.Column == null || !(e.Column.Header is string header) || !header.StartsWith("B"))
                return;

            if (!(e.Row.Item is DbcSendFrameViewModel frameVm)) return;

            // 获取目标字节索引
            if (!int.TryParse(header.Substring(1), out int idx)) return;
            int byteIndex = idx - 1;

            // 从编辑元素获取新文本
            string? newText = null;
            if (e.EditingElement is TextBox tb)
            {
                newText = tb.Text ?? string.Empty;
            }
            else
            {
                // 其他编辑控件的情况（保守处理）
                return;
            }

            // 规范化为两位十六进制
            newText = newText.Trim();
            if (newText.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) newText = newText.Substring(2);
            if (newText.Length == 0) newText = "00";
            // 允许用户输入十进制也转换为 hex
            string hex;
            if (int.TryParse(newText, out int dec))
            {
                hex = (dec & 0xFF).ToString("X2");
            }
            else if (byte.TryParse(newText, NumberStyles.HexNumber, null, out var b))
            {
                hex = b.ToString("X2");
            }
            else
            {
                // 非法输入，忽略
                return;
            }

            // 获取当前 bytes，扩展长度如有必要
            var bytes = frameVm.Bytes ?? new string[0];
            if (byteIndex >= bytes.Length)
            {
                var newBytes = new string[byteIndex + 1];
                for (int i = 0; i < newBytes.Length; i++)
                {
                    newBytes[i] = i < bytes.Length ? bytes[i] ?? "00" : "00";
                }
                bytes = newBytes;
            }

            bytes[byteIndex] = hex;

            // 更新 VM 的 Bytes（触发通知）并同步 Dlc
            frameVm.Bytes = bytes;
            frameVm.Dlc = bytes.Length.ToString();
        }
    }
}
