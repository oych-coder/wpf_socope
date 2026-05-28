---
name: seri## 功能实现逻辑
- 按帧头识别协议帧，提取数据区并校验
- 字段解析按大小端## 功能实现逻辑
- 按帧头识别协议帧，提取数据区并校验
- 字段解析按大小端/位偏移组合，再进行物理值换算
- SignalMapping 驱动 Plot/Trace 的信号显示与单位
- 串口接收采用## 数据源格式

### ASCII 指令格式（AT 模式）
```
AT+CMD=param1,param2\r\n          → 发送命令
+CMD:result1,result2\r\n          → 上报/响应（被解析为信号）
OK\r\n                            → 状态行（跳过，不生成帧）
```
- 以换行符（\r\n）为帧结束标志
- 可打印字符，直接显示
- 协议类型：`protocol_type: at`（protocol.yaml）
- 信号映射：按 `cmdName` 字符串匹配 + `paramIndex` 参数索引提取

### AT 支持的上报格式
| 格式 | 示例 | 说明 |
|------|------|------|
| 上报/响应 | `+TEMP:25.3,65.2` | CmdName=TEMP, Params=[25.3, 65.2] |
| 查询响应 | `+BLEADDR:"24:0a:c4:d6:e4:46"` | 双引号包裹的参数自动去引号 |
| 发送命令 | `AT+CWMODE=1` | CmdName=CWMODE, Params=[1] |
| 无参数命令 | `AT+RESTORE` | CmdName=RESTORE, Params=[] |
| 状态行 | `OK` / `ERROR` / `FAIL` | 跳过，不生成 SerialFrame |20ms兜底"的策略
- **AT 模式**：按 \r\n 行结束符分帧，正则匹配 +CMD:params 格式提取命令名和参数列表

## 双协议模式（ProtocolMode）

### 协议模式枚举
```csharp
public enum ProtocolMode
{
    Hex,  // 二进制帧模式（55 AA 帧头 + 长度 + CRC）
    AT    // AT 文本指令模式（\r\n 行结束符分帧）
}
```

### 协议模式切换
- `protocol.yaml` 中 `protocol_type: at` 或 `protocol_type: hex`（默认 hex）
- 加载配置时 `ProtocolParser.ProtocolType` 读取协议类型
- `MainViewModel.SyncProtocolModeToSerialService()` 将类型同步到 SerialService
- AT 模式跳过 FrameSynchronizer 初始化（无需帧头/长度/校验组包）

### AT 模式数据接收（SerialService）
```
串口接收字节 → UTF8 解码 → 追加到 _atLineBuffer
  ↓
ExtractAtLines()：查找 \r\n 行边界
  ↓
跳过状态行（OK/ERROR/FAIL/SEND OK/SEND FAIL/ready）
  ↓
BuildAtSerialFrame()：正则匹配 +CMD_NAME:params
  ↓
SplitAtParams()：智能分割参数（逗号分隔，尊重双引号）
  ↓
生成 SerialFrame（CmdName + AtParams + AtRawLine）
  ↓
触发 DataReceived 事件
```

### AT 行缓冲区
- `StringBuilder _atLineBuffer`，最大 4096 字符
- 超限自动清空，防止异常堆积
- 断开连接时清空

### SerialFrame AT 扩展字段
```csharp
public string? CmdName { get; set; }        // AT 命令名（如 "WS_DATA"）
public string[]? AtParams { get; set; }      // 参数数组（逗号分隔后）
public string? AtRawLine { get; set; }       // 原始文本行
public bool IsAtFrame => !string.IsNullOrEmpty(CmdName);
```

## AT 信号映射（signal_mappings.json）

### AT 模式映射格式
```json
{
  "mappings": [
    {
      "cmdName": "TEMP",
      "fields": [
        { "signal": "device_temp", "paramIndex": 0, "type": "float", "unit": "°C" },
        { "signal": "device_humidity", "paramIndex": 1, "type": "float", "unit": "%" }
      ]
    }
  ]
}
```
- `cmdName`（字符串）替代 `cmd`（字节值）做命令匹配
- `paramIndex`（int）替代 `offsetByte`（字节偏移）定位参数
- `GetFieldsForCmdName(string)` 按命令名匹配，`GetFieldsForCmd(byte)` 仅匹配 Hex 映射（cmdName 为空的映射）

