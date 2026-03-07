# SerialScope — 串口数据分析上位机# 串口示波器



## 概述## 概述



类似 CANoe/CANalyzer 的串口版数据分析工具，支持实时串口数据采集、波形显示、Trace 记录、数据回放、报文发送。支持 DBC 协议解析、ASCII 指令格式、Hex 十六进制格式。这是一个WPF串口示波器应用，支持实时数据显示和波形显示。



## 功能特性## 功能特性



### ✅ 已完成- 实时串口数据采集和显示

- **串口通信**：连接/断开/收发数据，异步后台接收，帧同步组包（立即组包 + 空闲20ms兜底）- 多通道波形显示

- **协议解析**：DBC/YAML/INI 协议文件加载，帧头识别 + 校验，信号解码（位域/大小端/有符号/枚举）- 时间轴智能显示（详见 .github/SKILL.md）

- **Trace 视图**：VirtualLogList 虚拟化列表（临时文件 + 行偏移索引），帧ID过滤，相对/绝对时间切换，高亮褪色效果（逐字节对比）- 数据回放和分析

- **波形图 Plot**：WPF DrawingContext 自绘（GPU加速），多通道/单Y轴模式，LOD 采样（Min-Max + 步进），单光标/差分光标测量，Y轴拖拽缩放平移，X轴动态刻度

- **DBC 发送**：DBC 消息加载，信号编码（位域/大小端），发送列表管理，循环发送，字节编辑与信号同步## 技术栈

- **普通发送**：HEX/ASCII 格式输入，发送列表管理，循环发送

- **日志保存**：实时自动保存 .slog 日志文件，支持手动保存- 语言：C# (.NET 8)

- **数据回放**：单文件回放，进度控制，速度调节（0.25x~8x），空档快进，大文件高性能（1M帧/30s稳定）- 框架：WPF + CommunityToolkit.Mvvm

- **全局暂停/恢复**：TogglePauseAllCommand 统一控制串口和回放数据输入- 绘图：WPF DrawingContext 自绘（FrameworkElement.OnRender）

- **MDI 窗口布局**：Cascade/TileH/TileV/Maximize 布局模式，子窗口拖拽/缩放/最小化/最大化

## 项目结构

### 🔄 规划中

- 多文件连续回放```

SerialScope/

## 技术栈├── Controls/

│   └── MultiChannelPlotControl.cs    # 时间轴实现的核心控件

| 类别 | 技术 |├── Models/

|------|------|├── ViewModels/

| 语言 | C# (.NET 8) |├── Views/

| 框架 | WPF + CommunityToolkit.Mvvm |└── Services/

| DI | Microsoft.Extensions.DependencyInjection |```

| 绘图 | WPF DrawingContext 自绘（FrameworkElement.OnRender，零依赖，GPU加速） |

| 通信 | System.IO.Ports（串口） |## 开发原则

| 数据格式 | DBC / ASCII 指令 / Hex 十六进制 |

1. MVVM 严格分离，ViewModel 不引用 View

## 构建和运行2. 依赖注入管理所有服务

3. 异步操作使用 async/await

```bash4. 串口数据接收在后台线程，UI 更新通过 Dispatcher

# 构建（0 错误 0 警告）5. 所有通信操作必须有超时和异常处理

dotnet build6. 日志必须覆盖关键路径

7. 代码必须有中文注释说明意图

# 运行

dotnet run## 详细规则

```

时间轴显示的完整规则请参考 [.github/skills/signal-plot/SKILL.md](.github/skills/signal-plot/SKILL.md)

## 项目结构



