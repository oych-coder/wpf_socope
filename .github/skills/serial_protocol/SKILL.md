---
name: serial-protocol
description: 解析串口通信协议帧和信号字段。当用户涉及协议格式、帧解析、信号定义、字段提取、数据格式时使用此技能。
---

# 技能：串口协议与信号解析

## 当前完成情况
- ✅ 串口帧解析与校验
- ✅ DBC/字段解码与信号映射
- ✅ 信号最小/最大值优先使用 DBC 定义
- ✅ 帧同步器（FrameSynchronizer）组包
- ✅ 信号映射服务（SignalMappingService）驱动 Plot/Trace 显示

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