### AT 字段解码（DecodeAtField）
支持的 Type 类型：
| Type | 说明 | 示例 |
|------|------|------|
| string | 字符串直接返回 | "hello" → "hello" |
| int/int32/decimal | 整数解析 + Factor | "25" × 0.1 → "2.5" |
| uint8/uint16/uint32 | 无符号整数 | "3820" → "3820" |
| int8/int16 | 有符号小整数 | "-67" → "-67" |
| float/float32/double | 浮点数 + Factor | "25.3" × 1.0 → "25.300" |
| hex | 十六进制字符串直接返回 | "020A0607FF" |
| 默认 | 尝试数值解析，失败返回原始字符串 | |

## AT 配置目录（External/at_demo/）
- `protocol.yaml`：`protocol_type: at`
- `signal_mappings.json`：AT 命令映射（cmdName + paramIndex）
- `replayLogs/at_sample.txt`：AT 回放示例日志
- 通过上位机"选择配置文件目录"切换到此目录即可启用 AT 模式合，再进行物理值换算
- SignalMapping 驱动 Plot/Trace 的信号显示与单位
- 串口接收采用"立即组包 + 空闲20ms兜底"的策略

## 串口原始数据日志（SerialRawLogger）

### 功能说明
- 串口连接时自动在 `External/replayLogs/` 创建 `.txt` 日志文件
- 实时记录所有 RX/TX 原始字节数据（异步后台写入，不阻塞串口线程）
- 串口断开或程序退出时关闭文件；无数据写入则自动删除空文件
- 回放模式不写日志（仅串口数据源模式写入）
- 生成的 `.txt` 文件可直接用于数据回放（与 SerialLogParser 格式兼容）

### 日志文件格式

#### Hex 模式
```
2026-03-07 15:42:35.216 - RX 55 AA 0A 00 F5 FF 01 02 03 04 05 06 07 08 09 0A CB 2C
2026-03-07 15:42:35.220 - TX 55 AA 08 00 F7 FF 01 02 03 04 05 06
```

#### AT 模式
```
2026-03-30 15:42:35.216 - RX +TEMP:25.3,65.2
2026-03-30 15:42:35.316 - RX +RSSI:-67
2026-03-30 15:42:35.420 - TX AT+CWMODE=1
```
- AT 模式使用 `LogReceivedText()` 直接记录原始文本行（不做 hex 转换）
- 每行格式与 Hex 模式相同：`时间戳 - 方向 内容`
- 每行格式：`时间戳 - 方向 HEX数据`
- 时间戳：`yyyy-MM-dd HH:mm:ss.fff`（绝对时间，毫秒精度）
- 方向：`RX`（接收）或 `TX`（发送）
- HEX数据：空格分隔的大写十六进制字节

### 文件命名
- 格式：`serial_raw_{yyyyMMdd_HHmmss}.txt`
- 路径：`External/replayLogs/`（运行目录下）

### 架构设计
- `BlockingCollection<LogEntry>` 有界队列（上限 50,000），生产者-消费者模式
- 后台 Task 线程批量消费：`Take` 阻塞等待 → `TryTake` 批量取 → 一次 `Flush`
- `TryAdd` 非阻塞入队，队列满时静默丢弃，不阻塞串口接收
- 性能开销：< 1μs/帧（仅入队），对正常功能影响 < 1%otocol
description: 解析串口通信协议帧和信号字段。当用户涉及协议格式、帧解析、信号定义、字段提取、数据格式时使用此技能。
---

# 技能：串口协议与信号解析

