---
name: replay
description: 处理串口数据回放功能。当用户涉及日志回放、日志文件格式、回放控制、多文件回放时使用此技能。
---

# 技能：数据回放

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
    public string FilePath { get; set; }           // 文件路径
    public string FileName { get; set; }           // 文件名
    public DateTime StartTime { get; set; }        // 起始时间（从文件头读取）
    public DateTime EndTime { get; set; }          // 结束时间（从最后一行计算）
    public TimeSpan Duration { get; set; }         // 时长
    public int FrameCount { get; set; }            // 总帧数
    public bool IsSelected { get; set; }           // 是否勾选参与回放
    public long FileSize { get; set; }             // 文件大小
}
```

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

### 播放控制
| 按钮 | 功能 |
|------|------|
| ▶ 开始 | 从当前位置开始回放 |
| ⏸ 暂停 | 暂停回放，保持当前位置 |
| ⏹ 停止 | 停止回放，回到起始位置 |

### 进度条
- 显示总时长和当前播放位置
- 支持拖拽跳转到指定位置
- 格式：`当前时间 / 总时长`（HH:mm:ss）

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

## 回放实现要点
- 使用高精度定时器（Stopwatch + Task.Delay）
- 预读取文件内容到内存，避免回放时磁盘 IO
- 大文件（>100MB）使用流式读取 + 分段缓存
- 暂停时保存当前文件索引和行号
- 停止时清空 Trace 和 Plot 数据
- 速度倍率通过调整定时器间隔实现：
  实际等待 = 时间差 / SpeedMultiplier

## 日志记录（实时模式自动保存）
- 实时采集时自动保存日志文件
- 文件名格式：`SerialScope_YYYYMMDD_HHmmss.slog`
- 保存路径：用户配置或默认 `./Logs/`
- 文件头写入当前时间、串口配置
- 每条记录实时追加写入