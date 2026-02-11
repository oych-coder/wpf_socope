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
    Console.WriteLine($"帧: {frame.FrameName}");
    foreach (var signal in frame.Signals)
    {
        Console.WriteLine($"{signal.Name}: {signal.PhysicalValue:F2} {signal.Unit}");
        if (!string.IsNullOrEmpty(signal.EnumDescription))
        {
            Console.WriteLine($"  枚举: {signal.EnumDescription}");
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