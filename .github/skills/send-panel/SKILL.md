---
name: send-panel
description: 处理数据发送功能。当用户涉及发送数据、DBC发送、普通发送、周期发送时使用此技能。
---

# 技能：发送面板

## 当前完成情况
- ✅ DBC 类发送（信号编码、发送列表、循环发送）
- ✅ 原始发送（HEX/ASCII、发送历史、循环发送）
- ✅ 字节编辑与信号同步逻辑
- ✅ 发送列表配置持久化（SendListConfigService）
- ✅ 内存泄漏修复（事件订阅/取消订阅配对）
- ✅ 资源清理（Dispose 模式完善）
- ✅ 模式切换停止发送（StopAllSending，切换到回放/双串口模式时自动停止）
- ✅ Tab 可见性控制（IsSendEnabled/IsReplayEnabled 按模式控制）
- ✅ 周期发送按帧独立并行，使用每帧 PeriodMs 并在每次发送前实时取值

## 功能实现逻辑
- DBC 模式：加载帧定义 → 信号编码 → 生成字节 → SerialService 发送
- Raw 模式：输入格式转换 → 发送 → 记录到 Trace
- 发送列表支持定时循环，支持启停控制

## 关键实现参数
- DBC 周期发送默认间隔：100ms（CyclicPeriodMs）
- Raw 发送默认间隔：0ms（SendInterval）
- 列表循环次数默认值：1（LoopCount）
- 发送并发互斥：SemaphoreSlim 防止列表发送与单项发送并发

## 两种发送模式

### 模式 1：类 DBC 发送（按帧定义发送）

#### 功能
- 从帧数据库（FrameDatabase）加载帧定义列表
- 用户选择帧后，显示该帧的所有信号字段
- 每个字段提供输入控件：
  - 数值字段：输入框（带范围验证）
  - 枚举字段：下拉选择框
  - Bit 字段：开关/复选框
- 用户修改信号值后，自动编码为帧数据
- 底部显示编码后的完整帧 Hex 预览

#### 编码流程（与解码相反）
```
用户输入物理值 → 反算原始值 → 按位填充 → 按大小端排列 → 加帧头校验 → 发送
反算：原始值 = (物理值 - Offset) / Factor
```

#### 发送方式
| 方式 | 说明 |
|------|------|
| 单次发送 | 点击一次发送一�� |
| 周期发送 | 设定周期（ms），自动重复发送 |
| 停止 | 停止周期发送 |

### 模式 2：普通发送（原始数据发送）

#### 功能
- 支持 ASCII 和 Hex 两种输入格式
- ASCII 模式：直接输入文本，如 `AT+CMD=1\r\n`
- Hex 模式：输入十六进制，如 `AA 55 03 01 02 03`
- 支持换行符选择：\r\n / \r / \n / 无
- 发送历史记录列表

#### 发送方式
| 方式 | 说明 |
|------|------|
| 单次发送 | 点击一次发送 |
| 周期发送 | 设定周期（ms），自动重复发送 |
| 停止 | 停止周期发送 |

## 发送数据流
```
DBC 发送：用户输入 → 编码 → SerialService.SendAsync(bytes)
普通发送：用户输入 → 格式转换 → SerialService.SendAsync(bytes)
         ↓
发送的数据同时记录到 Trace（方向=Tx）
```

## 最近更新（字节/信号同步重构）

### 字节编辑与信号同步
- 消息列表（DataGrid）支持单字节编辑，通过 `ByteItemViewModel` 集合驱动
- 编辑字节时，会触发信号列表的 RawHex/ActualValue 更新（除非信号被缓存）
- 信号缓存：按帧名缓存用户修改的信号值，优先使用缓存避免字节驱动覆盖

### 位域处理
- 支持 Intel/Motorola 大小端
- 支持有符号/无符号（two's complement）
- 位域读写函数：`ExtractUnsignedValue` / `SetUnsignedValue`

### UI 改进
- 消息列表单元格无边框显示
- DLC 长度自动填充 "00" 到新字节

## 模式切换与发送控制

### StopAllSending 机制
- 切换到回放模式或双串口模式时，自动调用 `SendReplayViewModel.StopAllSending()`
- `StopAllSending()` 级联调用 `DbcSendViewModel.StopListLoop()` + `RawSendViewModel.StopSending()`
- 确保所有循环发送立即停止，避免模式切换后残留发送任务

### Tab 可见性控制
```csharp
// SendReplayViewModel 属性
public bool IsSendEnabled { get; set; }    // 控制 DBC发送/普通发送 Tab 可见性
public bool IsReplayEnabled { get; set; }  // 控制 回放 Tab 可见性
```

| 模式 | IsSendEnabled | IsReplayEnabled | 面板状态 |
|------|--------------|-----------------|---------|
| 单串口(Serial) | ✅ true | ❌ false | Docked |
| 回放(Playback) | ❌ false | ✅ true | Docked |
| 双串口(DualMonitor) | ❌ false | ❌ false | Closed |

### 模式切换动作
- **→ 单串口**：恢复发送Tab + 切到DBC发送 + 恢复面板
- **→ 回放**：停止发送 + 隐藏发送Tab + 显示回放Tab + 恢复面板
- **→ 双串口**：停止发送 + 隐藏所有Tab + 关闭整个面板