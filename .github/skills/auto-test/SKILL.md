---
name: auto-test
description: 处理自动化测试功能。当用户涉及单元测试、集成测试、自动化测试、测试用例编写时使用此技能。
---

# 技能：自动化测试

## 当前完成情况
- ✅ 回放时序自动化测试（无 UI 依赖）
- ✅ 连续回放 / 步进+空档 / 2分钟 16x 压测
- ✅ 自动化测试项目统一放在 AutoTest/ 目录

## 功能实现逻辑
- 使用控制台测试工程驱动 ReplayService
- 通过计数与时间窗口验证帧输出节拍
- 压测用长时长与高倍速验证稳定性

## 测试项目结构要求

### 重要：目录位置限制
- **必须放在 `AutoTest/` 目录下**，不能放在项目根目录同级
- **禁止** 在项目根目录创建测试项目
- **正确位置**：`SerialScope/AutoTest/`
- **错误位置**：`SerialScope/../AutoTest/` 或其他位置

### 目录结构
```
AutoTest/
├── README.md                   # 自动化测试说明文档
├── ProtocolParserTest.cs       # 协议解析测试（独立文件）
├── SendTest_Old.cs             # 旧版发送测试（独立文件）
├── BitFieldTest/               # 位域处理测试
├── Com15RunTest/               # COM15 运行测试
├── DataSentEventTest/          # 数据发送事件测试
├── DbcLoopSendTest/            # DBC 循环发送测试
├── DbcSendTest/                # DBC 发送测试
├── DispatcherTest/             # 调度器测试
├── ListOperationTest/          # 列表操作测试
├── MoveUpDownTest/             # 上移下移测试
├── ProtocolTest/               # 协议解析集成测试
├── RawSendTest/                # 原始发送测试
├── ReplayAnalysis/             # 回放分析测试
├── ReplayPerformanceTest/      # 回放性能测试
├── ReplayRun/                  # 回放运行测试
├── ReplayTimingTest/           # 回放时序测试
├── SendListDebugTest/          # 发送列表调试测试
├── SendListTest/               # 发送列表测试
├── SerialProtocolTest/         # 串口协议测试
├── SettingsTest/               # 设置测试
├── SimpleListSendTest/         # 简单列表发送测试
├── StatusBarTest/              # 状态栏测试
└── VirtualScrollingTest/       # 虚拟滚动测试
```

## 测试类型

### 1. 单元测试（Unit Tests）
- 测试单个方法、类、模块的功能
- 使用 Mock 对象隔离依赖
- 验证输入输出正确性

### 2. 集成测试（Integration Tests）
- 测试模块间的协作
- 验证数据流和接口调用
- 包括串口通信、协议解析等

### 3. 自动化测试（Automated Tests）
- 模拟用户操作流程
- 验证完整功能链路
- 包括UI自动化和端到端测试

## 测试编写规范

### 测试方法命名
```csharp
[TestMethod]
public void MethodName_Condition_ExpectedResult()
{
    // Arrange - 准备测试数据
    // Act - 执行被测方法
    // Assert - 验证结果
}
```

### 示例：串口服务测试
```csharp
[TestClass]
public class SerialServiceTests
{
    private Mock<ISerialPort> _mockSerialPort;
    private SerialService _serialService;

    [TestInitialize]
    public void Setup()
    {
        _mockSerialPort = new Mock<ISerialPort>();
        _serialService = new SerialService(_mockSerialPort.Object);
    }

    [TestMethod]
    public void Connect_ValidPortName_ReturnsTrue()
    {
        // Arrange
        _mockSerialPort.Setup(p => p.Open()).Returns(true);

        // Act
        var result = _serialService.Connect("COM3", 115200);

        // Assert
        Assert.IsTrue(result);
        _mockSerialPort.Verify(p => p.Open(), Times.Once);
    }

    [TestMethod]
    public void SendData_NullData_ThrowsArgumentNullException()
    {
        // Act & Assert
        Assert.ThrowsException<ArgumentNullException>(() =>
            _serialService.SendData(null));
    }
}
```

