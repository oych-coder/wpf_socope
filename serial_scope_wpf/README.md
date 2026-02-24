# 串口示波器

## 概述

这是一个WPF串口示波器应用，支持实时数据显示和波形显示。

## 功能特性

- 实时串口数据采集和显示
- 多通道波形显示
- 时间轴智能显示（详见 .github/SKILL.md）
- 数据回放和分析

## 技术栈

- 语言：C# (.NET 8)
- 框架：WPF + CommunityToolkit.Mvvm
- 绘图：WPF DrawingContext 自绘（FrameworkElement.OnRender）

## 项目结构

```
SerialScope/
├── Controls/
│   └── MultiChannelPlotControl.cs    # 时间轴实现的核心控件
├── Models/
├── ViewModels/
├── Views/
└── Services/
```

## 开发原则

1. MVVM 严格分离，ViewModel 不引用 View
2. 依赖注入管理所有服务
3. 异步操作使用 async/await
4. 串口数据接收在后台线程，UI 更新通过 Dispatcher
5. 所有通信操作必须有超时和异常处理
6. 日志必须覆盖关键路径
7. 代码必须有中文注释说明意图

## 详细规则

时间轴显示的完整规则请参考 [.github/skills/signal-plot/SKILL.md](.github/skills/signal-plot/SKILL.md)


待完善:曲线的缩放，新增dbc的发送帧，plot绘图参考scatchart的机制优化；
    借鉴 SciChart 的 LOD + 重采样 + FIFO 方式
    
### 1) 数据层：引入 **FIFO + 多分辨率缓存（LOD）**
当前大概率是“单一 RingBuffer + 全量绘制”。要改为 SciChart 风格，需要：
- **按通道维护 FIFO 数据缓存**
  - 固定长度（如 1M 点/通道），超出则自动丢弃最旧点
- **增加 LOD 缓存层**
  - 每个通道增加多级 LOD（例如 1x / 2x / 4x / 8x …）
  - LOD 缓存是“按块重采样”后的结果

### 2) 重采样策略：按视口宽度动态采样
SciChart 核心逻辑：**绘制像素列数 <= 屏幕宽度**
- 根据 **当前 X 轴显示范围** + **控件宽度** => 计算需要的点数
- 如果实际点数过多 => 使用 **下采样（min/max 或 avg）**
- 选择合适 LOD（例如一列像素对应一个 LOD 的 bucket）

### 3) 绘制层：只绘制当前视口 + 采样点
目前可能是绘制全部历史数据，改造为：
- `OnRender` 中只取 **当前视口范围数据**
- 数据来源改为 **LOD + Resample 输出**
- 点数控制在视口宽度附近（如 1-2 倍）

### 4) 坐标轴与缩放逻辑
LOD 重采样依赖 X 轴范围，必须保证：
- 当前 X 轴范围 (XMin/XMax) 可被快速计算
- 缩放/拖拽时触发重新采样

### 5) 数据输入流：增量刷新 + 非阻塞
为了保持 UI 流畅：
- 新增后台采样缓存更新（与 UI 解耦）
- UI 线程只取当前 LOD 缓存


## ✅ 实施顺序建议（最小可运行）

1. **先做 FIFO + 视口截取**（不做 LOD）
2. 再加 **按视口重采样**
3. 最后补 **多级 LOD 缓存**


## ✅ 需要确认的问题（仅讨论）
如果你要继续推进，需要确认以下策略：

1. **重采样算法**：Min/Max 还是 Avg？
2. **LOD 级别**：按 2 倍递增？还是按固定点数？
3. **FIFO 长度**：每通道最大点数是多少？
4. **X 轴时间单位**：是采样 index 还是时间戳？


## 待追加
1.trace新增id过滤功能；trace的日期默认宽度加宽；
2.上位机存在丢帧的问题，可能是串口数据组包问题；
3.trace报文褪色功能要加上，精确到报文的字节；