## 当前完成情况
- ✅ 串口帧解析与校验
- ✅ DBC/字段解码与信号映射
- ✅ 信号最小/最大值优先使用 DBC 定义
- ✅ 帧同步器（FrameSynchronizer）组包
- ✅ 信号映射服务（SignalMappingService）驱动 Plot/Trace 显示
- ✅ 串口原始数据日志（SerialRawLogger，异步队列写入 .txt，回放兼容格式）
- ✅ 双串口监控模式（DualMonitor：同时监听两个串口，只收不发）
- ✅ 串口错误处理（ErrorOccurred 事件，致命错误自动断开）
- ✅ 连接异常预检测（端口不存在/被占用，ConnectAsync 内部捕获）
- ✅ 0x16/0xA7 相关信号映射补全，支持多设备 handle/状态解析
- ✅ AT 指令协议支持（双协议模式：Hex 二进制帧 + AT 文本指令，通过 protocol_type 配置切换）
- ✅ AT 行分帧（\r\n 行结束符，SerialService AT 模式行缓冲区）
- ✅ AT 信号解码（按 CmdName 匹配 + ParamIndex 参数索引提取）
- ✅ AT 日志记录（SerialRawLogger.LogReceivedText，文本直接写入，回放兼容）
- ✅ AT 回放解析（SerialLogParser 自动检测 AT/Hex 格式）

## 功能实现逻辑
- 按帧头识别协议帧，提取数据区并校验
- 字段解析按大小端/位偏移组合，再进行物理值换算
- SignalMapping 驱动 Plot/Trace 的信号显示与单位
 - 串口接收采用“立即组包 + 空闲20ms兜底”的策略

## 数据源格式

### ASCII 指令格式
```
AT+CMD=param1,param2\r\n
+CMD:result1,result2\r\n
OK\r\n
```
- 以换行��（\r\n）为帧结束标志
- 可打印字符，直接显示

### Hex 十六进制格式
```
AA 55 [CMD] [DATA...] [校验]
FF EE [CMD] [DATA...] [校验]
```
- 以帧头（AA 55 / FF EE）为起始标志
- 二进制数据，显示为十六进制

## 帧定义（类 DBC）

### FrameDefinition 帧定义
```csharp
public class FrameDefinition
{
    public byte FrameId { get; set; }              // 帧ID
    public string FrameName { get; set; }          // 帧名称
    public byte[] Header { get; set; }             // 帧头（如 AA 55）
    public int DataLength { get; set; }            // 数据长度
    public ChecksumType Checksum { get; set; }     // 校验方式（None/Sum/CRC8/CRC16）
    public List<FieldDefinition> Fields { get; set; } // 字段列表
}
```

### FieldDefinition 字段定义
```csharp
public class FieldDefinition
{
    public string FieldName { get; set; }          // 字段名
    public int ByteOffset { get; set; }            // 在帧数据区的字节偏移
    public int BitOffset { get; set; }             // 位偏移（0~7）
    public int BitLength { get; set; }             // 位长度（1~64）
    public FieldType DataType { get; set; }        // 数据类型
    public Endianness ByteOrder { get; set; }      // 大端/小端
    public bool IsSigned { get; set; }             // 有符号/无符号
    public double Factor { get; set; }             // 系数
    public double Offset { get; set; }             // 偏移量
    public double MinValue { get; set; }           // 最小值
    public double MaxValue { get; set; }           // 最大值
    public string Unit { get; set; }               // 单位
    public Dictionary<int, string> EnumValues { get; set; } // 枚举映射
}

public enum FieldType
{
    Bit,              // 单bit（0/1）
    Byte,             // 单字节
    MultiBytes,       // 多字节组合
    Float,            // 32位浮点
    Double            // 64位浮点
}

public enum Endianness
{
    LittleEndian,     // 小端（Intel）
    BigEndian         // 大端（Motorola）
}

public enum ChecksumType
{
    None,             // 无校验
    Sum8,             // 字节累加和
    XOR,              // 异或校验
    CRC8,             // CRC-8
    CRC16             // CRC-16
}
```

## 字段解码规则

### 提取流程
```
原始字节 → 按偏移提取 → 按大小端组合 → 有符号/无符号解释 → 物理值换算
```

### 物理值换算公式
```
物理值 = 原始值 × Factor + Offset
```

