# YAML协议定义系统使用指南

## 概述

本系统实现了一个基于YAML的串口协议定义和解析系统，支持：
- YAML格式协议定义文件
- 自动信号解码和编码
- 实时数据解析
- 类DBC发送功能

## YAML格式协议定义

### 文件结构
```yaml
version: "2.0"                    # 协议版本
name: "BLE设备监控协议"           # 协议名称
description: "BLE设备状态监控和传感器数据协议"  # 协议描述

nodes:                           # 节点定义（可选）
  master: "上位机"
  slave: "BLE设备"

# 帧协议定义 - 定义串口帧的边界和格式
protocol:
  format:
    header: [0x55, 0xAA]        # 帧头字节序列 (55 AA)
    length_field_offset: 0     # 长度字段偏移（从帧头后开始）
    length_field_size: 2       # 长度字段大小（2字节：length_L + length_H）
    length_includes_header: false  # 长度是否包含帧头
    length_includes_checksum: false # 长度是否包含校验和（校验和在最后）
    length_field_has_complement: true  # 长度字段是否有反码校验（~length_L + ~length_H）
    footer: []                  # 帧尾字节序列
    escape_char: null           # 转义字符
    escape_mask: null           # 转义掩码
    checksum_type: "modbus_crc16"  # 校验和类型: none, sum, modbus_crc16, crc8, crc16
    checksum_size: 2            # 校验和大小（字节）

  timing:
    inter_frame_timeout: 100    # 帧间超时（ms）
    response_timeout: 500       # 响应超时（ms）
    min_frame_interval: 10      # 最小帧间隔（ms）

frames:                          # 帧定义集合
  frame_name:                    # 帧名称（唯一标识符）
    id: 0x01                    # 帧ID（十六进制）
    dlc: 4                      # 数据长度
    name: "BLE心跳包"           # 显示名称
    description: "每秒发送一次，包含设备基本状态"  # 详细描述
    checksum: "sum"             # 校验类型: none, sum, crc8, crc16
    direction: "rx"             # 方向: tx(发送), rx(接收), both(双向)
    signals:                    # 信号定义集合
      signal_name:              # 信号名称（唯一标识符）
        name: "设备状态"        # 显示名称
        start_bit: 0           # 起始位
        length: 8              # 位长度
        endianness: "little"   # 字节序: little, big
        scale: 1.0             # 缩放因子
        offset: 0              # 偏移量
        min: 0                 # 最小值
        max: 255               # 最大值
        unit: ""               # 单位
        description: "设备状态码"  # 描述
        enum:                  # 枚举值（可选）
          0: "离线"
          1: "在线"
          2: "错误"
```

### 校验和类型
- `none`: 无校验
- `sum`: 简单累加和
- `crc8`: CRC8校验
- `crc16`: CRC16校验
- `modbus_crc16`: Modbus CRC16校验（多项式0xA001）

### 方向定义
- `tx`: 发送帧（上位机到下位机）
- `rx`: 接收帧（下位机到上位机）
- `both`: 双向帧

## YAML格式优势

### 1. **更好的可读性**
- 层级结构清晰，一目了然
- 支持注释，自我文档化
- 键值对格式直观易懂

### 2. **章节收缩功能**
- 大多数代码编辑器支持YAML的折叠/展开
- 可以按帧或信号组进行组织
- 便于在大协议文件中导航

### 3. **整体预览**
- 顶部显示版本、名称、描述
- 帧列表一目了然
- 每个信号的完整信息可见

### 4. **更好的维护性**
- 结构化数据，易于程序处理
- 支持枚举值定义
- 便于版本控制和差异比较

### 5. **编辑器支持**
- 大多数IDE都有YAML语法高亮
- 支持自动补全和验证
- 格式化工具丰富

## 使用示例

### 1. 加载YAML协议定义
```csharp
var parser = new ProtocolParser();
await parser.LoadProtocolDefinitionAsync("protocol.yaml");
```

### 2. 解析接收数据
```csharp
byte[] receivedData = new byte[] { 0x01, 0x01, 0x50, 0xCE, 0x82 };
var frame = parser.ParseFrame(receivedData);

if (frame != null)
{
    DebugLog.WriteLine($"帧: {frame.FrameName}");
    foreach (var signal in frame.Signals)
    {
        DebugLog.WriteLine($"{signal.Name}: {signal.PhysicalValue:F2} {signal.Unit}");
        if (!string.IsNullOrEmpty(signal.EnumDescription))
        {
            DebugLog.WriteLine($"  枚举: {signal.EnumDescription}");
        }
    }
}
```

### 3. 发送DBC帧
```csharp
var sender = new DbcSender(serialService);
var frameDef = parser.GetFrameDefinition(0x01);

var signalValues = new Dictionary<string, double>
{
    ["device_status"] = 1,
    ["battery_level"] = 85.5,
    ["rssi"] = -45,
    ["temperature"] = 25.0
};

await sender.SendFrameAsync(frameDef, signalValues);
```

## 帧格式详解

### 标准帧格式
系统支持灵活的帧格式配置，以下是当前配置的帧格式说明：

```
帧结构: 55 AA length_L length_H ~length_L ~length_H cmd data... crc16_l crc16_h
```

#### 字段说明
- **帧头 (Header)**: `55 AA` (2字节) - 固定帧起始标识
- **长度字段 (Length)**: `length_L length_H` (2字节) - 数据长度（cmd + data）
- **反码校验 (Complement)**: `~length_L ~length_H` (2字节) - 长度字段的反码，用于校验
- **命令码 (Command)**: `cmd` (1字节) - 指令标识
- **数据 (Data)**: `data...` (N字节) - 指令参数数据
- **校验和 (Checksum)**: `crc16_l crc16_h` (2字节) - Modbus CRC16校验

#### 长度计算
- `length = length_L + length_H * 256`
- 长度字段只包含 `cmd + data` 的长度
- 校验和不包含在长度字段中

#### 校验规则
1. **反码校验**: `~length_L == 帧[4]`, `~length_H == 帧[5]`
2. **CRC16校验**: 对 `length_L + length_H + ~length_L + ~length_H + cmd + data...` 计算Modbus CRC16

### 配置参数说明
- `length_field_has_complement: true` - 启用长度字段反码校验
- `checksum_type: "modbus_crc16"` - 使用Modbus CRC16算法
- `length_includes_checksum: false` - 长度字段不包含校验和

## 最佳实践

1. **使用有意义的名称**: 帧和信号名称使用snake_case，便于阅读
2. **添加详细描述**: 为每个帧和信号添加中文描述
3. **定义枚举值**: 对于状态码等离散值，定义枚举映射
4. **合理分组**: 相关信号放在同一个帧中
5. **版本控制**: 协议文件纳入版本控制系统
6. **文档同步**: YAML本身就是文档，减少维护成本

## 扩展功能

- **多协议支持**: 一个文件中可定义多个协议
- **条件编译**: 支持不同配置的协议变体
- **继承机制**: 子帧可以继承父帧的属性
- **验证规则**: 自定义信号值的验证规则

YAML格式让协议定义更加现代化、易于维护，是推荐的协议定义格式！