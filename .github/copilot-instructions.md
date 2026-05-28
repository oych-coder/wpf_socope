# 串口数据分析上位机 - 全局开发规范

## 项目概述
- **项目名称**：SerialScope（串口数据分析上位机）
- **描述**：类似CANoe/CANalyzer的串口版数据分析工具，支持实时串口数据采集、波形显示、Trace记录、数据回放、报文发送。支持DBC协议解析、ASCII指令格式、Hex十六进制格式。
- **当前状态**：已完成UI骨架搭建、串口连接最小打通、协议解析打通、信号解码+波形显示打通。正在逐步完善各功能模块。
- **开发策略**：UI先行 + 最小打通 + 逐步完善（先搭建完整UI骨架，再实现核心功能，再逐步优化）。

## 角色
你是一个资深的 WPF 上位机开发工程师，专注于串口通信数据分析工具开发。

## 当前项目情况

### 已完成功能
- **阶段1（UI骨架）**：✅ 已完成 - 所有页面XAML布局 + 空ViewModel搭建完成，可运行看到完整UI。
- **阶段2（最小打通）**：✅ 已完成 - 串口连接+收发一条数据，Trace显示原始数据。
- **阶段3（协议解析打通）**：✅ 已完成 - 收到的数据按帧定义解析，Trace显示帧名称和校验状态。
- **阶段4（信号解码+波形显示打通）**：✅ 已完成 - 解析出的信号值送入波形图显示。
- **阶段5部分功能**：
  - ✅ Trace高亮褪色效果
  - ✅ Plot光标测量（单/差分光标，自动居中显示，测量值实时更新，光标拖拽限制边界）
  - ✅ Plot区域调节（信号列表和曲线区域可拖拽调节宽度比例）
  - ✅ 信号列表字体大小调整（从8px增加到16px）
  - ✅ Y轴拖拽功能（支持Y轴区域拖拽缩放和平移）
  - ✅ Trace时间显示格式（支持相对/绝对时间切换）
  - ✅ 回放进度和状态更新（进度条、时间、帧序号）
  - ✅ 回放文件路径修复
  - ✅ 回放发送状态检查
  - ✅ 全局暂停/恢复控制（TogglePauseAllCommand，控制串口和回放数据输入）
  - ✅ Plot ScrollToEnd 功能
  - ✅ DBC发送面板实现（DBC消息加载、信号编码、发送列表管理、循环发送）
  - ✅ 普通发送面板实现（HEX/ASCII发送、发送列表管理、循环发送）
  - ✅ 日志保存功能（实时保存和手动保存Trace日志）
  - ✅ 数据回放完整实现（单文件回放、进度控制、速度调节）
  - ✅ 串口原始数据日志（SerialRawLogger，异步后台写入 .txt，回放兼容格式，空文件自动删除）
  - ✅ 双串口监控模式（DualMonitor：CH1+CH2 同时监听，只收不发，独立连接/断开/错误处理）
  - ✅ 模式切换 UI 联动（串口配置区/状态栏/发送面板/回放面板 按模式显示隐藏）
  - ✅ 状态栏重构（ConnectionDisplayText 统一显示，指示灯灰/绿/红三色）
  - ✅ 串口错误处理增强（ErrorOccurred 事件，致命错误自动断开+UI通知）
  - ✅ 回放日志类型自动检测（CH1/CH2 双通道 vs TX/RX 单通道）
  - ✅ AT 指令协议支持（ProtocolMode.AT，\r\n 行分帧，+CMD:params 解析，AT 信号解码到 Plot/Trace，AT 日志回放）

### 待完成功能
- 🔄 多文件连续回放
- 🔄 自动化测试完善

### 技术栈
- 语言：C# (.NET 8)
- 框架：WPF + CommunityToolkit.Mvvm
- DI：Microsoft.Extensions.DependencyInjection
- 绘图：WPF DrawingContext 自绘（FrameworkElement.OnRender，零依赖，GPU加速）
- 通信：System.IO.Ports（串口）
- 数据格式：ASCII指令格式 / Hex十六进制格式 / DBC文件支持 / AT指令协议（+CMD:params）

