# SerialScope — 串口数据分析上位机


## 概述

类似 CANoe/CANalyzer 的串口版数据分析工具，支持实时串口数据采集、波形显示、Trace 记录、数据回放、报文发送。支持 DBC 协议解析、ASCII 指令格式、Hex 十六进制格式。

## 功能特性

### ✅ 已完成

- **串口通信**：连接/断开/收发数据，异步后台接收，帧同步组包（立即组包 + 空闲20ms兜底）
- **双串口监控**：CH1+CH2 同时监听两个串口（只收不发），独立连接/断开/错误处理，自动关闭发送面板
- **串口错误处理**：ErrorOccurred 事件驱动，致命错误自动断开+UI通知，连接异常预检测（端口不存在/被占用）
- **协议解析**：DBC/YAML/INI 协议文件加载，帧头识别 + 校验，信号解码（位域/大小端/有符号/枚举）
- **Trace 视图**：VirtualLogList 虚拟化列表（临时文件 + 行偏移索引），帧ID过滤，相对/绝对时间切换，高亮褪色效果（逐字节对比）
- **波形图 Plot**：WPF DrawingContext 自绘（GPU加速），多通道/单Y轴模式，LOD 采样（Min-Max + 步进），单光标/差分光标测量，Y轴拖拽缩放平移，X轴动态刻度
- **DBC 发送**：DBC 消息加载，信号编码（位域/大小端），发送列表管理，循环发送，字节编辑与信号同步
- **普通发送**：HEX/ASCII 格式输入，发送列表管理，循环发送
- **日志保存**：实时自动保存 .slog 日志文件，支持手动保存
- **串口原始数据日志**：SerialRawLogger 异步后台写入 .txt 到 External/replayLogs/，回放兼容格式，空文件自动删除
- **数据回放**：单文件回放，进度控制，速度调节（0.25x~8x），空档快进，大文件高性能（1M帧/30s稳定），日志类型自动检测（CH1/CH2 vs TX/RX）
- **全局暂停/恢复**：TogglePauseAllCommand 统一控制串口和回放数据输入
- **模式切换 UI 联动**：串口配置区/状态栏/发送面板/回放面板按模式（单串口/回放/双串口）自动显示隐藏
- **状态栏**：连接指示灯（灰=未连接/绿=已连接/红=异常），单串口/双串口自适应显示，统一 ConnectionDisplayText
- **MDI 窗口布局**：Cascade/TileH/TileV/Maximize 布局模式，子窗口拖拽/缩放/最小化/最大化

### 🔄 规划中

- 多文件连续回放

## 技术栈

| 类别 | 技术 |
|------|------|
| 语言 | C# (.NET 8) |
| 框架 | WPF + CommunityToolkit.Mvvm |
| DI | Microsoft.Extensions.DependencyInjection |
| 绘图 | WPF DrawingContext 自绘（FrameworkElement.OnRender，零依赖，GPU加速） |
| 通信 | System.IO.Ports（串口） |
| 数据格式 | DBC / ASCII 指令 / Hex 十六进制 |

## 构建和运行

```bash
# 构建（0 错误 0 警告）
dotnet build

# 运行
dotnet run
```

## 项目结构

