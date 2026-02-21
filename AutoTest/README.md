# AutoTest - 自动化测试目录

本目录包含了串口示波器项目(serial_scope_wpf)的所有自动化测试项目。

## 目录结构

```
AutoTest/
├── DispatcherTest/          # 线程安全测试（UI集合更新）
├── ReplayTimingTest/        # 回放时序测试（非UI）
├── ProtocolTest/           # 协议解析测试
├── RawSendTest/            # 原始发送功能测试
├── SendListTest/           # 发送列表功能完善测试
├── SimpleListSendTest/     # 简单列表发送测试
└── SendTest_Old.cs         # 旧版发送测试代码（已废弃）
```

## 测试项目说明

### DispatcherTest
测试UI线程安全问题，特别是串口连接状态变化时对ObservableCollection的更新。

### ReplayTimingTest
验证回放服务的时序稳定性（逐帧/步进/空档快进），不依赖UI。

### ProtocolTest
测试协议解析功能，包括数据帧解析、信号解码等。

### RawSendTest
测试原始发送功能，包括数据长度自动计算、顺序发送、并行发送等。

### SendListTest
专门测试发送列表的序号重新编号和并行发送功能完善。

### SimpleListSendTest
简单的列表发送功能验证测试。

## 运行测试

每个测试项目都可以独立运行：

```bash
cd AutoTest/[TestProjectName]
dotnet build
dotnet run
```

## 注意事项

- 所有测试项目都引用主项目 `serial_scope_wpf`
- 测试项目使用控制台输出，不依赖WPF UI
- 部分测试需要串口硬件支持，但大多数测试在无硬件环境下也能运行（模拟模式）