using System.Windows.Controls;
using System.Windows.Data;
using System.Collections.Specialized;
using serial_scope_wpf.ViewModels;
using System.Windows;
using serial_scope_wpf.Converters;

namespace serial_scope_wpf.Views
{
    public partial class DbcSendView : UserControl
    {
        private DbcSendViewModel? _viewModel;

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
                // 监听SendFrames集合的变化
                _viewModel.SendFrames.CollectionChanged += (s, args) => GenerateByteColumns(dataGrid);

                // 初始生成列
                GenerateByteColumns(dataGrid);
            }
        }

        private void GenerateByteColumns(DataGrid dataGrid)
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
            for (int i = 0; i < maxDlc; i++)
            {
                var column = new DataGridTextColumn
                {
                    Header = $"B{i + 1}",
                    Width = 40,
                    Binding = new Binding($"B{i + 1}") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.LostFocus }
                };
                dataGrid.Columns.Add(column);
            }
        }
    }
}
