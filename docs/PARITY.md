# 功能对照

## 与 APRSlocus（Flutter）

| 能力 | APRSlocus | APRSlocus Station |
|---|---|---|
| APRS-IS | ✅ | ✅ TCP/TLS、服务端过滤、自动 passcode、重连 |
| TNC / KISS | ✅ 蓝牙 / 串口 | ✅ KISS TCP / 串口 |
| 声卡 AFSK | ✅ 1200 / HF300 | ✅ 原生 C#，48k 重采样、PTT、频谱 |
| Mic-E / 压缩 / 非压缩位置 | ✅ | ✅ |
| 气象 / 遥测 / 对象 / 第三方包 | ✅ | ✅ |
| 消息 / ACK | ✅ | ✅ 单聊、ACK、重发 |
| 群聊 | ✅ | —（本版本未实现 APRSlocus 群协议） |
| 地图 | ✅ 多国内底图 / 离线 | ✅ 高德 / 卫星 / OSM，瓦片缓存 |
| 官方符号 | ✅ 3571 PNG | ✅ 同一套官方 PNG |
| 台站轨迹 | ✅ | ✅ |
| SmartBeaconing | ✅ | ✅ |
| iGate | ✅ 双向 | ✅ RF→IS（可选） |
| Digipeater | — | ✅ WIDEn-N / 别名 / 显式呼号 |
| APRStt | — | ✅ DTMF 呼号 / B2、B3 位置 |
| 深色 / 白色主题 | 深色 / 自定义 | ✅ 深色 / 白色 |
| 多语言 | ✅ 6 种 | 中文界面 |
| Android 小组件 / 卫星 / 奖章 | ✅ | — |

## 与 Dire Wolf

| 能力 | Dire Wolf | APRSlocus Station |
|---|---|---|
| AFSK 1200 | ✅ 多 slicer | ✅ 单 slicer 原生实现 |
| HF 300 | ✅ | ✅ |
| 9600 G3RUH | ✅ | ✅ 通过外部 KISS TNC |
| FX.25 / IL2P | ✅ | ✅ 通过外部 KISS TNC |
| KISS TCP / 串口 | ✅ | ✅ 作为客户端 |
| AGWPE | ✅ | — |
| IGate | ✅ 双向 | ✅ RF→IS |
| Digipeater | ✅ | ✅ |
| APRStt / DTMF | ✅ | ✅ 子集 |
| 地图 / 台站 UI | — | ✅ |
| 消息 / 报文 / 设置 UI | — | ✅ |

本项目不包含 Dire Wolf 的代码或二进制，仅参考其公开的 DSP / 协议设计。