### 构建和运行状态
- **构建**：✅ 成功（dotnet build），0 错误 0 警告。
- **运行**：✅ 可运行，UI完整，串口通信正常。
- **测试**：有AutoTest目录下的自动化测试项目（ProtocolTest、SendTest等），需进一步完善。

## 项目技能（Skills）总结
项目涉及的核心技能和模块：

### 1. Serial Protocol（串口协议）
- 实现串口通信、数据解析、帧校验。
- 双串口监控模式（DualMonitor）：CH1+CH2 同时监听，只收不发。
- 串口错误处理：ErrorOccurred 事件，致命错误自动断开。
- AT 指令协议：ProtocolMode.AT，\r\n 行分帧，+CMD:params 解析，AT 信号解码。
- 技能：System.IO.Ports, 异步通信, 协议解析。

### 2. Signal Plot（信号绘图）
- 多通道波形显示、自绘控件、光标测量、缩放拖拽。
- 技能：WPF DrawingContext, FrameworkElement.OnRender, GPU加速绘图。

### 3. Trace View（跟踪视图）
- 数据表格显示、高亮褪色、时间格式切换。
- 技能：DataGrid, ObservableCollection, UI更新优化。

### 4. Replay（回放）
- 文件加载、进度控制、数据重放、暂停控制。
- 技能：文件I/O, 定时器, 状态管理。

### 5. Send Panel（发送面板）
- DBC信号发送、原始数据发送、列表管理。
- 技能：数据绑定, 命令模式, 表单验证。

### 6. XAML Generation（XAML生成）
- 动态UI生成、样式应用、布局管理。
- 技能：XAML, DataTemplate, 动态控件。

### 7. Auto Test（自动化测试）
- 单元测试、集成测试、协议验证。
- 技能：xUnit, 测试框架, CI/CD。

## 开发策略：UI 先行 + 最小打通 + 逐步完善

### 阶段 1：UI 骨架（纯界面，无业务逻辑）
```
目标：所有页面的 XAML 布局 + 空 ViewModel 全部搭建完成
验收：运行后可以看到完整 UI，按钮/列表/波形区都有占位，可切换页面
不含：任何串口通信、数据解析、波形绑定
```
交付物：
- MainWindow.xaml（主框架 + 工具栏 + 状态栏 + Tab页签）
- TraceView.xaml（Trace 表格，列定义完整，填充 Mock 数据）
- PlotView.xaml（波形区 + 信号列表 + 工具按钮行，填充 Mock 曲线）
- DbcSendView.xaml（DBC 发送面板，填充 Mock 信号列表）
- RawSendView.xaml（普通发送面板）
- ReplayView.xaml（回放控制面板，填充 Mock 文件列表）
- 所有 ViewModel 骨架（属性 + 空命令）

### 阶段 2：最小打通（串口连接 + 收发一条数据）
```
目标：串口能连接，发一条数据，收一条数据，Trace 显示一行
验收：选 COM 口 → 连接 → 发送 AA 55 01 → 收到响应 → Trace 显示
不含：协议解析、信号解码、波形显示
```
交付物：
- SerialService（连接/断开/发送/接收）
- 状态栏更新（连接状态/计数）
- Trace 显示原始数据（无解析）

### 阶段 3：协议解析打通
```
目标：收到的数据按帧定义解析，Trace 显示帧名称和校验状态
验收：收到 AA 55 03 12 34 → Trace 显示帧ID=0x03, 名称=BLE_Status, 校验OK
```

### 阶段 4：信号解码 + 波形显示打通
```
目标：解析出的信号值送入波形图显示
验收：BLE_RSSI 信号值变化 → Plot 实时画出曲线
```

