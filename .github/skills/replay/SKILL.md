---
name: replay
description: 处理串口数据回放功能。当用户涉及日志回放、日志文件格式、回放控制、多文件回放时使用此技能。
---

# 技能：数据回放

## 当前完成情况
- ✅ 单文件回放、进度/状态实时更新
- ✅ 回放速度倍率 + 步进（stepMs）
- ✅ 固定 UI 刷新节拍（FPS 固定值）
- ✅ 播放/停止合并为单按钮切换
- ✅ 播放开始清空 Trace/Plot，确保回放从初始状态输出
- ✅ 空档快进（时间戳大跳变自动追帧）+ 阈值可配置
- ✅ 大文件高性能回放（1M帧/30s稳定）
- ✅ 快速启动（GetFirstLastTimestamp 只读头尾，不全量解析）
- ✅ 串口原始数据日志自动保存（SerialRawLogger → .txt，回放兼容格式）
- ✅ 日志类型自动检测（CH1/CH2 双通道 vs TX/RX 单通道，SerialLogParser.DetectLogType）
- ✅ 默认回放速度对齐 800x，速度档位包含 32x~800x 高倍选项
- ✅ AT 文本帧回放（SerialLogParser 自动检测 AT/Hex 格式，AT 帧按 CmdName 解码信号到 Plot）
- 🔄 多文件连续回放（规划中）

## 功能实现逻辑
- ReplayService 使用流式读取 + 分段缓冲（窗口加载）避免一次性加载全文件
- 非步进模式按时间差触发 FrameReady，步进模式按窗口批量发送
- UI 渲染节拍固定（FPS 固定值），播放速度与刷新节拍同步
- 空档快进：当下一帧时间差超过阈值，直接推进播放时间

## 关键实现参数
- UI 刷新节拍：默认 60 FPS（16ms），固定帧率开关默认开启
- UI Drain 预算：8ms/帧，批处理上限 2000 帧（回放不丢帧模式）
- 播放速度默认倍率：1.0x
- 步进回放默认：0ms（关闭步进）
- UI 性能告警阈值：工作耗时 50ms、延迟 200ms

## 日志文件格式（.slog，Serial Log）

### 文件头（第一行）
```
; SerialScope Log File
; StartTime: 2026-02-09 15:42:35.216
; SerialPort: COM3
; BaudRate: 115200
; Version: 1.0
```

### 数据行格式
```
相对时间戳  串口号  方向  帧ID  帧名称  帧长度  帧内容
```

### 示例文件
```
; SerialScope Log File
; StartTime: 2026-02-09 15:42:35.216
; SerialPort: COM3
; BaudRate: 115200
; Version: 1.0
0.000000  COM3  Rx  0x03  BLE_Status  8  AA 55 03 12 34 56 78 9A
0.125000  COM3  Tx  0xFF  Response    8  FF EE 03 01 02 03 04 05
0.250000  COM3  Rx  0x03  BLE_Status  8  AA 55 03 13 35 57 79 9B
0.375000  COM3  Rx  0x05  BLE_RSSI    6  AA 55 05 D3 00 2E
0.500000  COM3  Tx  0xFF  Response    8  FF EE 05 01 02 03 04 05
```

### 格式规则
- 分隔符：两个空格
- 相对时间戳：基于文件头 StartTime 的偏移（秒，6位小数）
- 帧内容：字节间空格分隔，大写十六进制
- 注释行：以 `;` 开头

## 回放文件信息模型
```csharp
public class ReplayFileInfo
{
    public string FilePath { get; set; }           // 文件路径（支持相对路径和绝对路径）
    public string FileName { get; set; }           // 文件名
    public DateTime StartTime { get; set; }        // 起始时间（从文件头读取）
    public DateTime EndTime { get; set; }          // 结束时间（从最后一行计算）
    public TimeSpan Duration { get; set; }         // 时长
    public int FrameCount { get; set; }            // 总帧数
    public bool IsSelected { get; set; }           // 是否勾选参与回放
    public long FileSize { get; set; }             // 文件大小
    public string SendStatus { get; set; }         // 发送状态（"完成"/"无"/其他）
}
```

## 文件路径处理
- 支持调试模式和发布模式下的路径解析
- 自动从输出目录向上查找项目根目录
- 路径构建：`项目根目录\Configs\frames\文件名`
- 确保在不同环境下都能正确找到配置文件

## 回放配置
```csharp
public class ReplayConfig
{
    public List<ReplayFileInfo> Files { get; set; }     // 回放文件列表（有序）
    public double SpeedMultiplier { get; set; }         // 回放速度倍率
    public ReplayState State { get; set; }              // 当前状态
}

public enum ReplayState
{
    Stopped,       // 已停止
    Playing,       // 播放中
    Paused         // 已暂停
}
```

