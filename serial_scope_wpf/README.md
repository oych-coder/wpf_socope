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


待完善:存储的日志和显示在终端的日志，曲线的缩放，新增dbc的发送帧；
