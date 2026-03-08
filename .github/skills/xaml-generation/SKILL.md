---
name: xaml-generation
description: 生成串口分析上位机的 WPF XAML 界面代码。当用户要求生成界面、布局、页面、控件时使用此技能。
---

# 技能：WPF XAML 界面生成

## 主界面布局

```
┌─────────────────────────────────────────────────────────────┐
│ 工具栏（顶部）                                                │
│ [▶开始][⏸暂停] | Cascade|TileH|TileV|Maximize                │
│ | Plot|Trace|DBC|Raw|Replay|全部 | 设置                      │
│                                      串口:[COM▼] 波特率:[115200▼]│
├─────────────────────────────────────────────────────────────┤
│ MDI 容器（Canvas）                                            │
│                                                              │
│ 5个 MDI 子窗口，可自由拖拽移动 + 8方向缩放                     │
│ 每个子窗口标题栏：图标+标题 + 最小化+最大化/还原+关闭           │
│                                                              │
│  ┌── Plot ────────────── _ □ X ──┐                           │
│  │ ┌信号列表┐  波形区             │                           │
│  │ │CheckBox│  ████████           │                           │
│  │ └────────┘  ████████    ┌── Trace ──────── _ □ X ──┐     │
│  │                         │ 帧列表表格               │      │
│  └─────────────────────────│ 时间|帧ID|数据...        │      │
│                            │                          │      │
│                            └──────────────────────────┘      │
│                                                              │
│ 布局模式（排列所有可见子窗口）：                                │
│  - Cascade：层叠排列，每个偏移30px，标题栏可见                  │
│  - TileH：左右等分填满 Canvas                                  │
│  - TileV：上下等分填满 Canvas                                  │
│  - Maximize：活动子窗口最大化占满 Canvas                       │
│                                                              │
│ 子窗口操作：                                                  │
│  - 拖拽标题栏移动子窗口位置                                    │
│  - 拖拽边框/角落调整子窗口大小（8方向）                        │
│  - 最小化：折叠为仅显示标题栏（200x26px），                    │
│    排列在容器底部左侧，从左到右依次排列，                      │
│    间隔2px，超出容器宽度时上移一行                             │
│  - 还原：恢复最小化前的位置和大小                              │
│  - 最大化：占满 Canvas，不可拖拽/缩放                          │
│  - 关闭：隐藏子窗口，可通过工具栏重新打开                      │
│  - 双击标题栏：切换最大化/还原                                 │
│  - 点击子窗口：激活置顶 + 标题栏高亮                           │
├─────────────────────────────────────────────────────────────┤
│ 状态栏                                                       │
│ 🔴未连接|接收:0|发送:0|错误:0|缓冲区:0%|速率:0KB/s|00:00:00    │
└─────────────────────────────────────────────────────────────┘
```

## 布局模式
- **Cascade**：子窗口层叠排列，每个偏移30px，标题栏可见（经典 MDI 默认模式）
- **Tile H**：所有可见子窗口左右等分填满容器
- **Tile V**：所有可见子窗口上下等分填满容器
- **Maximize**：活动子窗口最大化占满整个容器

## MDI 架构
```
MdiContainer (UserControl, Content=Canvas)
├── Panels: ObservableCollection<DockPanelViewModel>
├── LayoutMode: string (Cascade/TileH/TileV/Maximize)
├── ViewFactory: Func<string, FrameworkElement>
├── ArrangeChildren(): 按模式排列所有子窗口
├── ArrangeMinimizedWindows(): 将最小化窗口排列在容器底部左侧
│   - 从左到右排列，每个200px宽，间隔2px
│   - 超出容器宽度时上移一行继续排列
│   - 容器尺寸变化时自动重新排列
│
└── MdiChildWindow (ContentControl) × N
    ├── ControlTemplate: 标题栏(PART_TitleBar) + 内容区(PART_ContentBorder)
    ├── 标题栏按钮: PART_MinimizeButton, PART_MaximizeButton, PART_CloseButton
    ├── 拖拽移动: 标题栏 MouseLeftButtonDown + MouseMove
    ├── 8方向缩放: 边框检测 + CaptureMouse
    ├── 激活/置顶: Canvas.ZIndex + IsActiveChild
    ├── 最小化行为:
    │   - 保存当前位置(_restoreLeft/_restoreTop)和大小
    │   - 折叠内容区，仅保留标题栏(200x26px)
    │   - 通知父 MdiContainer 调用 ArrangeMinimizedWindows()
    │   - 还原时恢复保存的位置和大小
    └── 属性: Title, IconGlyph, IsMaximized, IsMinimized, IsActiveChild

DockPanelViewModel:
├── PanelId, Title, Icon
├── State: PanelState (Docked/Closed)
├── Content: object (子 ViewModel)
└── 命令: MinimizeCommand, RestoreCommand, MaximizeCommand, CloseCommand
```

