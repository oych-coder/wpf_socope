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

### 待完成功能
- 🔄 多文件连续回放
- 🔄 自动化测试完善

### 技术栈
- 语言：C# (.NET 8)
- 框架：WPF + CommunityToolkit.Mvvm
- DI：Microsoft.Extensions.DependencyInjection
- 日志：Serilog
- 绘图：WPF DrawingContext 自绘（FrameworkElement.OnRender，零依赖，GPU加速）
- 通信：System.IO.Ports（串口）
- 数据格式：ASCII指令格式 / Hex十六进制格式 / DBC文件支持

### 构建和运行状态
- **构建**：✅ 成功（dotnet build），有少量非致命警告。
- **运行**：✅ 可运行，UI完整，串口通信正常。
- **测试**：有AutoTest目录下的自动化测试项目（ProtocolTest、SendTest等），需进一步完善。

## 项目技能（Skills）总结
项目涉及的核心技能和模块：

### 1. Serial Protocol（串口协议）
- 实现串口通信、数据解析、帧校验。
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
5h. DBC 发送
5i. 普通发送
5j. 日志保存
5k. 数据回放
5l. 多文件连续回放
```

### 开发原则
1. **每个阶段必须可运行、可验收**，不做半成品
2. **先 Mock 数据验证 UI**，再接入真实数据
3. **新功能先写接口**（I开头），再写实现
4. **每次只做一件事**，不要同时改多个模块

## 技术栈
- 语言：C# (.NET 8)
- 框架：WPF + CommunityToolkit.Mvvm
- DI：Microsoft.Extensions.DependencyInjection
- 日志：Serilog
- 绘图：WPF DrawingContext 自绘（FrameworkElement.OnRender，零依赖，GPU 加速）
- 通信：System.IO.Ports（串口）
- 数据格式：ASCII 指令格式 / Hex 十六进制格式

# 注意：如果 DBC 文件中包含 DLC > 8 的消息（例如 RSSIData 或 BLMEventState），
# 请在 Vector/CANdb++ 或其他编辑器中启用 CAN FD 支持，或在消息属性中将帧类型设为 CAN FD。
# 本仓库的示例 DBC 会通过消息属性（BA_ "CAN_FD" BO_ <id> 1）以及 CM_ 注释标注需要 CAN FD 的消息。

## 项目结构
```
SerialScope/
├── App.xaml / App.xaml.cs
├── Models/
│   ├── TraceRecord.cs              # Trace 记录模型
│   ├── SignalDefinition.cs         # 信号定义（名称/颜色/解码规则/单位/枚举）
│   ├── FrameDefinition.cs          # 帧定义（ID/名称/字段列表/校验方式）
│   ├── FieldDefinition.cs          # 字段定义（偏移/长度/类型/因子/枚举）
│   ├── SerialConfig.cs             # 串口配置
│   ├── ProtocolFrame.cs            # 协议帧（解析后的结构）
│   ├── ReplayFileInfo.cs           # 回放文件信息
│   └── ReplayConfig.cs             # 回放配置
├── ViewModels/
│   ├── MainViewModel.cs            # 主窗口（布局管理）
│   ├── TraceViewModel.cs           # Trace 显示
│   ├── PlotViewModel.cs            # 波形图
│   ├── SignalListViewModel.cs      # 信号列表
│   ├── ToolbarViewModel.cs         # 工具栏
│   ├── StatusBarViewModel.cs       # 状态栏
│   ├── DbcSendViewModel.cs         # 类DBC发送
│   ├── RawSendViewModel.cs         # 普通发送
│   └── ReplayViewModel.cs          # 回放控制
├── Views/
│   ├── MainWindow.xaml             # 主窗口
│   ├── TraceView.xaml              # Trace 视图
│   ├── PlotView.xaml               # 波形图视图
│   ├── SignalListView.xaml         # 信号列表视图
│   ├── DbcSendView.xaml            # 类DBC发送视图
│   ├── RawSendView.xaml            # 普通发送视图
│   ├── ReplayView.xaml             # 回放视图
│   └── SettingsDialog.xaml         # 设置弹窗
├── Services/
│   ├── ISerialService.cs
│   ├── SerialService.cs
│   ├── IProtocolParser.cs
│   ├── ProtocolParser.cs
│   ├── ISignalDecoder.cs
│   ├── SignalDecoder.cs
│   ├── IFrameDatabase.cs
│   ├── FrameDatabase.cs
│   ├── IReplayService.cs
│   ├── ReplayService.cs
│   ├── ILogFileService.cs
│   └── LogFileService.cs
├── Controls/
│   ├── MultiChannelPlot.cs
│   ├── SignalCheckList.cs
│   └── HighlightDataGrid.cs
├── Helpers/
│   ├── ByteHelper.cs
│   ├── RingBuffer.cs
│   ├── TimeStampHelper.cs
│   └── EndiannessHelper.cs
├── Resources/
│   ├── Styles/
│   ├── Icons/
│   └── Themes/
├── AutoTest/                       # 自动化测试项目（必须放在此目录）
│   ├── README.md                   # 自动化测试说明文档
│   ├── SendTest_Old.cs             # 旧版发送测试
│   ├── DispatcherTest/             # 调度器测试
│   ├── ProtocolTest/               # 协议解析测试
│   ├── SendTest/                   # 发送功能测试
│   ├── RawSendTest/                # 原始发送测试
│   ├── SendListTest/               # 发送列表测试
│   ├── SimpleListSendTest/         # 简单列表发送测试
│   └── DbcTest/                    # DBC功能测试
└── Configs/                        # 注意：此目录已移除，配置文件移至 External/
    ├── appsettings.json
    └── frames/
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