```待完善:曲线的缩放，新增dbc的发送帧，plot绘图参考scatchart的机制优化；

serial_scope_wpf/    借鉴 SciChart 的 LOD + 重采样 + FIFO 方式

├── App.xaml / App.xaml.cs          # 应用入口 + DI 容器配置    

├── appsettings.json                # 应用配置（回放参数等）### 1) 数据层：引入 **FIFO + 多分辨率缓存（LOD）**

├── Models/                         # 数据模型（17个文件）当前大概率是“单一 RingBuffer + 全量绘制”。要改为 SciChart 风格，需要：

│   ├── FrameDefinition.cs          #   帧定义（ID/名称/字段/校验）- **按通道维护 FIFO 数据缓存**

│   ├── SignalDefinition.cs         #   信号定义（名称/颜色/解码规则/单位）  - 固定长度（如 1M 点/通道），超出则自动丢弃最旧点

│   ├── PlotChannel.cs              #   波形通道（RingBuffer 数据）- **增加 LOD 缓存层**

│   ├── VirtualLogList.cs           #   虚拟化日志列表（临时文件 + 行偏移索引）  - 每个通道增加多级 LOD（例如 1x / 2x / 4x / 8x …）

│   ├── TraceEntry.cs               #   Trace 条目  - LOD 缓存是“按块重采样”后的结果

│   ├── Dbc*.cs                     #   DBC 消息/发送帧/信号项模型

│   ├── Send*.cs                    #   发送项/发送列表配置### 2) 重采样策略：按视口宽度动态采样

│   └── ...                         #   其他模型SciChart 核心逻辑：**绘制像素列数 <= 屏幕宽度**

├── ViewModels/                     # ViewModel（17个文件）- 根据 **当前 X 轴显示范围** + **控件宽度** => 计算需要的点数

│   ├── MainViewModel.cs            #   主窗口（布局管理 + 数据源切换）- 如果实际点数过多 => 使用 **下采样（min/max 或 avg）**

│   ├── TraceViewModel.cs           #   Trace 显示（VirtualLogList 虚拟化）- 选择合适 LOD（例如一列像素对应一个 LOD 的 bucket）

│   ├── PlotViewModel.cs            #   波形图（通道管理 + 命令桥接）

│   ├── DbcSendViewModel.cs         #   DBC 发送（信号编码 + 列表管理）### 3) 绘制层：只绘制当前视口 + 采样点

│   ├── RawSendViewModel.cs         #   普通发送（HEX/ASCII）目前可能是绘制全部历史数据，改造为：

│   ├── ReplayViewModel.cs          #   回放控制- `OnRender` 中只取 **当前视口范围数据**

│   └── ...                         #   其他 ViewModel- 数据来源改为 **LOD + Resample 输出**

├── Views/                          # XAML 视图（7个页面）- 点数控制在视口宽度附近（如 1-2 倍）

│   ├── MainWindow.xaml             #   主窗口（MDI 容器 + 工具栏 + 状态栏）

│   ├── TraceView.xaml              #   Trace 视图### 4) 坐标轴与缩放逻辑

│   ├── PlotView.xaml               #   波形图视图（信号列表 + 绘图区）LOD 重采样依赖 X 轴范围，必须保证：

│   ├── DbcSendView.xaml            #   DBC 发送视图- 当前 X 轴范围 (XMin/XMax) 可被快速计算

│   ├── RawSendView.xaml            #   普通发送视图- 缩放/拖拽时触发重新采样

│   ├── ReplayView.xaml             #   回放视图

│   └── SendReplayView.xaml         #   发送回放视图### 5) 数据输入流：增量刷新 + 非阻塞

├── Services/                       # 业务服务（19个文件）为了保持 UI 流畅：

│   ├── SerialService.cs            #   串口通信- 新增后台采样缓存更新（与 UI 解耦）

│   ├── ProtocolParser.cs           #   协议解析器- UI 线程只取当前 LOD 缓存

│   ├── FrameSynchronizer.cs        #   帧同步器（组包）

│   ├── ReplayService.cs            #   回放服务（流式读取 + 分段缓冲）

│   ├── DbcParser.cs / DbcSender.cs #   DBC 解析/发送## ✅ 实施顺序建议（最小可运行）

│   ├── SignalEncoder.cs            #   信号编码器

│   ├── SerialFrameLogService.cs    #   串口帧日志（实时保存 .slog）1. **先做 FIFO + 视口截取**（不做 LOD）

│   ├── SignalMappingService.cs     #   信号映射2. 再加 **按视口重采样**

│   └── ...                         #   其他服务接口与实现3. 最后补 **多级 LOD 缓存**

├── Controls/                       # 自绘控件（5个文件）

│   ├── MultiChannelPlotControl.cs  #   多通道波形自绘控件（OnRender）

│   ├── MdiContainer.cs             #   MDI 容器## ✅ 需要确认的问题（仅讨论）

│   ├── MdiChildWindow.cs           #   MDI 子窗口如果你要继续推进，需要确认以下策略：

│   └── DockablePanel.xaml/.cs      #   可停靠面板

├── Helpers/                        # 工具类1. **重采样算法**：Min/Max 还是 Avg？

│   ├── DebugLog.cs                 #   调试日志2. **LOD 级别**：按 2 倍递增？还是按固定点数？

│   └── RingBuffer.cs               #   环形缓冲区3. **FIFO 长度**：每通道最大点数是多少？

├── Converters/                     # 值转换器（8个文件）4. **X 轴时间单位**：是采样 index 还是时间戳？

├── Infrastructure/Config/          # 基础设施配置

├── External/                       # 外部协议定义文件

│   ├── protocol.dbc                #   DBC 协议文件## 待追加

│   ├── protocol.yaml               #   YAML 协议定义1.trace新增id过滤功能；trace的日期默认宽度加宽；

│   ├── signal_mappings.json        #   信号映射2.上位机存在丢帧的问题，可能是串口数据组包问题；

│   └── replayLogs/                 #   回放日志文件3.trace报文褪色功能要加上，精确到报文的字节；

└── Resources/                      # 样式/图标/主题

AutoTest/                           # 自动化测试项目（22个子目录）
├── BitFieldTest/                   #   位域处理测试
├── DbcSendTest/                    #   DBC 发送测试
├── ProtocolTest/                   #   协议解析集成测试
├── ReplayTimingTest/               #   回放时序测试
├── RawSendTest/                    #   原始发送测试
└── ...                             #   其他测试项目
```

## 开发原则

1. **MVVM 严格分离**：ViewModel 不引用 View
2. **依赖注入**：所有服务由 DI 容器管理
3. **异步操作**：async/await，串口接收在后台线程
4. **异常处理**：所有通信操作必须有超时和异常处理
5. **中文注释**：代码必须有中文注释说明意图
6. **接口先行**：新功能先写接口（I开头），再写实现
7. **每次只做一件事**：不同时改多个模块

## 性能指标

| 场景 | 指标 |
|------|------|
| 回放 1M 帧 | ~30 秒完成，UI 流畅 |
| Plot 刷新 | 20fps（50ms 节拍） |
| Trace 虚拟化 | 临时文件 + 行偏移索引，内存占用极低 |
| 波形降采样 | LOD Min-Max，最大 2000 点/通道 |
| 数据缓冲 | RingBuffer 500K 点/通道 |

## 详细规范

各模块的详细实现规范请参考：
- [串口协议](../.github/skills/serial_protocol/SKILL.md)
- [波形图](../.github/skills/signal-plot/SKILL.md)
- [Trace视图](../.github/skills/trace-view/SKILL.md)
- [数据回放](../.github/skills/replay/SKILL.md)
- [发送面板](../.github/skills/send-panel/SKILL.md)
- [XAML界面](../.github/skills/xaml-generation/SKILL.md)
- [自动化测试](../.github/skills/auto-test/SKILL.md)
