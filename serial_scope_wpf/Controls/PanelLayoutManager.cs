using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using serial_scope_wpf.Models;
using serial_scope_wpf.ViewModels;

namespace serial_scope_wpf.Controls
{
    /// <summary>
    /// 面板布局管理器
    /// 管理多个 DockablePanel 的排列方式（平铺/层叠/单页）
    /// 支持 GridSplitter 拖拽调整大小
    /// 支持浮动窗口的弹出和回收
    /// </summary>
    public class PanelLayoutManager : ContentControl
    {
        // ── 依赖属性 ──

        /// <summary>面板集合</summary>
        public static readonly DependencyProperty PanelsProperty =
            DependencyProperty.Register(nameof(Panels), typeof(ObservableCollection<DockPanelViewModel>),
                typeof(PanelLayoutManager), new PropertyMetadata(null, OnPanelsChanged));

        /// <summary>布局模式</summary>
        public static readonly DependencyProperty LayoutModeProperty =
            DependencyProperty.Register(nameof(LayoutMode), typeof(string),
                typeof(PanelLayoutManager), new PropertyMetadata("TileH", OnLayoutModeChanged));

        /// <summary>面板对应的 View 工厂（根据 PanelId 创建对应 View）</summary>
        public static readonly DependencyProperty ViewFactoryProperty =
            DependencyProperty.Register(nameof(ViewFactory), typeof(Func<string, FrameworkElement>),
                typeof(PanelLayoutManager), new PropertyMetadata(null));

        public ObservableCollection<DockPanelViewModel> Panels
        {
            get => (ObservableCollection<DockPanelViewModel>)GetValue(PanelsProperty);
            set => SetValue(PanelsProperty, value);
        }

        public string LayoutMode
        {
            get => (string)GetValue(LayoutModeProperty);
            set => SetValue(LayoutModeProperty, value);
        }

        public Func<string, FrameworkElement>? ViewFactory
        {
            get => (Func<string, FrameworkElement>?)GetValue(ViewFactoryProperty);
            set => SetValue(ViewFactoryProperty, value);
        }

        // ── 内部状态 ──
        private readonly Dictionary<string, FrameworkElement> _viewCache = new();
        private readonly Dictionary<string, Views.FloatingPanelWindow> _floatingWindows = new();

        public PanelLayoutManager()
        {
            Loaded += (_, _) => RebuildLayout();
        }

