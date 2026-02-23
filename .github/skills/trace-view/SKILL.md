---
name: trace-view
description: 处理 Trace 实时数据显示功能。当用户涉及 Trace 表格、数据高亮、褪色、时间戳显示时使用此技能。
---

# 技能：Trace 实时显示（类 CANoe Trace）

## 当前完成情况
- ✅ Trace 高亮褪色效果
- ✅ 相对/绝对时间显示切换
- ✅ 自动滚动与手动暂停联动
- ✅ DataGrid 虚拟化 + Trace 列表上限裁剪
- ✅ 实时列 + 回放日志时间列（双时间视角）
- ✅ Trace 保存/导出功能已移除（当前仅内存展示）
- ⚠️ 高亮褪色定时器为性能排查已临时关闭

## 功能实现逻辑
- TraceEntryViewModel 管理单行显示数据，更新由 Dispatcher 触发
- 高亮褪色通过定时器逐步降低透明度
- 时间格式切换后批量刷新现有记录
- 超过上限时批量移除旧记录，避免内存持续增长
- TraceEntryViewModel 使用对象池复用，减少高频回放/实时场景的 GC 压力
- 全局暂停生效时直接丢弃新数据，保证 Trace 静止
- 手动滚动后自动滚动停止，滚动到底部后恢复

## 关键实现参数
- Trace 最大条目数：5000
- 超限裁剪批量大小：200
- TraceEntry 对象池上限：5000
- 高亮褪色定时器：100ms 间隔（当前停用）
- 相对时间格式：`0.000000`（秒，6位小数）
- 绝对时间格式：`yyyy-MM-dd HH:mm:ss.fff`

## Trace 表格列定义

| 列 | 宽度 | 说明 |
|----|------|------|
| 实时 | 110px | 当前系统时间（HH:mm:ss:fff） |
| 回放日志时间 | 130px | 相对/绝对时间显示 |
| 串口通道号 | 60px | COM1, COM2 等 |
| 帧ID | 60px | 0x03, 0xFF 等 |
| 帧名称 | 120px | BLE_Status 等 |
| 帧长度 | 50px | 字节数 |
| 方向 | 50px | Rx（红色）/ Tx（蓝色） |
| 帧内容 | * | Hex 数据，等宽字体 Consolas |
| 校验状态 | 60px | ✅OK / ❌Error |

## 时间戳格式

### 相对时间模式（默认）
- 从开始采集/回放起的相对时间
- 格式：`0.000000`（秒，6位小数，微秒精度）
- 示例：0.000000, 0.125000, 1.500000

### 绝对时间模式
- 实际时钟时间（年月日时分秒.毫秒）
- 格式：`yyyy-MM-dd HH:mm:ss.fff`
- 示例：2024-01-01 16:17:31.568

### 切换
- 工具栏时间切换按钮，在相对时间和绝对时间之间切换
- 实时模式和回放模式都支持切换
- 切换时所有现有记录的时间显示立即更新

## 高亮变化效果（核心功能，类 CANoe）

### 原理
当同一帧ID的新数据到来时，与上一次数据对比：
- **变化的字节**：高亮显示（背景色突变）
- **未变化的字节**：逐渐褪色（从高亮色渐变回底色）

### 实现规则
```
新数据到来
  ↓
对比每个字节与上次同帧ID的数据
  ↓
变化的字节 → 设置高亮背景色（黄色 #FFFF00，透明度 1.0）
未变化的字节 → 保持当前透明度
  ↓
每 100ms 定时器
  ↓
所有高亮字节的透明度 -= 0.05
  ↓
透明度 <= 0 → 恢复默认底色
```

### 颜色规则
| 状态 | 背景色 | 说明 |
|------|--------|------|
| 刚变化 | #FFFF00 (不透明) | 黄色高亮 |
| 褪色中 | #FFFF00 (渐变透明) | 逐渐褪去 |
| 无变化 | 透明/底色 | 默认状态 |
| 校验错误行 | #FFCCCC | 浅红色背景 |

### 性能要求
- 高亮状态存储在 Dictionary<帧ID, byte[]> 中
- 褪色动画使用独立定时器（100ms 间隔）
- 只更新可视区域内的行
- DataGrid 必须启用虚拟化

## Trace 数据模型
```csharp
public class TraceRecord
{
    public int Index { get; set; }                 // 序号
    public double RelativeTime { get; set; }       // 相对时间（秒）
    public DateTime AbsoluteTime { get; set; }     // 绝对时间
    public byte FrameId { get; set; }              // 帧ID
    public string FrameName { get; set; }          // 帧名称
    public int Length { get; set; }                // 帧长度
    public string Direction { get; set; }          // Rx / Tx
    public byte[] RawData { get; set; }            // 原始数据
    public string DataHex { get; set; }            // 十六进制显示
    public bool ChecksumOk { get; set; }           // 校验状态
    public byte[] HighlightMask { get; set; }      // 每个字节的高亮状态
    public double[] HighlightOpacity { get; set; } // 每个字节的当前透明度
}
```

## 右键菜单
| 菜单项 | 功能 |
|--------|------|
| 复制行 | 复制整行数据到剪贴板 |
| 复制帧内容 | 只复制 Hex 数据 |
| 切换时间格式 | 相对时间 ↔ 绝对时间 |
| 过滤此帧ID | 只显示当前帧ID |
| 取消过滤 | 显示所有帧 |
| 清空 | 清空所有记录 |
| 导出 CSV | 规划中 |

## 自动滚动
- 默认开启：新数据到来时自动滚动到底部
- 用户向上滚动后暂停自动滚动
- 滚动到底部后恢复自动滚动
- 工具栏有"自动滚动"开关按钮

## 全局暂停集成
- Trace 数据受全局暂停控制（MainViewModel.IsPausedAll）
- 当全局暂停激活时，新接收的数据被丢弃，不添加到Trace列表
- 暂停期间界面保持静止，方便分析现有数据
- 恢复时继续显示新数据