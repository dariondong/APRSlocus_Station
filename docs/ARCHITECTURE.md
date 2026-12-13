# APRSlocus Station 架构

## 分层

```
┌──────────────────────────────────────────────────────────────┐
│ APRSlocus.Station (WPF)                                      │
│  MainWindow / MapPage / Stations / Messages / Packets /      │
│  Modem / Settings · ViewModels · WebView2 MapLibre · themes  │
└───────────────────────────┬──────────────────────────────────┘
                            │
┌───────────────────────────▼──────────────────────────────────┐
│ APRSlocus.Core (net8.0)                                      │
│                                                              │
│  Aprs        TNC2 解析、位置（压缩 / 非压缩 / Mic-E）、        │
│              消息 / ack、气象、遥测、对象、第三方包            │
│  Ax25        AX.25 UI、KISS 流式编解码、HDLC、CRC-16/X.25     │
│  Modem       AFSK1200 / HF300 调制解调、DPLL、PCM 重采样      │
│  Network     APRS-IS TCP/TLS、KISS TCP、KISS 串口             │
│  Stations    ConcurrentDictionary 台站库、环形报文日志         │
│  Messaging   消息、ACK、超时重发、去重                        │
│  Beacon      SmartBeaconing / 固定间隔                        │
│  Storage     SQLite（消息、收藏、备注，WAL）                  │
│  Nmea        NMEA 0183 GPS                                    │
│  Services    链路聚合、iGate、日志、GPS                       │
└──────────────────────────────────────────────────────────────┘
```

## 数据流

```
APRS-IS ─┐
KISS TCP ─┼─ TNC2 文本 ─→ AprsParser ─→ AprsPacket
KISS 串口 ┤                              │
声卡 AFSK ┘                              ├─ StationStore（台站 / 轨迹）
                                         ├─ PacketLog（有界环形日志）
                                         └─ MessageService（ACK / 重发）
                                                │
WPF ViewModel ← 批量 UI 队列（200 ms） ←──────┘
        │
        ├─ 台站列表 / 详情
        └─ MapLibre 页面（1.1 s 全量 GeoJSON 快照 + 增量选择 / 轨迹）
```

## 性能设计

- 解析器纯函数、无共享状态，可作为多链路并发入口。
- 台站库使用 `ConcurrentDictionary` + 单台站锁，避免全局锁。
- UI 刷新通过有界队列与 200 ms 定时器批量处理；不为每个报文触发布局。
- 报文日志和消息历史有界，避免长时间运行内存膨胀。
- 地图侧栏在 WebView2 页面内用 Canvas 绘制台站，避免 WPF / HWND 叠加问题。
- 地图瓦片经 C# WebResourceRequested 缓存到 `%LOCALAPPDATA%\APRSlocusStation\tiles`。
- 频谱 / 瀑布图使用 `WriteableBitmap` 与直接像素写入，FFT 为自实现。
- AFSK 重采样、相关与 DPLL 均在采样回调线程完成，不分配大对象。

## 调制解调器

```
PCM 48k/44.1k stereo
  → 下混单声道 + 线性重采样 22.05k
  → 一阶高通去直流
  → 1200/2200 Hz 复数相关（一比特窗）
  → 相关差过零驱动 DPLL
  → NRZI 解码
  → HDLC 去填充 / FCS 校验
  → AX.25 → TNC2
  → 统一解析管线
```

发送方向：

```
TNC2 → AX.25 UI → FCS → HDLC 位填充 → NRZI → AFSK 正弦合成
→ 5 ms 升余弦边沿 → PCM16 → 声卡 + PTT
```

## 主题

- 两套 ResourceDictionary：`Themes/Dark.xaml`、`Themes/Light.xaml`。
- 切换时替换 `Application.Resources.MergedDictionaries`，保留 `MainViewModel` 与链路状态，重建 MainWindow。
- MapLibre 页面通过 init 消息接收 `theme`，切换 CSS 变量、标签配色与底图滤镜。
- 深色底图使用高德瓦片 + 灰度反相；白色模式使用灰度底图。

## 许可

项目 GPL-3.0。APRS 官方符号 PNG 来自 APRS 符号集，随项目分发。