## Trace 页面布局
```xml
<!-- 帧列表表格，类 CANoe Trace -->
<DataGrid VirtualizingStackPanel.IsVirtualizing="True"
          VirtualizingStackPanel.VirtualizationMode="Recycling">
  <DataGrid.Columns>
    <!-- 时间戳 | 串口通道号 | 帧ID | 帧名称 | 帧长度 | 收/发 | 帧内容 | 校验状态 -->
  </DataGrid.Columns>
</DataGrid>
```

## Plot 页面布局
```
┌──────────────┬────────────────────────────────────┐
│ 信号列表(左)  │ 波形区(右)                          │
│ 280px 可隐藏  │ ┌─────────────────────────────┐    │
│              │ │ 通道1 (独立Y轴)              │    │
│ ☑ 🔵 Signal1│ ├─────────────────────────────┤    │
│ ☑ 🔴 Signal2│ │ 通道2 (独立Y轴)              │    │
│ ☑ 🟢 Signal3│ ├─────────────────────────────┤    │
│              │ │ 通道3 (独立Y轴)              │    │
│ [右键添加信号]│ └──── X轴(时间) ─────────────┘    │
│              │ [柱状][列表][◁][◀][▶][▷][适配][光标] │
│              │ Y轴坐标叠加在右侧                   │
└──────────────┴────────────────────────────────────┘
```

## DBC 发送页面布局
```
┌────────────────────────────────────────────┐
│ 帧选择：[帧ID/帧名称 下拉选择▼]             │
├────────────────────────────────────────────┤
│ 信号列表：                                  │
│ | 信号名 | 物理值 | 单位 | 范围 | 输入框 |    │
│ | Speed  | 120   | km/h | 0~255| [____] |   │
│ | Status | ON    | -    | 枚举  | [ON▼]  |   │
├────────────────────────────────────────────┤
│ 发送预览（Hex）：AA 55 03 78 01 ...         │
│ [单次发送] [周期发送 ___ms] [停止]            │
└────────────────────────────────────────────┘
```

## 普通发送页面布局
```
┌────────────────────────────────────────────┐
│ 格式：○ ASCII  ○ Hex                       │
│ 输入框：[________________________]          │
│ [发送] [周期发送 ___ms] [停止]               │
├────────────────────────────────────────────┤
│ 发送历史列表                                │
│ | # | 时间 | 内容 | 长度 |                   │
└────────────────────────────────────────────┘
```

## 回放页面布局
```
┌────────────────────────────────────────────┐
│ 回放文件列表：                               │
│ | ☑ | 文件路径 | 起始时间 | 结束时间 | 时长 |  │
│ | ☑ | log1.slog | 08:30:00 | 09:15:00 | 45min│
│ | ☑ | log2.slog | 09:20:00 | 10:05:00 | 45min│
│ [添加文件] [删除选中] [上移] [下移] [清空]     │
├────────────────────────────────────────────┤
│ 回放控制：                                   │
│ 速度：[0.5x] [1x] [2x] [4x] [8x]           │
│ 进度条：[====>                    ]          │
│ 当前时间：08:35:12 / 09:15:00                │
│ [▶开始] [⏸暂停] [⏹停止]                     │
└────────────────────────────────────────────┘
```

## 状态栏规则
- 串口状态区域受 `IsSerialStatusVisible` 控制（回放模式隐藏）
- 单串口模式：`串口: ● 状态文本` + 接收/发送计数
- 双串口模式：`CH1: ● 状态 | CH2: ● 状态` + CH1接收/CH2接收计数
- 指示灯颜色：灰色(Gray)=未连接，绿色(Green)=已连接，红色(Red)=异常
- 错误计数：受 `IsSerialStatusVisible` 控制
- 右侧：版本信息 + StatusMessage（蓝色，右对齐）
- 连接状态统一显示：`ConnectionDisplayText`（CH1/单串口）、`ConnectionDisplayText2`（CH2）
- 模式标签动态：`PortLabel` 属性（"串口:" 或 "CH1:"）

### 状态栏模式对照
| 元素 | 单串口(Serial) | 回放(Playback) | 双串口(DualMonitor) |
|------|---------------|---------------|-------------------|
| 串口状态 | ✅ "串口: ●" | ❌ 隐藏 | ✅ "CH1: ● \| CH2: ●" |
| 接收/发送计数 | ✅ 接收+发送 | ❌ 隐藏 | ✅ CH1接收+CH2接收 |
| 错误计数 | ✅ | ❌ 隐藏 | ✅ |
| 版本号 | ✅ | ✅ | ✅ |
| StatusMessage | ✅ | ✅ | ✅ |

### 串口配置区域
- 受 `IsSerialConfigVisible` 控制（回放模式隐藏）
- 单串口：一组 COM口+波特率 选择
- 双串口：两组 COM口 选择（CH1+CH2）+ 共用波特率

## 通用 XAML 规范
- 按钮样式统一 ToolIconButton（26x26，图标 14px）
- 绑定：{Binding PropertyName}，命令：{Binding XxxCommand}
- DataGrid 必须启用虚拟化
- 每个视图必须配对输出 ViewModel 骨架代码