### 解码示例
```
帧数据：AA 55 03 12 34 56 78 9A BC
字段定义：
  名称: Temperature
  ByteOffset: 3
  BitOffset: 0
  BitLength: 16
  ByteOrder: BigEndian
  IsSigned: true
  Factor: 0.1
  Offset: -40
  Unit: ℃

解码：
  原始字节: 12 34（偏移3开始，2字节）
  大端组合: 0x1234 = 4660
  有符号: 4660（正数不变）
  物理值: 4660 × 0.1 + (-40) = 426.0 ℃
```

### 枚举字段示例
```
字段定义：
  名称: DeviceStatus
  BitLength: 8
  EnumValues:
    0: "离线"
    1: "空闲"
    2: "运行中"
    3: "错误"

原始值 2 → 显示 "运行中"
```

## 协议解析实现规则
- 解析器必须实现 IProtocolParser 接口
- 支持 ASCII 和 Hex 两种模式切换
- 必须处理粘包/拆包
- 使用环形缓冲区缓存未完成的帧
- 帧头搜索使用状态机模式
- 校验失败的帧标记为"校验错误"，不丢弃，在 Trace 中显示
- 解析在后台线程执行，结果通过事件通知

## 串口接收组包策略（实时）
- 收到数据后立即尝试从缓存中提取完整帧，能组到多少包就立刻上报
- 空闲超过 20ms 视为帧边界，最后尝试组包
- 超过 20ms 仍无法组包的残余数据会被丢弃

## 双串口监控模式（DualMonitor）

### 功能说明
- 同时监听两个串口（CH1 + CH2），用于监视设备两端的数据收发
- 只收不发：禁用所有发送功能（DBC发送、普通发送），关闭发送/回放面板
- 自动应答关闭（`EnableAutoResponse = false`），避免监听模式下干扰设备通信
- 每个串口独立连接/断开/错误处理

### 架构设计
```
MainViewModel
├── _serialService  (CH1, ISerialService, DI 注入)
├── _serialService2 (CH2, ISerialService, new SerialService())
│
├── OnDataReceivedCH1(sender, data)  → Direction = "CH1"
├── OnDataReceivedCH2(sender, data)  → Direction = "CH2"
│
├── ToggleDualConnectionAsync()
│   ├── 检查 CH1/CH2 串口选择（不能为空、不能相同）
│   ├── CH1: _serialService.ConnectAsync() + 关闭自动应答
│   ├── CH2: _serialService2.ConnectAsync() + 关闭自动应答
│   ├── 独立报告连接结果（SetConnectionResult / SetConnectionResult2）
│   └── 异常处理（UnauthorizedAccessException/IOException/通用异常）
│
├── DisconnectDualIfNeededAsync()
│   ├── await _serialService.DisconnectAsync()
│   ├── await _serialService2.DisconnectAsync()
│   └── 清理事件订阅
│
└── OnSerialError(sender, errorMessage)
    ├── 通过 sender == _serialService2 区分 CH1/CH2
    └── 路由到 SetConnectionResult / SetConnectionResult2
```

### SerialService 增强
```csharp
// 错误事件（致命读取异常时触发）
public event EventHandler<string>? ErrorOccurred;

// 自动应答控制（双串口监听模式下关闭）
public bool EnableAutoResponse { get; set; } = true;

// ConnectAsync 异常预检测
// - 端口不存在 → IOException → ErrorOccurred
// - 端口被占用 → UnauthorizedAccessException → ErrorOccurred
// - 内部 Task.Run 捕获，不抛出到调用方
```

### 数据源模式枚举
```csharp
public enum DataSourceMode
{
    Serial,       // 单串口（收发）
    Playback,     // 日志回放
    DualMonitor   // 双串口监听（只收不发）
}
```

