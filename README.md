# SerialScope - 串口数据分析上位机

类似 CANoe / CANalyzer 的串口版数据分析工具,基于 WPF (.NET 8) 开发。支持实时串口采集、波形显示、Trace 记录、数据回放和报文发送,并支持 DBC、ASCII、Hex 与 AT 指令等多种协议格式。

## 功能特性

- **串口通信**:连接/断开、收发数据、错误处理(致命错误自动断开并提示)
- **双串口监控模式**:CH1 + CH2 同时监听,只收不发,独立连接与错误处理
- **协议解析**:DBC 文件、ASCII 指令、Hex 十六进制、AT 指令(`+CMD:params`,按 `\r\n` 分帧)
- **Plot 波形显示**:多通道曲线,单/差分光标测量,Y 轴拖拽缩放平移,区域比例可拖拽调节
- **Trace 视图**:高亮着色、相对/绝对时间切换
- **数据回放**:加载日志文件、进度控制、速度调节、暂停/恢复
- **发送面板**:DBC 信号编码发送、HEX/ASCII 普通发送、发送列表管理与循环发送
- **日志保存**:实时保存与手动保存 Trace 日志;串口原始数据日志(异步写入)

## 技术栈

| 项目 | 说明 |
| --- | --- |
| 语言 / 运行时 | C# / .NET 8 |
| UI 框架 | WPF + CommunityToolkit.Mvvm |
| 依赖注入 | Microsoft.Extensions.DependencyInjection |
| 绘图 | WPF `DrawingContext` 自绘(`FrameworkElement.OnRender`,零第三方依赖) |
| 串口 | System.IO.Ports |

## 目录结构

```
serial_scope/
├── serial_scope_wpf/     # 主程序(WPF 上位机)
├── AutoTest/             # 自动化测试项目(协议解析、发送测试等)
├── flush_serial_test/    # 串口缓冲区刷新测试小工具
├── WpfApp_audio_plot/    # 音频波形绘制实验
├── Controls/ Helpers/    # 公共控件与辅助类
└── .github/              # Copilot 开发规范与技能说明
```

## 快速开始

环境要求:Windows、[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)。

```powershell
git clone <repo-url>
cd serial_scope\serial_scope_wpf
dotnet build
dotnet run
```

使用步骤:选择 COM 口与波特率 → 连接 → 发送/接收数据 → 在 Trace 与 Plot 中查看解析结果。

## 开发状态

已完成:UI 骨架、串口连接、协议解析、信号解码与波形显示、数据回放、发送面板、双串口监控、AT 指令支持。

待完成:多文件连续回放、自动化测试完善。

## 许可证

暂未指定。
