**目录结构概览（当前状态）**

- **App.xaml / App.xaml.cs**
  - 应用入口与全局资源、启动配置加载与日志初始化。

- **Views/**
  - `MainWindow.xaml(.cs)`：主窗体，整体布局（顶部菜单/工具栏、左侧信号列表、右侧多 Tab）。
  - `PlotView.xaml(.cs)`：波形显示区域。
  - `TraceView.xaml(.cs)`：跟踪表格区域。
  - `ReplayView.xaml(.cs)`：回放表格区域。
  - `DbcSendView.xaml(.cs)`：DBC 发送功能页。

- **ViewModels/**
  - `MainViewModel`：主 VM，负责组合各模块 VM 与公共状态（信号列表、面板宽度等）。
  - `PlotViewModel / TraceViewModel / ReplayViewModel / DbcSendViewModel`：各模块 VM。
  - `SignalItemViewModel / TraceEntryViewModel / ReplayFileViewModel / Dbc*ViewModel`：各数据列表对应 VM。
  - **Base/**：`ObservableObject` 与 `RelayCommand`，MVVM 基础设施。

- **Models/**
  - `SignalItem / TraceEntry / ReplayFile / DbcMessage / DbcSendFrame / DbcSignalItem`
  - 纯数据模型，尽量不含 UI 逻辑。

- **Services/**
  - `ColorPaletteService`：提供预设颜色列表。
  - （其他服务后续可扩展：串口、解析、回放、日志等）

- **Controls/**
  - `PlotDemoControl` 等自绘控件，负责波形渲染演示。

- **Behaviors/**
  - `ContextMenuBehavior`：WPF 行为扩展（如果仍保留）。

- **Converters/**
  - `BoolToGridLengthConverter`：布局交互时的宽度转换器。

---

**背后的设计思想**

1. **MVVM 分层清晰**
   - View 只关心布局和绑定，逻辑放在 ViewModel。
   - Model 只承载数据结构，便于后续替换为真实协议/串口数据。

2. **模块化分工**
   - Plot/Trace/Replay/DBC 分离为独立 View + ViewModel，方便单独迭代和测试。
   - 后续加入功能（串口解析/DBC 发送/回放）时，只需要补充对应 Service 与 ViewModel 逻辑。

3. **UI 可扩展、交互可配置**
   - 左侧信号列表采用可调列宽（Excel 风格），支持折叠和宽度拖拽。
   - 颜色、曲线、表格样式都能通过资源或服务集中管理。

4. **配置与日志标准化**
   - 使用 `appsettings.json` 做基础配置入口，便于发布后的配置调整。
   - 日志模块独立，支持异常捕获与日志滚动，为后续运行稳定性打基础。

5. **后续接入真实数据的路径明确**
   - 只需在 Services 中加串口采集/DBC 解析/回放服务，并注入 ViewModel。
   - UI 不需要大改，只需绑定真实数据源。