### 模式切换 UI 可见性对照表
| 元素 | 单串口(Serial) | 日志回放(Playback) | 双串口(DualMonitor) |
|------|---------------|-------------------|-------------------|
| 串口配置区 | ✅ 显示 | ❌ 隐藏 | ✅ 显示（CH1+CH2） |
| 状态栏串口状态 | ✅ "串口:" | ❌ 隐藏 | ✅ "CH1:" + "CH2:" |
| 状态栏计数 | ✅ 接收+发送 | ❌ 隐藏 | ✅ CH1接收+CH2接收 |
| DBC发送 Tab | ✅ | ❌+停止 | ❌+停止 |
| 普通发送 Tab | ✅ | ❌+停止 | ❌+停止 |
| 回放 Tab | ❌ | ✅ | ❌ |
| 发送/回放面板 | ✅ | ✅ | ❌ 关闭 |
| 连接指示灯 | 1个 | 隐藏 | 2个（CH1+CH2） |

### 状态栏连接指示灯颜色
| 状态 | 颜色 | 说明 |
|------|------|------|
| 未连接 | 灰色(Gray) | 初始状态/断开后 |
| 已连接 | 绿色(Green) | 连接成功 |
| 异常 | 红色(Red) | 连接失败/通信异常 |

### 关键属性（MainViewModel）
```csharp
// 模式判断属性
public bool IsDualMonitorMode => DataSourceMode == DataSourceMode.DualMonitor;
public bool IsSingleSerialMode => DataSourceMode != DataSourceMode.DualMonitor;
public bool IsSingleSerialDataMode => DataSourceMode == DataSourceMode.Serial;
public bool IsSerialConfigVisible => DataSourceMode != DataSourceMode.Playback;
public bool IsSerialStatusVisible => DataSourceMode != DataSourceMode.Playback;

// 动态标签
public string DirectionColumnHeader => IsDualMonitorMode ? "通道" : "方向";
public string PortLabel => IsDualMonitorMode ? "CH1:" : "串口:";

// 连接状态（统一显示文本）
public string ConnectionDisplayText { get; set; }   // CH1 或单串口
public string ConnectionDisplayText2 { get; set; }  // CH2
public Brush ConnectionIndicator { get; set; }      // CH1 指示灯颜色
public Brush ConnectionIndicator2 { get; set; }     // CH2 指示灯颜色
```

### CH1/CH2 日志格式
双串口模式下 SerialRawLogger 记录格式：
```
2026-03-07 15:42:35.216 - CH1 55 AA 0A 00 F5 FF 01 02 03 04 05 06 07 08 09 0A CB 2C
2026-03-07 15:42:35.220 - CH2 55 AA 08 00 F7 FF 01 02 03 04 05 06
```
- 方向标识从 `RX/TX` 变为 `CH1/CH2`（通道号标识数据来源）

## 帧定义文件格式（JSON，类 DBC）
```json
{
  "frames": [
    {
      "id": "0x03",
      "name": "BLE_Status",
      "header": "AA55",
      "dataLength": 8,
      "checksum": "CRC8",
      "fields": [
        {
          "name": "Connected",
          "byteOffset": 0,
          "bitOffset": 0,
          "bitLength": 1,
          "type": "Bit",
          "enumValues": { "0": "断开", "1": "已连接" }
        },
        {
          "name": "RSSI",
          "byteOffset": 1,
          "bitOffset": 0,
          "bitLength": 8,
          "type": "Byte",
          "isSigned": true,
          "factor": 1,
          "offset": 0,
          "unit": "dBm",
          "min": -127,
          "max": 0
        },
        {
          "name": "MTU",
          "byteOffset": 2,
          "bitOffset": 0,
          "bitLength": 16,
          "type": "MultiBytes",
          "byteOrder": "LittleEndian",
          "isSigned": false,
          "factor": 1,
          "offset": 0,
          "unit": "bytes",
          "min": 23,
          "max": 517
        }
      ]
    }
  ]
}
```

## 最近更新（位域处理增强）

### 位域读写函数
- 新增 `ExtractUnsignedValue` 和 `SetUnsignedValue` 函数，支持 Intel/Motorola 大小端
- 支持有符号/无符号值处理，包括 two's complement 负数表示
- 用于 DBC 发送面板的字节 ↔ 信号同步

### 缓存机制
- 信号值缓存：按帧/信号名存储用户修改的值，避免被字节编辑覆盖
- 优先使用缓存值以保持用户意图
```