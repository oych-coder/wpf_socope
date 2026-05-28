------

name: trace-viewna## 当前完成情况## 当前完成情况

version: 1.3- ✅ Trace 高亮褪色效果（逐字节、仅新数据更新）

lastUpdated: 2026-02-12- ✅ 帧ID过滤输入（支持多ID逗号分隔）

description: 处理 Trace 实时数据显示功能。当用户涉及 Trace 表格、数据高亮、褪色、时间戳显示时使用此技能。- ✅ 相对/绝对时间显示切换

---- ✅ 自动滚动与手动暂停联动

- ✅ DataGrid 虚拟化 + Trace 列表上限裁剪

# 技能：Trace 实时显示（类 CANoe Trace）- ✅ 实时列 + 回放日志时间列（双时间视角）

- ✅ Trace 保存/导出功能已移除（当前仅内存展示）

## 当前完成情况- ✅ 褪色逻辑改为"新数据到来才更新"，无新数据不变化

- ✅ Trace 高亮褪色效果（逐字节、仅新数据更新）- ✅ 双串口模式支持（"方向"列动态切换为"通道"列，显示 CH1/CH2）ce 高亮褪色效果（逐字节、仅新数据更新）

- ✅ 帧ID过滤输入（支持多ID逗号分隔）- ✅ 帧ID过滤输入（支持多ID逗号分隔，实时过滤 VirtualLogList）

- ✅ 相对/绝对时间显示切换- ✅ 相对/绝对时间显示切换（动态切换不重写临时文件）

- ✅ 自动滚动与手动暂停联动- ✅ 自动滚动与手动暂停联动

- ✅ DataGrid 虚拟化 + Trace 列表上限裁剪- ✅ VirtualLogList 虚拟化（IList + INotifyCollectionChanged，临时文件 + 行偏移索引）

- ✅ 实时列 + 回放日志时间列（双时间视角）- ✅ 实时列 + 回放日志时间列（双时间视角）

- ✅ Trace 保存/导出功能已移除（当前仅内存展示）- ✅ 褪色逻辑改为"新数据到来才更新"，无新数据不变化

- ✅ 褪色逻辑改为"新数据到来才更新"，无新数据不变化- ✅ 帧ID过滤时自动重算 TimeDelta（过滤后的相对时间差）

- ✅ 双串口模式支持（"方向"列动态切换为"通道"列，显示 CH1/CH2）- ✅ 大文件高性能（1M帧/30s回放稳定）-view

- ✅ 帧ID过滤时自动重算 TimeDelta（过滤后的相对时间差）description: 处理 Trace 实时数据显示功能。当用户涉及 Trace 表格、数据高亮、褪色、时间戳显示时使用此技能。

- ✅ VirtualLogList 虚拟化（IList + INotifyCollectionChanged，临时文件 + 行偏移索引）---

- ✅ 大文件高性能（1M帧/30s回放稳定）

- ✅ AT 文本帧 Trace 显示（FrameId 显示 "AT:CMD_NAME"，Data 列显示原始 AT 文本行，Length 显示参数个数）# 技能：Trace 实时显示（类 CANoe Trace）



## 功能实现逻辑## 当前完成情况

- VirtualLogList 实现 IList + INotifyCollectionChanged，数据存储在临时文件中- ✅ Trace 高亮褪色效果（逐字节、仅新数据更新）

- 临时文件格式：8个制表符分隔列（Index, TimeDelta, TimeStamp, FrameId, Direction, Length, Data, RawTimeSeconds）- ✅ 帧ID过滤输入（支持多ID逗号分隔）

- 行偏移索引 List<long> _lineOffsets 支持 O(1) 随机访问- ✅ 相对/绝对时间显示切换

- DataGrid 按需读取当前可视行，内存占用极低- ✅ 自动滚动与手动暂停联动

- 帧ID过滤通过 _filteredIndices 映射实现，不重写文件- ✅ DataGrid 虚拟化 + Trace 列表上限裁剪

- 时间格式切换通过读取第8列 RawTimeSeconds 动态格式化，无需重写- ✅ 实时列 + 回放日志时间列（双时间视角）

- 褪色逻辑：同帧ID新数据到来时逐字节对比，未变化字节按级别褪色- ✅ Trace 保存/导出功能已移除（当前仅内存展示）

- 全局暂停生效时直接丢弃新数据，保证 Trace 静止- ✅ 褪色逻辑改为“新数据到来才更新”，无新数据不变化

- 批量写入优化：每批最多2000行一次性写入，减少IO开销

## 功能实现逻辑