## 回放控制功能

### 文件管理
| 操作 | 说明 |
|------|------|
| 添加文件 | 打开文件对话框，支持多选 .slog 文件 |
| 删除选中 | 删除勾选的文件 |
| 上移 | 调整文件回放顺序 |
| 下移 | 调整文件回放顺序 |
| 清空 | 清空所有文件 |

### 回放速度
| 倍速 | 说明 |
|------|------|
| 0.25x | 四分之一速度 |
| 0.5x | 半速 |
| 1x | 原速（默认） |
| 2x | 两倍速 |
| 4x | 四倍速 |
| 8x | 八倍速 |
| 16x | 十六倍速 |
| 32x~800x | 批量高速回放（步进 200ms） |

### 播放控制
| 按钮 | 功能 |
|------|------|
| ▶/⏹ 切换 | 播放/停止切换（停止回到起始位置） |
| ⏸ 暂停 | 暂停回放，保持当前位置 |

### 进度条和状态显示
- 显示总时长和当前播放位置
- 实时显示当前时间（HH:mm:ss.fff 格式）
- 显示帧序号计数
- 进度基于帧数估算（每1000帧为100%）
- 支持拖拽跳转到指定位置
- 格式：`当前时间 / 总时长`（HH:mm:ss）

### 发送状态检查
- 回放前检查文件的发送状态
- 只有状态为"完成"或空字符串的文件才能回放
- 状态为"无"的文件会跳过，避免程序崩溃
- 错误信息记录到调试日志

## 多文件连续回放
```
文件1 播放完毕 → 自动切换到文件2 → 文件2 播放完毕 → 自动切换到文件3 → ...
```
- 只回放勾选（IsSelected=true）的文件
- 按列表顺序依次回放
- 文件之间的时间间隔按实际时间差处理
- 全部播放完毕后自动停止

## 回放数据流
```
ReplayService 读取日志文件
  ↓
按时间戳定时发送 TraceRecord
  ↓
TraceViewModel 接收 → 显示在 Trace 表格
PlotViewModel 接收 → 显示在波形图
  ↓
（与实时模式共用同一套显示逻辑）
```

## 全局暂停集成
- 回放数据受全局暂停控制（MainViewModel.IsPausedAll）
- 当全局暂停激活时，回放数据被丢弃，不进入Trace和Plot显示
- 回放定时器继续运行，但数据不处理，确保暂停期间不累积延迟
- 恢复时从正确时间点继续回放

## 回放实现要点
- 使用高精度定时器（Stopwatch + Task.Delay）
- 流式读取日志文件，按窗口分段缓存，显著降低内存占用
- 大文件（>100MB）默认走分段缓存，避免一次性读全文件
- 暂停时保存当前文件索引和行号
- 停止时清空 Trace 和 Plot 数据
- 从回放模式切换到串口模式时，必须同步重置 Plot 光标时间上下文（AbsoluteTimeBase/光标时间显示/光标位置），防止回放绝对时间残留影响串口监控显示
- 速度倍率通过调整定时器间隔实现：
  实际等待 = 时间差 / SpeedMultiplier

## 回放异常修正：时间空档导致的“假卡住”

### 现象
- 监控日志显示帧数停在某个值不再增长
- `帧间隔`持续增大，Watchdog 报疑似卡住
- ReplayService 仍在循环，但下一帧时间戳与当前播放时间差距极大

### 根因
日志文件存在**时间戳长空档**（如从 17:21:43 跳到 22:55:43），
在非步进模式（stepMs=0）下会进入长时间等待，表现为“卡住”。

### 修正原理（空档快进）
- 当检测到下一帧与当前播放时间差超过阈值时，
  直接将播放时间快进到下一帧时间戳。
- 这样可以避免数小时的等待，同时保持回放顺序正确。

### 配置项
`appsettings.json`:
```
"Replay": {
  "GapFastForwardThresholdMs": 2000
}
```
说明：阈值为 0 表示关闭空档快进。

### UI 监控显示
- 回放监控 UI 已移除，性能与状态通过日志排查

## 日志记录（实时模式自动保存）
- 实时采集时自动保存日志文件
- 文件名格式：`SerialScope_YYYYMMDD_HHmmss.slog`
- 保存路径：用户配置或默认 `./Logs/`
- 文件头写入当前时间、串口配置
- 每条记录实时追加写入

## 串口原始日志格式（.txt，SerialRawLogger 生成）