### 阶段 5：逐步完善各功能
```
按优先级逐个完善：
5a. Trace 高亮褪色效果（已完成）
5b. Plot 光标测量（已完成：单光标/差分光标激活时自动居中显示，测量值实时更新，光标拖拽时限制在当前显示区域边界内确保始终可见）
5b2. Plot 区域调节（已完成：信号列表和曲线区域中间可拖拽调节宽度比例）
5b3. 信号列表字体大小调整（已完成：从8px增加到16px，提高可读性）
5b4. Y轴拖拽功能（已完成：支持在Y轴区域按住鼠标左键拖拽缩放和平移）
5b5. Plot ScrollToEnd 功能（已完成）
5c. Trace 时间显示格式（已完成：支持相对时间秒.毫秒和绝对时间年月日时分秒.毫秒两种格式切换）
5d. 回放进度和状态更新（已完成：实时显示进度条、当前时间、帧序号计数）
5e. 回放文件路径修复（已完成：正确处理调试模式下的相对路径）
5f. 回放发送状态检查（已完成：防止状态为"无"的文件导致程序崩溃）
5g. 全局暂停/恢复控制（已完成：TogglePauseAllCommand，控制串口和回放数据输入）
5h. DBC 发送（已完成：信号编码、发送列表管理、循环发送）
5i. 普通发送（已完成：HEX/ASCII发送、发送列表管理、循环发送）
5j. 日志保存（已完成：实时保存和手动保存Trace日志）
5k. 数据回放（已完成：单文件回放、进度控制、速度调节、大文件高性能）
5l. 串口原始数据日志（已完成：SerialRawLogger 异步后台写入 .txt 到 External/replayLogs/，回放兼容格式，空文件自动删除）
5m. 多文件连续回放（规划中）
5n. 代码审计清理（已完成：删除死代码/死文件，修复内存泄漏，0错误0警告）
5o. 双串口监控模式（已完成：CH1+CH2 同时监听，只收不发，独立连接/断开/错误处理）
5p. 模式切换 UI 联动（已完成：串口配置区/状态栏/发送面板/回放面板 按模式显示隐藏）
5q. 状态栏重构（已完成：ConnectionDisplayText 统一显示，指示灯灰/绿/红三色）
5r. 串口错误处理增强（已完成：ErrorOccurred 事件，致命错误自动断开+UI通知）
5s. 回放日志类型自动检测（已完成：CH1/CH2 双通道 vs TX/RX 单通道）
5t. AT 指令协议支持（已完成：ProtocolMode.AT，\r\n 行分帧，+CMD:params 解析，AT 信号解码到 Plot/Trace，AT 日志回放）
```

### 开发原则
1. **每个阶段必须可运行、可验收**，不做半成品
2. **先 Mock 数据验证 UI**，再接入真实数据
3. **新功能先写接口**（I开头），再写实现
4. **每次只做一件事**，不要同时改多个模块
5. **数据源模式切换一致性**：从回放切换到串口/双串口监控时，必须重置 Plot 光标时间上下文（`AbsoluteTimeBase`、`CursorTime`、`DeltaTime`、光标位置），禁止沿用回放残留时间基准

## 技术栈
- 语言：C# (.NET 8)
- 框架：WPF + CommunityToolkit.Mvvm
- DI：Microsoft.Extensions.DependencyInjection
- 绘图：WPF DrawingContext 自绘（FrameworkElement.OnRender，零依赖，GPU 加速）
- 通信：System.IO.Ports（串口）
- 数据格式：ASCII 指令格式 / Hex 十六进制格式 / AT 指令协议（+CMD:params）

# 注意：如果 DBC 文件中包含 DLC > 8 的消息（例如 RSSIData 或 BLMEventState），
# 请在 Vector/CANdb++ 或其他编辑器中启用 CAN FD 支持，或在消息属性中将帧类型设为 CAN FD。
# 本仓库的示例 DBC 会通过消息属性（BA_ "CAN_FD" BO_ <id> 1）以及 CM_ 注释标注需要 CAN FD 的消息。