### AT 模式 Trace 显示- VirtualLogList 实现 IList + INotifyCollectionChanged，数据存储在临时文件中

- **FrameId**：显示为 `AT:CMD_NAME`（如 `AT:RSSI_DATA`），从 SerialFrame.AtCommand 字段获取- 临时文件格式：8个制表符分隔列（Index, TimeDelta, TimeStamp, FrameId, Direction, Length, Data, RawTimeSeconds）

- **Data**：显示原始 AT 文本行（如 `+RSSI_DATA:-45,12,3`），从 SerialFrame.AtRawLine 字段获取- 行偏移索引 List<long> _lineOffsets 支持 O(1) 随机访问

- **Length**：显示参数个数（如 AT 行 `+CMD:1,2,3` → Length = 3）- DataGrid 按需读取当前可视行，内存占用极低

- **校验状态**：AT 模式无校验，固定显示 ✅OK- 帧ID过滤通过 _filteredIndices 映射实现，不重写文件

- **方向**：与 Hex 模式一致，Rx/Tx 或 CH1/CH2- 时间格式切换通过读取第8列 RawTimeSeconds 动态格式化，无需重写

- 褪色逻辑：同帧ID新数据到来时逐字节对比，未变化字节按级别褪色

## 关键实现参数- 全局暂停生效时直接丢弃新数据，保证 Trace 静止

- Trace 数据存储：VirtualLogList（临时文件 + 行偏移索引，无条目上限）- 批量写入优化：每批最多2000行一次性写入，减少IO开销

- 批量写入上限：2000 行/批

- 高亮褪色定时器：100ms 间隔（当前停用）## 关键实现参数

- 相对时间格式：`0.000000`（秒，6位小数）- Trace 数据存储：VirtualLogList（临时文件 + 行偏移索引，无条目上限）

- 绝对时间格式：`yyyy-MM-dd HH:mm:ss.fff`- 批量写入上限：2000 行/批

- 临时文件列分隔符：制表符（\t）- 高亮褪色定时器：100ms 间隔（当前停用）

- 临时文件列数：8列（Index, TimeDelta, TimeStamp, FrameId, Direction, Length, Data, RawTimeSeconds）- 相对时间格式：`0.000000`（秒，6位小数）

- 绝对时间格式：`yyyy-MM-dd HH:mm:ss.fff`

## Trace 表格列定义- 临时文件列分隔符：制表符（\t）

- 临时文件列数：8列（Index, TimeDelta, TimeStamp, FrameId, Direction, Length, Data, RawTimeSeconds）

| 列 | 宽度 | 说明 |

|----|------|------|## Trace 表格列定义

| 实时 | 110px | 当前系统时间（HH:mm:ss:fff） |

| 回放日志时间 | 130px | 相对/绝对时间显示 || 列 | 宽度 | 说明 |

| 串口通道号 | 60px | COM1, COM2 等（单串口）/ CH1, CH2（双串口） ||----|------|------|

| 帧ID | 60px | Hex 模式：0x03, 0xFF；AT 模式：AT:CMD_NAME || 实时 | 110px | 当前系统时间（HH:mm:ss:fff） |

| 帧名称 | 120px | BLE_Status 等 || 回放日志时间 | 130px | 相对/绝对时间显示 |

| 帧长度 | 50px | Hex：字节数；AT：参数个数 || 串口通道号 | 60px | COM1, COM2 等（单串口）/ CH1, CH2（双串口） |

| 方向/通道 | 50px | 单串口: Rx（红色）/ Tx（蓝色）；双串口: CH1 / CH2 || 帧ID | 60px | 0x03, 0xFF 等 |

| 帧内容 | * | Hex 模式：Hex 数据（等宽字体 Consolas）；AT 模式：原始 AT 文本行 || 帧名称 | 120px | BLE_Status 等 |

| 校验状态 | 60px | ✅OK / ❌Error || 帧长度 | 50px | 字节数 |

| 方向/通道 | 50px | 单串口: Rx（红色）/ Tx（蓝色）；双串口: CH1 / CH2 |

## 时间戳格式| 帧内容 | * | Hex 数据，等宽字体 Consolas |

| 校验状态 | 60px | ✅OK / ❌Error |

### 相对时间模式（默认）

- 从开始采集/回放起的相对时间## 时间戳格式

- 格式：`0.000000`（秒，6位小数，微秒精度）

- 示例：0.000000, 0.125000, 1.500000### 相对时间模式（默认）

- 从开始采集/回放起的相对时间

### 绝对时间模式- 格式：`0.000000`（秒，6位小数，微秒精度）