### 文件特点
- 由 SerialRawLogger 在串口数据源模式下自动生成
- 文件路径：`External/replayLogs/serial_raw_{yyyyMMdd_HHmmss}.txt`
- 无文件头，每行一条收发记录
- 可直接被 SerialLogParser 解析用于回放

### 数据行格式
```
时间戳 - 方向 HEX字节数据
```

### 示例文件
```
2026-03-07 23:13:04.956 - RX 55 AA 22 00 DD FF 15 CD 00 E2 00 00 00 CC 00 00 00 00 00 00 00 00 00 00 00 CD E2 00 00 00 CC 00 00 00 00 00 00 00 00 00 B3 8E
2026-03-07 23:13:04.958 - TX 55 AA 08 00 F7 FF 01 02 03 04 05 06
```

### 格式规则
- 时间戳：`yyyy-MM-dd HH:mm:ss.fff`（绝对时间，毫秒精度）
- 方向：`RX`（接收）或 `TX`（发送）
- HEX数据：空格分隔的大写十六进制字节（包含完整帧头 55 AA ...）
- SerialLogParser 解析正则：`(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}) - (TX|RX) (.+)`

### 与 .slog 格式的区别
| 特性 | .slog | .txt (SerialRawLogger) |
|------|-------|----------------------|
| 文件头 | 有（时间/串口/波特率） | 无 |
| 时间格式 | 相对时间（秒偏移） | 绝对时间（yyyy-MM-dd HH:mm:ss.fff） |
| 数据内容 | 帧ID/帧名/帧长度 + 帧内容 | 仅原始 HEX 字节 或 AT 文本 |
| 生成方式 | TraceViewModel 写入 | SerialRawLogger 后台异步写入 |
| 回放支持 | ✅ | ✅（SerialLogParser 兼容） |

## AT 文本帧回放

### AT 日志格式
```
2026-03-30 10:00:00.000 - RX +TEMP:24.5,62.1
2026-03-30 10:00:00.100 - RX +RSSI:-55
2026-03-30 10:00:00.200 - RX +BATT:3820,92
2026-03-30 10:00:02.500 - RX +WS_DATA:0,5,hello
2026-03-30 10:00:03.800 - RX +BLECONN:0,"24:0a:c4:d6:e4:46"
```

### 自动格式检测（SerialLogParser）
- `ParseLine()` 先尝试 AT 文本帧解析（`TryParseAtLine`），匹配 `+CMD:params` 或 `AT+CMD=params` 格式
- AT 解析失败则回退到 Hex 帧解析（`ParseHexData` + 55 AA 帧头检测）
- 无需手动指定日志类型，同一日志文件可混合 AT 和 Hex 行

### AT 回放数据流
```
SerialLogParser.ParseLine(line)
  ↓
TryParseAtLine(): 正则匹配 +CMD_NAME:params / AT+CMD_NAME=params
  ↓
生成 SerialFrame (IsAtFrame=true, CmdName, AtParams, AtRawLine)
  ↓
ReplayViewModel.UpdatePlotForFrame():
  ├── frame.IsAtFrame? → GetFieldsForCmdName() + DecodeAtField()
  └── else → GetFieldsForCmd() + DecodeField() (Hex 原有逻辑)
  ↓
Plot 信号更新 + Trace 显示
```

### AT 跳过行
以下内容在回放解析时被跳过，不生成 SerialFrame：
- `OK` / `ERROR` / `FAIL` / `SEND OK` / `SEND FAIL` / `ready`

## 日志类型自动检测（双串口/单串口）

### 功能说明
- 回放时 SerialLogParser 自动检测日志文件中的方向标识
- 支持两种日志类型：
  - **CH1/CH2 格式**（双串口监听模式生成）：`时间戳 - CH1 HEX数据` / `时间戳 - CH2 HEX数据`
  - **TX/RX 格式**（单串口模式生成）：`时间戳 - TX HEX数据` / `时间戳 - RX HEX数据`
- 回放时自动还原 Trace 的方向/通道列显示

### 检测逻辑
```csharp
// SerialLogParser.DetectLogType(filePath)
// 扫描前 N 行，检查方向标识
// - 包含 "CH1" 或 "CH2" → DualChannel 类型
// - 包含 "TX" 或 "RX" → SingleChannel 类型
// - 回放时据此设置 Trace 的 Direction 字段
```

### 回放数据流（双通道日志）
```
SerialLogParser 读取 .txt 日志
  ↓
DetectLogType → DualChannel
  ↓
解析每行：时间戳 + CH1/CH2 + HEX数据
  ↓
TraceViewModel 接收 → Direction 显示 CH1/CH2
PlotViewModel 接收 → 信号解码显示波形
```