        private static void OnPanelsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is PanelLayoutManager manager)
            {
                // 取消旧集合监听
                if (e.OldValue is INotifyCollectionChanged oldCollection)
                {
                    oldCollection.CollectionChanged -= manager.OnPanelsCollectionChanged;
                }

                // 监听新集合
                if (e.NewValue is INotifyCollectionChanged newCollection)
                {
                    newCollection.CollectionChanged += manager.OnPanelsCollectionChanged;
                }

                // 监听每个面板的状态变化
                if (e.NewValue is ObservableCollection<DockPanelViewModel> panels)
                {
                    foreach (var panel in panels)
                    {
                        panel.PropertyChanged -= manager.OnPanelPropertyChanged;
                        panel.PropertyChanged += manager.OnPanelPropertyChanged;
                    }
                }

                manager.RebuildLayout();
            }
        }

        private void OnPanelsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            // 监听新增面板的属性变化
            if (e.NewItems != null)
            {
                foreach (DockPanelViewModel panel in e.NewItems)
                {
                    panel.PropertyChanged -= OnPanelPropertyChanged;
                    panel.PropertyChanged += OnPanelPropertyChanged;
                }
            }

            RebuildLayout();
        }

        private void OnPanelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(DockPanelViewModel.State))
            {
                if (sender is DockPanelViewModel panel)
                {
                    HandlePanelStateChange(panel);
                }
            }
        }

        private static void OnLayoutModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is PanelLayoutManager manager)
            {
                manager.RebuildLayout();
            }
        }

        /// <summary>处理面板状态变化（浮动/停靠/关闭等）</summary>
        private void HandlePanelStateChange(DockPanelViewModel panel)
        {
            switch (panel.State)
            {
                case PanelState.Float:
                    ShowFloatingWindow(panel);
                    break;
                case PanelState.Docked:
                case PanelState.Maximized:
                    CloseFloatingWindow(panel);
                    RebuildLayout();
                    break;
                case PanelState.Minimized:
                    CloseFloatingWindow(panel);
                    RebuildLayout();
                    break;
                case PanelState.Closed:
                    CloseFloatingWindow(panel);
                    RebuildLayout();
                    break;
            }
        }

        /// <summary>弹出浮动窗口</summary>
        private void ShowFloatingWindow(DockPanelViewModel panel)
        {
            if (_floatingWindows.ContainsKey(panel.PanelId))
                return;

            var view = GetOrCreateView(panel.PanelId);
            if (view == null) return;

            // 从当前父容器中移除
            DetachFromParent(view);

            var floatWindow = new Views.FloatingPanelWindow
            {
                DataContext = panel,
                Owner = Window.GetWindow(this)
            };
            floatWindow.SetContent(view);
            floatWindow.Closed += (_, _) =>
            {
                _floatingWindows.Remove(panel.PanelId);
                // 如果窗口被系统关闭，更新状态
                if (panel.State == PanelState.Float)
                {
                    panel.State = PanelState.Closed;
                }
            };

            _floatingWindows[panel.PanelId] = floatWindow;
            floatWindow.Show();

            // 重建布局（移除浮动面板的占位）
            RebuildLayout();
        }

        /// <summary>关闭浮动窗口并回收内容</summary>
        private void CloseFloatingWindow(DockPanelViewModel panel)
        {
            if (_floatingWindows.TryGetValue(panel.PanelId, out var window))
            {
                var content = window.RemoveContent();
                _floatingWindows.Remove(panel.PanelId);
                window.Close();
            }
        }

        /// <summary>获取或创建面板对应的 View</summary>
        private FrameworkElement? GetOrCreateView(string panelId)
        {
            if (_viewCache.TryGetValue(panelId, out var cached))
                return cached;

            var factory = ViewFactory;
            if (factory == null) return null;

            var view = factory(panelId);
            _viewCache[panelId] = view;
            return view;
        }

        /// <summary>从父容器中安全移除 View</summary>
        private static void DetachFromParent(FrameworkElement element)
        {
            if (element.Parent is Panel panel)
            {
                panel.Children.Remove(element);
            }
            else if (element.Parent is ContentControl cc)
            {
                cc.Content = null;
            }
            else if (element.Parent is ContentPresenter cp)
            {
                cp.Content = null;
            }
            else if (element.Parent is Decorator dec)
            {
                dec.Child = null;
            }
            else if (element.Parent is DockablePanel dp)
            {
                dp.PanelContent = null;
            }
        }

        /// <summary>重建整个布局</summary>
        private void RebuildLayout()
        {
            if (Panels == null || !IsLoaded) return;

            // 获取需要在主窗口中显示的面板（排除浮动、关闭、最小化的）
            var dockedPanels = Panels
                .Where(p => p.State == PanelState.Docked || p.State == PanelState.Maximized)
                .ToList();

            var minimizedPanels = Panels
                .Where(p => p.State == PanelState.Minimized)
                .ToList();

            // 检查是否有最大化面板
            var maximizedPanel = dockedPanels.FirstOrDefault(p => p.State == PanelState.Maximized);
            if (maximizedPanel != null)
            {
                // 最大化模式：只显示一个面板
                BuildSingleLayout(maximizedPanel, minimizedPanels);
                return;
            }

            // 根据布局模式排列
            switch (LayoutMode)
            {
                case "TileH":
                    BuildTileHorizontal(dockedPanels, minimizedPanels);
                    break;
                case "TileV":
                    BuildTileVertical(dockedPanels, minimizedPanels);
                    break;
                case "Cascade":
                    BuildCascade(dockedPanels, minimizedPanels);
                    break;
                case "Window":
                    // Window 模式：所有面板浮动
                    foreach (var panel in dockedPanels.ToList())
                    {
                        panel.State = PanelState.Float;
                    }
                    BuildMinimizedBar(new Grid(), minimizedPanels);
                    break;
                default:
                    BuildTileHorizontal(dockedPanels, minimizedPanels);
                    break;
            }
        }

        /// <summary>单面板最大化布局</summary>
        private void BuildSingleLayout(DockPanelViewModel panel, List<DockPanelViewModel> minimizedPanels)
        {
            var root = new DockPanel();
            var view = GetOrCreateView(panel.PanelId);
            if (view == null) return;

            DetachFromParent(view);

            var dockable = new DockablePanel { DataContext = panel, PanelContent = view };
            root.Children.Add(dockable);

            BuildMinimizedBar(root, minimizedPanels);
            Content = root;
        }

        /// <summary>左右平铺布局（带 GridSplitter）</summary>
        private void BuildTileHorizontal(List<DockPanelViewModel> panels, List<DockPanelViewModel> minimizedPanels)
        {
            if (panels.Count == 0)
            {
                var emptyGrid = new Grid();
                BuildMinimizedBar(emptyGrid, minimizedPanels);
                Content = emptyGrid;
                return;
            }

            var root = new DockPanel();
            var grid = new Grid();

            for (int i = 0; i < panels.Count; i++)
            {
                // 列定义
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });

                // 添加 GridSplitter（除第一列外）
                if (i > 0)
                {
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
                    var splitter = new GridSplitter
                    {
                        Width = 4,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        VerticalAlignment = VerticalAlignment.Stretch,
                        Background = System.Windows.Media.Brushes.Transparent,
                        ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                        Cursor = System.Windows.Input.Cursors.SizeWE
                    };
                    Grid.SetColumn(splitter, i * 2 - 1);
                    grid.Children.Add(splitter);
                }

                // 面板内容
                var view = GetOrCreateView(panels[i].PanelId);
                if (view == null) continue;
                DetachFromParent(view);

                var dockable = new DockablePanel { DataContext = panels[i], PanelContent = view };
                Grid.SetColumn(dockable, i * 2);
                grid.Children.Add(dockable);
            }

            root.Children.Add(grid);
            BuildMinimizedBar(root, minimizedPanels);
            Content = root;
        }

        /// <summary>上下平铺布局（带 GridSplitter）</summary>
        private void BuildTileVertical(List<DockPanelViewModel> panels, List<DockPanelViewModel> minimizedPanels)
        {
            if (panels.Count == 0)
            {
                var emptyGrid = new Grid();
                BuildMinimizedBar(emptyGrid, minimizedPanels);
                Content = emptyGrid;
                return;
            }

            var root = new DockPanel();
            var grid = new Grid();

            for (int i = 0; i < panels.Count; i++)
            {
                // 行定义
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 80 });

                // 添加 GridSplitter（除第一行外）
                if (i > 0)
                {
                    grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(4) });
                    var splitter = new GridSplitter
                    {
                        Height = 4,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        VerticalAlignment = VerticalAlignment.Stretch,
                        Background = System.Windows.Media.Brushes.Transparent,
                        ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                        Cursor = System.Windows.Input.Cursors.SizeNS
                    };
                    Grid.SetRow(splitter, i * 2 - 1);
                    grid.Children.Add(splitter);
                }

                // 面板内容
                var view = GetOrCreateView(panels[i].PanelId);
                if (view == null) continue;
                DetachFromParent(view);

                var dockable = new DockablePanel { DataContext = panels[i], PanelContent = view };
                Grid.SetRow(dockable, i * 2);
                grid.Children.Add(dockable);
            }

            root.Children.Add(grid);
            BuildMinimizedBar(root, minimizedPanels);
            Content = root;
        }

        /// <summary>层叠布局（Tab 页签形式，每个 Tab 都有面板控制按钮）</summary>
        private void BuildCascade(List<DockPanelViewModel> panels, List<DockPanelViewModel> minimizedPanels)
        {
            if (panels.Count == 0)
            {
                var emptyGrid = new Grid();
                BuildMinimizedBar(emptyGrid, minimizedPanels);
                Content = emptyGrid;
                return;
            }

            var root = new DockPanel();
            var tabControl = new TabControl { Margin = new Thickness(0) };

            foreach (var panel in panels)
            {
                var view = GetOrCreateView(panel.PanelId);
                if (view == null) continue;
                DetachFromParent(view);

                var dockable = new DockablePanel { DataContext = panel, PanelContent = view };
                var tabItem = new TabItem
                {
                    Header = panel.Title,
                    Content = dockable,
                    Padding = new Thickness(10, 6, 10, 6)
                };
                tabControl.Items.Add(tabItem);
            }

            root.Children.Add(tabControl);
            BuildMinimizedBar(root, minimizedPanels);
            Content = root;
        }

        /// <summary>在底部构建最小化面板的还原按钮栏</summary>
        private void BuildMinimizedBar(Panel parent, List<DockPanelViewModel> minimizedPanels)
        {
            if (minimizedPanels.Count == 0) return;

            var bar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Height = 28,
                Background = System.Windows.Media.Brushes.Transparent,
                Margin = new Thickness(0, 2, 0, 0)
            };

            if (parent is DockPanel)
            {
                DockPanel.SetDock(bar, Dock.Bottom);
                // 在 DockPanel 中，需要插入到第一个位置才能 Dock 到底部
                parent.Children.Insert(0, bar);
            }

            foreach (var panel in minimizedPanels)
            {
                var btn = new Button
                {
                    Content = $"📋 {panel.Title}",
                    Padding = new Thickness(8, 2, 8, 2),
                    Margin = new Thickness(2, 0, 2, 0),
                    ToolTip = $"还原 {panel.Title}",
                    FontSize = 11,
                    Background = new System.Windows.Media.SolidColorBrush(
                        System.Windows.Media.Color.FromRgb(0xE1, 0xE6, 0xED)),
                    BorderThickness = new Thickness(1),
                    MinWidth = 80,
                    Height = 24
                };
                // 点击还原
                var panelRef = panel;
                btn.Click += (_, _) => panelRef.RestoreCommand.Execute(null);
                bar.Children.Add(btn);
            }
        }

        /// <summary>清理浮动窗口（窗口关闭时调用）</summary>
        public void CloseAllFloatingWindows()
        {
            foreach (var kvp in _floatingWindows.ToList())
            {
                kvp.Value.Close();
            }
            _floatingWindows.Clear();
        }
    }
}