- 实际时钟时间（年月日时分秒.毫秒）- 示例：0.000000, 0.125000, 1.500000

- 格式：`yyyy-MM-dd HH:mm:ss.fff`

- 示例：2024-01-01 16:17:31.568### 绝对时间模式

- 实际时钟时间（年月日时分秒.毫秒）

### 切换- 格式：`yyyy-MM-dd HH:mm:ss.fff`

- 工具栏时间切换按钮，在相对时间和绝对时间之间切换- 示例：2024-01-01 16:17:31.568

- 实时模式和回放模式都支持切换

- 切换时所有现有记录的时间显示立即更新### 切换

- 工具栏时间切换按钮，在相对时间和绝对时间之间切换

## 高亮变化效果（核心功能，类 CANoe）- 实时模式和回放模式都支持切换

- 切换时所有现有记录的时间显示立即更新

### 原理

当同一帧ID的新数据到来时，与上一次数据对比：## 高亮变化效果（核心功能，类 CANoe）

- **变化的字节**：亮度保持正常

- **未变化的字节**：按档位逐渐变灰（仅在新数据到来时推进）### 原理

当同一帧ID的新数据到来时，与上一次数据对比：

### 实现规则- **变化的字节**：亮度保持正常

```- **未变化的字节**：按档位逐渐变灰（仅在新数据到来时推进）

新数据到来

  ↓### 实现规则

对比每个字节与上次同帧ID的数据```

  ↓新数据到来

变化的字节 → 褪色等级=0（正常亮度）  ↓

未变化的字节 → 褪色等级+1（最多3）对比每个字节与上次同帧ID的数据

  ↓  ↓

渲染时按等级映射到灰度/透明度变化的字节 → 褪色等级=0（正常亮度）

```未变化的字节 → 褪色等级+1（最多3）

  ↓

### 颜色规则渲染时按等级映射到灰度/透明度

| 状态 | 说明 |```

|------|------|

| 等级0 | 正常亮度（未变灰） |### 颜色规则

| 等级1 | 轻微变灰 || 状态 | 说明 |

| 等级2 | 明显变灰 ||------|------|

| 等级3 | 接近背景色 || 等级0 | 正常亮度（未变灰） |

| 等级1 | 轻微变灰 |

### 性能要求| 等级2 | 明显变灰 |

- 高亮状态存储在 Dictionary<帧ID, byte[]> 中| 等级3 | 接近背景色 |

- 褪色动画使用独立定时器（100ms 间隔）

- 只更新可视区域内的行### 性能要求

- DataGrid 必须启用虚拟化- 高亮状态存储在 Dictionary<帧ID, byte[]> 中

- 褪色动画使用独立定时器（100ms 间隔）

## Trace 数据模型（VirtualLogList 临时文件行格式）- 只更新可视区域内的行

```- DataGrid 必须启用虚拟化

每行格式（制表符分隔）：

Index\tTimeDelta\tTimeStamp\tFrameId\tDirection\tLength\tData\tRawTimeSeconds## Trace 数据模型（VirtualLogList 临时文件行格式）

```

Hex 模式示例行：每行格式（制表符分隔）：

1\t0.125000\t2024-01-01 16:17:31.693\t0x03\tRx\t8\tAA 55 03 12 34 56 78 9A\t0.125000Index\tTimeDelta\tTimeStamp\tFrameId\tDirection\tLength\tData\tRawTimeSeconds



AT 模式示例行：示例行：

1\t0.125000\t2024-01-01 16:17:31.693\tAT:RSSI_DATA\tRx\t3\t+RSSI_DATA:-45,12,3\t0.1250001\t0.125000\t2024-01-01 16:17:31.693\t0x03\tRx\t8\tAA 55 03 12 34 56 78 9A\t0.125000



各列说明：各列说明：

- Index:           全局序号- Index:           全局序号

- TimeDelta:       相对时间差（秒，6位小数）- TimeDelta:       相对时间差（秒，6位小数）

- TimeStamp:       格式化时间字符串（当前时间格式）- TimeStamp:       格式化时间字符串（当前时间格式）

- FrameId:         Hex 模式：帧ID（如 "0x03"）；AT 模式："AT:CMD_NAME"- FrameId:         帧ID（如 "0x03"）

- Direction:       方向（Rx / Tx）或通道（CH1 / CH2）- Direction:       方向（Rx / Tx）

- Length:          Hex：数据长度；AT：参数个数- Length:          数据长度

- Data:            Hex：十六进制数据字符串（空格分隔）；AT：原始文本行- Data:            十六进制数据字符串（空格分隔）