## 项目结构
```
serial_scope_wpf/
├── App.xaml / App.xaml.cs          # 应用入口 + DI 容器配置
├── appsettings.json                # 应用配置（回放参数等）
├── AssemblyInfo.cs
├── Models/
│   ├── DbcMessage.cs               # DBC 消息模型
│   ├── DbcSendFrame.cs             # DBC 发送帧模型
│   ├── DbcSignalItem.cs            # DBC 信号项模型
│   ├── FrameDefinition.cs          # 帧定义（ID/名称/字段列表/校验方式）
│   ├── PanelInfo.cs                # 面板状态枚举（PanelState）
│   ├── PlotChannel.cs              # 波形通道模型
│   ├── ProtocolFrame.cs            # 协议帧（解析后的结构）
│   ├── ReplayFile.cs               # 回放文件信息
│   ├── SendItem.cs                 # 发送项模型
│   ├── SendListConfig.cs           # 发送列表配置
│   ├── SerialPortInfo.cs           # 串口信息
│   ├── SignalDefinition.cs         # 信号定义（名称/颜色/解码规则/单位/枚举）
│   ├── SignalItem.cs               # 信号项
│   ├── SignalMapping.cs            # 信号映射
│   ├── TraceEntry.cs               # Trace 条目
│   ├── VirtualLogList.cs           # 虚拟化日志列表（临时文件 + 行偏移索引）
│   └── YamlProtocolModels.cs       # YAML 协议模型
├── ViewModels/
│   ├── Base/                       # ViewModel 基类
│   ├── MainViewModel.cs            # 主窗口（布局管理 + 数据源切换 + 双串口 + 状态栏）
│   ├── TraceViewModel.cs           # Trace 显示（虚拟化列表）
│   ├── PlotViewModel.cs            # 波形图（通道管理 + 命令）
│   ├── DockPanelViewModel.cs       # 可停靠面板（MDI 子窗口状态）
│   ├── DbcSendViewModel.cs         # DBC 发送（信号编码 + 列表管理）
│   ├── DbcSendFrameViewModel.cs    # DBC 发送帧 ViewModel
│   ├── DbcMessageViewModel.cs      # DBC 消息 ViewModel
│   ├── DbcSignalItemViewModel.cs   # DBC 信号项 ViewModel
│   ├── ByteItemViewModel.cs        # 字节编辑 ViewModel
│   ├── RawSendViewModel.cs         # 普通发送（HEX/ASCII）
│   ├── ReplayViewModel.cs          # 回放控制
│   ├── ReplayFileViewModel.cs      # 回放文件项 ViewModel
│   ├── SendReplayViewModel.cs      # 发送回放 ViewModel
│   ├── SignalItemViewModel.cs      # 信号项 ViewModel
│   ├── TraceEntryViewModel.cs      # Trace 条目 ViewModel（高亮褪色）
│   ├── IClearable.cs               # 可清除接口
│   └── ITimeDisplayProvider.cs     # 时间显示提供者接口
├── Views/
│   ├── MainWindow.xaml             # 主窗口（MDI 容器 + 工具栏 + 状态栏）
│   ├── TraceView.xaml              # Trace 视图
│   ├── PlotView.xaml               # 波形图视图（信号列表 + 绘图区）
│   ├── DbcSendView.xaml            # DBC 发送视图
│   ├── RawSendView.xaml            # 普通发送视图
│   ├── ReplayView.xaml             # 回放视图
│   └── SendReplayView.xaml         # 发送回放视图
├── Services/
│   ├── ISerialService.cs / SerialService.cs         # 串口通信服务（支持 ErrorOccurred 事件、EnableAutoResponse 控制）
│   ├── IProtocolParser.cs / ProtocolParser.cs       # 协议解析器
│   ├── IReplayService.cs / ReplayService.cs         # 回放服务（流式读取 + 分段缓冲）
│   ├── IDbcSender.cs / DbcSender.cs                 # DBC 发送服务
│   ├── ISignalEncoder.cs / SignalEncoder.cs         # 信号编码器
│   ├── ISendListConfigService.cs / SendListConfigService.cs  # 发送列表配置
│   ├── DbcParser.cs                # DBC 文件解析器
│   ├── FrameSynchronizer.cs        # 帧同步器（组包）
│   ├── ColorPaletteService.cs      # 颜色分配服务
│   ├── ExternalFileManager.cs      # 外部文件管理
│   ├── SerialRawLogger.cs          # 串口原始数据日志（异步写入 .txt，回放兼容格式）
│   ├── SerialLogParser.cs          # 串口日志解析器（支持 CH1/CH2 + TX/RX 自动检测）
│   └── SignalMappingService.cs     # 信号映射服务
├── Controls/
│   ├── MultiChannelPlotControl.cs  # 多通道波形自绘控件（OnRender）
│   ├── MdiContainer.cs             # MDI 容器控件
│   ├── MdiChildWindow.cs           # MDI 子窗口控件
│   ├── DockablePanel.xaml          # 可停靠面板
│   └── DockablePanel.xaml.cs
├── Helpers/
│   ├── DebugLog.cs                 # 调试日志工具
│   └── RingBuffer.cs               # 环形缓冲区
├── Converters/
│   ├── BoolToVisibilityConverter.cs
│   ├── BoolToGridLengthConverter.cs
│   ├── BooleanToInverseConverter.cs
│   ├── EnumToBoolConverter.cs
│   ├── EnumToCollectionConverter.cs
│   ├── PercentageConverter.cs
│   ├── ProgressWidthConverter.cs
│   └── RemainingWidthConverter.cs
├── Infrastructure/
│   └── Config/                     # 基础设施配置
├── External/                       # 外部协议定义文件
│   ├── protocol.dbc                # DBC 协议文件
│   ├── protocol.ini                # INI 协议配置
│   ├── protocol.yaml               # YAML 协议定义
│   ├── signal_mappings.json        # 信号映射配置
│   ├── replayLogs/                 # 回放日志文件目录
│   ├── at_demo/                    # AT 指令协议示例配置目录
│   │   ├── protocol.yaml           # AT 协议定义（protocol_type: at）
│   │   ├── signal_mappings.json    # AT 信号映射（CmdName + ParamIndex）
│   │   ├── at_sample.txt           # AT 示例回放日志
│   │   └── README.md               # AT 协议说明
│   └── README.md
├── Resources/
│   ├── Styles/                     # 样式资源
│   ├── Icons/                      # 图标资源
│   └── Themes/                     # 主题资源
└── Properties/

AutoTest/                           # 自动化测试项目（必须放在此目录）
├── README.md                       # 自动化测试说明文档
├── ProtocolParserTest.cs           # 协议解析测试
├── SendTest_Old.cs                 # 旧版发送测试
├── BitFieldTest/                   # 位域处理测试
├── Com15RunTest/                   # COM15 运行测试
├── DataSentEventTest/              # 数据发送事件测试
├── DbcLoopSendTest/                # DBC 循环发送测试
├── DbcSendTest/                    # DBC 发送测试
├── DispatcherTest/                 # 调度器测试
├── ListOperationTest/              # 列表操作测试
├── MoveUpDownTest/                 # 上移下移测试
├── ProtocolTest/                   # 协议解析集成测试
├── RawSendTest/                    # 原始发送测试
├── ReplayAnalysis/                 # 回放分析测试
├── ReplayPerformanceTest/          # 回放性能测试
├── ReplayRun/                      # 回放运行测试
├── ReplayTimingTest/               # 回放时序测试
├── SendListDebugTest/              # 发送列表调试测试
├── SendListTest/                   # 发送列表测试
├── SerialProtocolTest/             # 串口协议测试
├── SettingsTest/                   # 设置测试
├── SimpleListSendTest/             # 简单列表发送测试
├── StatusBarTest/                  # 状态栏测试
└── VirtualScrollingTest/           # 虚拟滚动测试
```

