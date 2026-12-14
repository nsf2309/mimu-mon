# mimu-mon API 契约

两端（Windows / macOS）必须返回相同字段名与单位。默认监听 `0.0.0.0:18888`。无身份验证。

## 端点

| 方法 | 路径 | 说明 |
|------|------|------|
| `GET` | `/api/v1/health` | 存活探测 |
| `GET` | `/api/v1/stats` | 完整指标快照 |
| `OPTIONS` | `*` | CORS 预检 |

### CORS

所有响应包含：

- `Access-Control-Allow-Origin: *`
- `Access-Control-Allow-Methods: GET, OPTIONS`
- `Access-Control-Allow-Headers: *`

### `GET /api/v1/health`

```json
{
  "ok": true,
  "version": "1.0.0"
}
```

- 不触发指标重采样。
- 可不做严格限流（或使用更宽松桶）。

### `GET /api/v1/stats`

单位：**字节**、**百分比（0–100）**、**每秒字节**。不可用字段为 `null`。

```json
{
  "ts": 1710000000123,
  "host": {
    "name": "DESKTOP-A",
    "os": "windows",
    "arch": "x64"
  },
  "cpu": {
    "usagePercent": 23.5,
    "coresLogical": 16,
    "coresPhysical": 8
  },
  "memory": {
    "totalBytes": 34359738368,
    "usedBytes": 18000000000,
    "availableBytes": 16000000000,
    "usagePercent": 52.4
  },
  "swap": {
    "totalBytes": 8589934592,
    "usedBytes": 104857600,
    "usagePercent": 1.2
  },
  "gpu": [
    {
      "name": "NVIDIA GeForce RTX 4070",
      "usagePercent": null,
      "vramTotalBytes": 12884901888,
      "vramUsedBytes": null
    }
  ],
  "disks": [
    {
      "name": "C:\\",
      "totalBytes": 512000000000,
      "usedBytes": 200000000000,
      "usagePercent": 39.1,
      "bytesReadPerSec": 1500000,
      "bytesWritePerSec": 420000
    }
  ],
  "network": {
    "bytesRecvPerSec": 120000,
    "bytesSentPerSec": 45000,
    "interfaces": [
      {
        "name": "Ethernet",
        "bytesRecvPerSec": 120000,
        "bytesSentPerSec": 45000
      }
    ]
  }
}
```

字段说明：

| 字段 | 类型 | 说明 |
|------|------|------|
| `ts` | number | Unix 毫秒时间戳（采样时刻） |
| `host.os` | string | `windows` 或 `macos` |
| `host.arch` | string | 如 `x64` / `arm64` |
| `gpu` | array | 尽力而为；无适配器时可为 `[]`；**独显优先排序**（`gpu[0]` 一般为主要 GPU） |
| `gpu[].usagePercent` / `vramUsedBytes` | number\|null | Windows：NVIDIA 经 NVML，其它尽量走性能计数器；macOS：IOAccelerator `Device Utilization %` + 统一内存占用（`Alloc system memory` / `In use system memory`），`vramTotalBytes` 为 Metal `recommendedMaxWorkingSetSize` |
| `disks` | array | 固定盘 / 本地卷；排除伪文件系统 |
| `disks[].bytesReadPerSec` / `bytesWritePerSec` | number | 实时读写速率（字节/秒） |
| `network.interfaces` | array | 活跃非回环接口速率 |
| `network.bytesRecvPerSec` / `bytesSentPerSec` | number | 各接口合计 |

## 缓存

- 进程内持有最近一次完整 `/stats` 快照。
- 默认 TTL：**800ms**（`cacheTtlMs`）。
- TTL 内重复请求直接返回缓存 JSON，不重采样。

## 限流

- 按客户端 IP 令牌桶。
- 默认：`rateLimitPerSec = 5`，`rateLimitBurst = 10`。
- `/api/v1/stats` 超限：`429 Too Many Requests`，响应头 `Retry-After: 1`，body 可选 `{"error":"rate_limited"}`。
- `/api/v1/health` 不计入重采样；可豁免限流或单独宽松处理。

## 配置文件

```json
{
  "port": 18888,
  "bind": "0.0.0.0",
  "cacheTtlMs": 800,
  "rateLimitPerSec": 5,
  "rateLimitBurst": 10,
  "autoStart": true
}
```

| 平台 | 路径 |
|------|------|
| Windows | `%ProgramData%\mimu-mon\config.json` |
| macOS | `~/Library/Application Support/mimu-mon/config.json` |

- 改 `port` / `bind` 后必须重启服务监听。
- 设置应用负责写配置并触发服务重启 / 自启注册。

## 错误

| 状态码 | 场景 |
|--------|------|
| 200 | 成功 |
| 404 | 未知路径 |
| 405 | 方法不允许 |
| 429 | 限流 |
| 500 | 内部错误（极少；采样失败应尽量返回部分数据 + null） |