### 示例：协议解析测试
```csharp
[TestClass]
public class ProtocolParserTests
{
    private ProtocolParser _parser;

    [TestInitialize]
    public void Setup()
    {
        _parser = new ProtocolParser();
    }

    [TestMethod]
    public void ParseFrame_ValidBleStatusFrame_ReturnsCorrectFrame()
    {
        // Arrange
        byte[] data = new byte[] { 0xAA, 0x55, 0x03, 0x12, 0x34, 0x56, 0x78, 0x9A };

        // Act
        var frame = _parser.ParseFrame(data);

        // Assert
        Assert.AreEqual(0x03, frame.FrameId);
        Assert.AreEqual("BLE_Status", frame.FrameName);
        Assert.IsTrue(frame.IsValid);
    }
}
```

## 测试运行

### 命令行运行
```bash
# 运行所有测试
dotnet test

# 运行特定测试项目
dotnet test AutoTest/ProtocolTest/ProtocolTest.csproj

# 运行带覆盖率的测试
dotnet test --collect:"XPlat Code Coverage"
```

### Visual Studio 中运行
- 在测试资源管理器中查看所有测试
- 右键运行单个测试或整个测试类
- 查看测试结果和覆盖率报告

## 测试覆盖率要求

### 最低覆盖率标准
- **行覆盖率**：≥ 70%
- **分支覆盖率**：≥ 65%
- **方法覆盖率**：≥ 80%

### 重点覆盖模块
- 串口通信服务
- 协议解析器
- 信号解码器
- 数据验证逻辑
- 错误处理路径

## Mock 和依赖注入

### 使用 Moq 进行模拟
```csharp
// 安装 Moq
dotnet add package Moq

// 使用示例
var mockService = new Mock<IMyService>();
mockService.Setup(s => s.GetData()).Returns("test data");

var myClass = new MyClass(mockService.Object);
```

### 依赖注入容器测试
```csharp
[TestMethod]
public void DIContainer_ResolvesAllServices_NoExceptions()
{
    // Arrange
    var services = new ServiceCollection();
    services.AddTransient<ISerialService, SerialService>();
    services.AddTransient<IProtocolParser, ProtocolParser>();
    // ... 添加所有服务

    // Act
    var provider = services.BuildServiceProvider();

    // Assert - 验证所有服务都能解析
    var serialService = provider.GetService<ISerialService>();
    var protocolParser = provider.GetService<IProtocolParser>();
    Assert.IsNotNull(serialService);
    Assert.IsNotNull(protocolParser);
}
```

## 持续集成

### GitHub Actions 配置
```yaml
name: Tests
on: [push, pull_request]
jobs:
  test:
    runs-on: windows-latest
    steps:
    - uses: actions/checkout@v3
    - name: Setup .NET
      uses: actions/setup-dotnet@v3
      with:
        dotnet-version: 8.0.x
    - name: Run tests
      run: dotnet test --verbosity normal
    - name: Upload coverage
      uses: codecov/codecov-action@v3
```

## 测试数据管理

### 测试数据文件
- 存放在 `AutoTest/TestData/` 目录
- 包括示例日志文件、DBC文件、协议定义等
- 使用相对路径引用测试数据

### 数据驱动测试
```csharp
[DataTestMethod]
[DataRow("COM1", 9600)]
[DataRow("COM2", 115200)]
[DataRow("COM3", 921600)]
public void Connect_DifferentPorts_Succeeds(string portName, int baudRate)
{
    // 测试不同串口配置
}
```

## 最近测试需求（位域处理与缓存）

### 位域读写测试
- 新增单元测试：`BitFieldHelperTests`
  - 测试 `ExtractUnsignedValue` 和 `SetUnsignedValue` 的 Intel/Motorola 大小端
  - 测试有符号/无符号值，包括 two's complement 负数
  - 覆盖位长 1-64 位，跨字节边界

### 信号缓存测试
- 集成测试：DBC 发送面板的缓存行为
  - 测试用户修改信号后，切换帧再切回是否保留值
  - 测试字节编辑是否覆盖缓存信号（应不覆盖）
  - 测试清除缓存后字节驱动恢复

### 字节同步测试
- 测试 `ByteItemViewModel` 的单字节编辑写回
- 测试 DLC 填充 "00" 的行为
```