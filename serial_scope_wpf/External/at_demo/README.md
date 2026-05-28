# AT 指令协议示例配置

## 说明
此目录为 AT 指令协议的示例配置，通过上位机的"选择配置文件目录"功能切换到此目录即可启用 AT 模式。

## 协议类型
`protocol.yaml` 中 `protocol_type: at` 决定串口以 **\r\n 行结束符** 分帧（而非 55 AA 二进制帧头）。

## 支持的 AT 上报格式

### 1. 传感器数据上报
```
+TEMP:25.3,65.2\r\n     → device_temp=25.3°C, device_humidity=65.2%
+RSSI:-67\r\n            → wifi_rssi=-67dBm
+BATT:3750,85\r\n        → battery_voltage=3.75V (factor=0.001), battery_percent=85%
```

### 2. WebSocket 数据上报
```
+WS_DATA:0,4,test\r\n   → ws_conn_id=0, ws_data_len=4, ws_payload=test
```

### 3. BLE 连接上报
```
+BLECONN:0,"24:0a:c4:d6:e4:46"\r\n  → ble_conn_index=0, ble_remote_addr=24:0a:c4:d6:e4:46
```

### 4. 广播数据查询
```
+ADV_DATA:020A0607FF\r\n → adv_hex_data=020A0607FF
```

## signal_mappings.json 格式
AT 模式的映射使用 `cmdName`（字符串）而非 `cmd`（字节值），字段使用 `paramIndex`（逗号分隔参数的索引）而非 `offsetByte`（字节偏移）。

## 日志格式
AT 模式的日志保存为文本行格式，与回放兼容：
```
2026-03-30 15:42:35.216 - RX +TEMP:25.3,65.2
2026-03-30 15:42:35.316 - RX +RSSI:-67
```