- RawTimeSeconds:  原始时间戳秒数（用于动态时间格式切换）- RawTimeSeconds:  原始时间戳秒数（用于动态时间格式切换）

``````



### VirtualLogList 架构### VirtualLogList 架构

```csharp```csharp

// VirtualLogList 实现 IList + INotifyCollectionChanged// VirtualLogList 实现 IList + INotifyCollectionChanged

// 支持 DataGrid 虚拟化绑定，无需内存中保存全部数据// 支持 DataGrid 虚拟化绑定，无需内存中保存全部数据

public class VirtualLogList : IList, INotifyCollectionChangedpublic class VirtualLogList : IList, INotifyCollectionChanged

{{

    private readonly string _tempFilePath;     // 临时文件路径    private readonly string _tempFilePath;     // 临时文件路径

    private readonly List<long> _lineOffsets;   // 行偏移索引（O(1) 随机访问）    private readonly List<long> _lineOffsets;   // 行偏移索引（O(1) 随机访问）

    private List<int>? _filteredIndices;        // 过滤后的行索引映射    private List<int>? _filteredIndices;        // 过滤后的行索引映射

    private List<double>? _filteredTimeDeltas;  // 过滤后的时间差    private List<double>? _filteredTimeDeltas;  // 过滤后的时间差

    // ...    // ...

}}

``````



## 右键菜单## 右键菜单

| 菜单项 | 功能 || 菜单项 | 功能 |

|--------|------||--------|------|

| 复制行 | 复制整行数据到剪贴板 || 复制行 | 复制整行数据到剪贴板 |

| 复制帧内容 | 只复制 Hex 数据 || 复制帧内容 | 只复制 Hex 数据 |

| 切换时间格式 | 相对时间 ↔ 绝对时间 || 切换时间格式 | 相对时间 ↔ 绝对时间 |

| 过滤此帧ID | 只显示当前帧ID || 过滤此帧ID | 只显示当前帧ID |

| 取消过滤 | 显示所有帧 |

| 清空 | 清空所有记录 |## 双串口模式支持

| 导出 CSV | 规划中 |

### 方向/通道列动态切换

## 双串口模式支持- 列标题由 `MainViewModel.DirectionColumnHeader` 属性控制

- 单串口/回放模式：显示"方向"（Rx / Tx）

### 方向/通道列动态切换- 双串口模式：显示"通道"（CH1 / CH2）

- 列标题由 `MainViewModel.DirectionColumnHeader` 属性控制

- 单串口/回放模式：显示"方向"（Rx / Tx）### 数据来源

- 双串口模式：显示"通道"（CH1 / CH2）- 单串口模式：`OnDataReceived` → Direction = "Rx"，`OnDataSent` → Direction = "Tx"

- 双串口模式：`OnDataReceivedCH1` → Direction = "CH1"，`OnDataReceivedCH2` → Direction = "CH2"

### 数据来源- 回放模式：自动检测日志类型，CH1/CH2 日志还原通道标识，TX/RX 日志还原方向标识

- 单串口模式：`OnDataReceived` → Direction = "Rx"，`OnDataSent` → Direction = "Tx"| 取消过滤 | 显示所有帧 |

- 双串口模式：`OnDataReceivedCH1` → Direction = "CH1"，`OnDataReceivedCH2` → Direction = "CH2"| 清空 | 清空所有记录 |

- 回放模式：自动检测日志类型，CH1/CH2 日志还原通道标识，TX/RX 日志还原方向标识| 导出 CSV | 规划中 |



## 自动滚动## 自动滚动

- 默认开启：新数据到来时自动滚动到底部- 默认开启：新数据到来时自动滚动到底部

- 用户向上滚动后暂停自动滚动- 用户向上滚动后暂停自动滚动

- 滚动到底部后恢复自动滚动- 滚动到底部后恢复自动滚动

- 工具栏有"自动滚动"开关按钮- 工具栏有"自动滚动"开关按钮



## 全局暂停集成## 全局暂停集成

- Trace 数据受全局暂停控制（MainViewModel.IsPausedAll）- Trace 数据受全局暂停控制（MainViewModel.IsPausedAll）

- 当全局暂停激活时，新接收的数据被丢弃，不添加到Trace列表- 当全局暂停激活时，新接收的数据被丢弃，不添加到Trace列表

- 暂停期间界面保持静止，方便分析现有数据- 暂停期间界面保持静止，方便分析现有数据

- 恢复时继续显示新数据- 恢复时继续显示新数据