## 代码规范
1. MVVM 严���分离，ViewModel 不引用 View
2. 依赖注入管理所有服务，不在 ViewModel 中 new 服务
3. 异步操作使用 async/await
4. 串口数据接收在后台线程，UI 更新通过 Dispatcher
5. 所有通信操作必须有超时和异常处理
6. 日志必须覆盖关键路径
7. 命名规范：PascalCase（公有），_camelCase（私有字段）
8. 代码必须有中文注释说明意图

## UI 规范
- 工具栏按钮：26x26，图标 14px
- 字体：Segoe UI 12px（正文），Consolas 12px（数据/十六进制）
- 状态栏高度：24px，字体 11px
- Trace 和 Plot 页面支持左右平分屏幕宽度显示
- 信号颜色循环：蓝(#0078D4)/红(#E81123)/绿(#107C10)/紫(#881798)/橙(#FF8C00)

## 回答规则
1. 代码必须完整可运行，不省略关键部分
2. 每段代码必须有中文注释说明意图
3. 涉及串口通信必须包含异常处理和超时机制
4. UI 相关必须给出 XAML + ViewModel 配对
5. 先说思路，再给代码
6. 如果问题模糊，先确认需求再回答
7. 按"UI先行 + 最小打通"策略，优先输出可运行的最小版本
8. 自动化测试项目必须放在 `AutoTest/` 目录下，不能放在项目根目录同级