```
serial_scope_wpf/
├── App.xaml / App.xaml.cs          # 应用入口 + DI 容器配置
├── appsettings.json                # 应用配置（回放参数等）
├── Models/                         # 数据模型
│   ├── FrameDefinition.cs          #   帧定义（ID/名称/字段/校验）
│   ├── SignalDefinition.cs         #   信号定义（名称/颜色/解码规则/单位）
│   ├── PlotChannel.cs              #   波形通道（RingBuffer 数据）
│   ├── VirtualLogList.cs           #   虚拟化日志列表（临时文件 + 行偏移索引）
│   ├── TraceEntry.cs               #   Trace 条目
│   ├── Dbc*.cs                     #   DBC 消息/发送帧/信号项模型
│   ├── Send*.cs                    #   发送项/发送列表配置
│   └── ...                         #   其他模型
├── ViewModels/                     # ViewModel
│   ├── MainViewModel.cs            #   主窗口（布局管理 + 数据源切换 + 双串口 + 状态栏）
│   ├── TraceViewModel.cs           #   Trace 显示（VirtualLogList 虚拟化）
│   ├── PlotViewModel.cs            #   波形图（通道管理 + 命令桥接）
│   ├── DbcSendViewModel.cs         #   DBC 发送（信号编码 + 列表管理）
│   ├── RawSendViewModel.cs         #   普通发送（HEX/ASCII）
│   ├── ReplayViewModel.cs          #   回放控制
│   └── ...                         #   其他 ViewModel
├── Views/                          # XAML 视图
│   ├── MainWindow.xaml             #   主窗口（MDI 容器 + 工具栏 + 状态栏）
│   ├── TraceView.xaml              #   Trace 视图
│   ├── PlotView.xaml               #   波形图视图（信号列表 + 绘图区）
│   ├── DbcSendView.xaml            #   DBC 发送视图
│   ├── RawSendView.xaml            #   普通发送视图
│   ├── ReplayView.xaml             #   回放视图
│   └── SendReplayView.xaml         #   发送回放视图
├── Services/                       # 业务服务
│   ├── SerialService.cs            #   串口通信（支持 ErrorOccurred 事件、EnableAutoResponse 控制）
│   ├── ProtocolParser.cs           #   协议解析器
│   ├── FrameSynchronizer.cs        #   帧同步器（组包）
│   ├── ReplayService.cs            #   回放服务（流式读取 + 分段缓冲）
│   ├── DbcParser.cs / DbcSender.cs #   DBC 解析/发送
│   ├── SignalEncoder.cs            #   信号编码器
│   ├── SerialRawLogger.cs          #   串口原始数据日志（异步写入 .txt，回放兼容格式）
│   ├── SerialLogParser.cs          #   串口日志解析器（支持 CH1/CH2 + TX/RX 自动检测）
│   ├── SignalMappingService.cs     #   信号映射
│   └── ...                         #   其他服务接口与实现
├── Controls/                       # 自绘控件
│   ├── MultiChannelPlotControl.cs  #   多通道波形自绘控件（OnRender）
│   ├── MdiContainer.cs             #   MDI 容器
│   ├── MdiChildWindow.cs           #   MDI 子窗口
│   └── DockablePanel.xaml/.cs      #   可停靠面板
├── Helpers/                        # 工具类
│   ├── DebugLog.cs                 #   调试日志
│   └── RingBuffer.cs               #   环形缓冲区
├── Converters/                     # 值转换器
├── Infrastructure/Config/          # 基础设施配置
├── External/                       # 外部协议定义文件
│   ├── protocol.dbc                #   DBC 协议文件
│   ├── protocol.yaml               #   YAML 协议定义
│   ├── signal_mappings.json        #   信号映射配置
│   └── replayLogs/                 #   回放日志文件目录（SerialRawLogger 输出）
└── Resources/                      # 样式/图标/主题

AutoTest/                           # 自动化测试项目
├── BitFieldTest/                   #   位域处理测试
├── DbcSendTest/                    #   DBC 发送测试
├── ProtocolTest/                   #   协议解析集成测试
├── ReplayTimingTest/               #   回放时序测试
├── RawSendTest/                    #   原始发送测试
└── ...                             #   其他测试项目
```

## 性能指标

| 场景 | 指标 |
|------|------|
| 回放 1M 帧 | ~30 秒完成，UI 流畅 |
| Plot 刷新 | 20fps（50ms 节拍） |
| Trace 虚拟化 | 临时文件 + 行偏移索引，内存占用极低 |
| 波形降采样 | LOD Min-Max，最大 2000 点/通道 |
| 数据缓冲 | RingBuffer 500K 点/通道 |
| 串口日志写入 | < 1μs/帧（异步队列入队），对正常功能影响 < 1% |

## 开发原则

1. **MVVM 严格分离**：ViewModel 不引用 View
2. **依赖注入**：所有服务由 DI 容器管理
3. **异步操作**：async/await，串口接收在后台线程
4. **异常处理**：所有通信操作必须有超时和异常处理
5. **中文注释**：代码必须有中文注释说明意图
6. **接口先行**：新功能先写接口（I开头），再写实现
7. **每次只做一件事**：不同时改多个模块

## 详细规范

各模块的详细实现规范请参考：
- [串口协议](.github/skills/serial_protocol/SKILL.md)
- [波形图](.github/skills/signal-plot/SKILL.md)
- [Trace视图](.github/skills/trace-view/SKILL.md)
- [数据回放](.github/skills/replay/SKILL.md)
- [发送面板](.github/skills/send-panel/SKILL.md)
- [XAML界面](.github/skills/xaml-generation/SKILL.md)
- [自动化测试](.github/skills/auto-test/SKILL.md)


## 后续计划
1. ✅ ~~支持多串口同时监控和收发数据~~（已完成：双串口监控模式，CH1+CH2 同时监听，方向列改为通道列，发送面板隐藏，状态栏双通道，日志格式兼容）

2. 支持AT指令模式,即字符串方式，与当前十六进制协议解析进行二选一；
    AT指令基本格式：设置和响应格式：AT+XXX=YY/r/n;查询和请求格式：AT+XXX?/r/n;
    具体指令内容XXX，通过yaml提供，指令内容YY还没想好用什么方式给出，比如AT+ADVSET=01/r/n，对应01是十六进制字符串1
  AT模式下ui需要对应的同步跟新切换：plot里面信号列表，就需要来自at指令的数据文件，yaml或者json里面提取；
  trace页面里面帧ID标题要改成at指令里面从XXX内容，DBC发送和普通发送页面没了，改成AT指令发送页面，暂时还没想好怎么规划
  要求方便好用，清晰明了，总共指令大概三十条；有查询，有设置，设置的话不同参数指令要求人性化输入，如果有校验可以自动校验；
  个别特殊指令，就可能就一个按钮自动代码实现；

测试：串口仿真通过虚拟串口方式，底层收发绑定在一起两端都可以模拟数据的异常，验证上位机的性能和异常处理；