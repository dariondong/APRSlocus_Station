# APRSlocus Station

APRSlocus Station 是 APRSlocus 的桌面客户端，使用 C# / .NET 8 / WPF 编写。
核心协议、DSP、台站库和 APRS-IS 链路均为原生实现，不依赖外部调制解调软件。

![平台](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D6)
![.NET](https://img.shields.io/badge/.NET-8.0-512BD4)
![License](https://img.shields.io/badge/License-GPLv3-blue)

## 功能

### 地图与台站
- 全屏地图 + 悬浮台站面板，深色 / 白色两套主题即时切换
- 官方 APRS 符号图标（3,571 个 PNG，来自 APRS 符号集）
- 台站聚合、呼号标签、状态色（在线 / 移动 / 静止 / 离线 / 紧急）
- 台站轨迹、我的位置、过滤半径
- 高德 / 卫星 / OSM 底图；高德坐标自动处理 GCJ-02
- 地图引擎可选：WebView2 + MapLibre（默认）或 Mapsui 原生 WPF/Skia（AMap 卫星瓦片）
- 台站详情：距离、速度、高度、网格、路径、tocall、设备、气象、遥测
- 搜索、状态分段筛选、类型 / 排序、仅在线、一键清除筛选
- 独立台站页：状态条列表、空状态提示、固定详情抽屉与底部快捷操作
- 收藏台站，收藏状态持久化

### APRS 链路
- **APRS-IS**：TCP/TLS、自动 passcode、服务端过滤、25 秒心跳、渐进重连
- **KISS TCP / 串口**：通用外部 TNC 接口
- **内置声卡 AFSK**：
  - VHF/UHF 1200 bd Bell 202（mark 1200 / space 2200 Hz）
  - HF 300 bd AFSK（1600 / 1800 Hz）
  - 一阶高通 → 双频复数相关 → DPLL 位同步 → NRZI → HDLC → CRC-16/X.25
  - 48 kHz / 44.1 kHz 声卡流式重采样到 22.05 kHz
  - 串口 RTS/DTR PTT 或 VOX
  - 实时频谱 + 瀑布图 + 电平 / 同步 / 好帧 / 坏帧统计
- **NMEA GPS**：GGA / RMC / GLL 串口输入
- **调制页**：声卡 / PTT / KISS 控制面板、频谱与瀑布、电平 / 帧统计、测试帧发送
- **Hamlib rigctld**：通过 rigctld 文本协议控制 PTT、频率与模式（需本机或局域网运行 rigctld）

### 消息与报文
- APRS 单聊、ACK 确认、20 秒重发 × 3
- 自动 ACK、其他 SSID 接收开关、UTF-8 / GBK 解码
- 会话列表、未读计数、气泡聊天
- 报文日志：原文、类型、链路、摘要、搜索、暂停、清空
- 消息与收藏 SQLite 持久化（WAL）

### 网关与扩展
- **数字中继**：WIDEn-N / WIDE1 / 显式呼号，跳数、别名、时延、去重、限速可配
- **APRStt**：声卡 DTMF 解码；支持 A 呼号（双键编码）与 B2/B3 位置网格
- **RF → APRS-IS iGate**（可选，带 30 秒去重和每分钟限速）
- **FX.25 / IL2P / 9600 G3RUH**：通过通用 KISS TNC 接口接入；内置声卡当前原生实现 1200 bd / HF 300

### 信标
- 固定间隔或 SmartBeaconing（速度 / 转向触发）
- 速度、航向、高度、位置模糊位可配置
- 手动立即发送
- 默认 tocall 保持 **APALOC**，不改变 APRSlocus 的呼号标识体系

### 设置中心
- 仿 APRSlocus 的分类卡片式设置：电台 / 定位上报 / 连接 / 设备 / 显示 / 高级 / 数据 / 关于
- 每个分类进入独立编辑页，返回时自动保存并应用
- Hamlib 电台控制：rigctld 主机 / 端口 / 频率 / 模式，一键应用与 PTT 测试
- 深色 / 白色主题、官方 APRS 图标、APRSlocus 圆角 logo、无边框窗口

### 桌面体验
- 无边框窗口、自绘标题栏、窗口拖动 / 双击最大化 / 最小化 / 关闭
- 深色 / 白色主题切换，保留当前会话
- 单实例运行、托盘外运行
- 设置自动保存：修改后在返回或离开设置页时应用，不再需要手动点“保存”
- 页面切换、设置子页、OOBE 步骤与地图浮层均有轻量线性过渡动画
- 首次启动 OOBE 五步向导：欢迎 / 呼号 / 位置 / APRS-IS / 完成，主题与界面语言实时预览
- 中英双语界面：主窗口、设置中心、地图浮层、首次向导；切换语言自动重建界面并保留会话
- 完善的关于页：版本、运行环境、WebView2、tocall、许可、数据路径、官网 / GitHub / 更新入口
- 快捷键：`Ctrl+1` 地图、`Ctrl+M` 消息、`Ctrl+S` 设置

## 运行要求

- Windows 10 / 11 x64
- .NET 8 Desktop Runtime
- WebView2 Runtime（Win10/11 通常已随 Edge 安装）

## 构建

```powershell
dotnet build .\APRSlocusStation.sln -c Release
dotnet run --project .\src\APRSlocus.Station\APRSlocus.Station.csproj
```

发布单文件：

```powershell
.\tools\publish.ps1
```

输出：`dist\win-x64\APRSlocusStation.exe`（单文件自包含）。

## 首次使用

1. 打开「设置」。
2. 填写呼号（可带 SSID，例如 `BG7LZQ-9`）。
3. 填写 APRS-IS 服务器（软件不预置服务器地址），例如你常用的服务器与端口 `14580`。
4. 点击「保存并应用」。Passcode 按呼号自动计算。
5. 在「我的位置」填写经纬度，或在地图上右键 →「设为我的位置」。

配置文件、SQLite 数据库和地图缓存位于：

```
%APPDATA%\APRSlocusStation
%LOCALAPPDATA%\APRSlocusStation
```

## 项目结构

```
src/
  APRSlocus.Core/         协议、DSP、台站库、APRS-IS、KISS、SQLite
  APRSlocus.Station/      WPF 桌面客户端
    Assets/Web/           MapLibre 地图页、官方 APRS 符号
    Controls/             频谱 / 瀑布图控件
    Views/                地图、台站、消息、数据包、调制解调器、设置
tests/
  APRSlocus.Tests/        解析 / CRC / HDLC / KISS / AFSK 往返测试
tools/
  publish.ps1             单文件发布
docs/
  ARCHITECTURE.md         架构与性能说明
  PARITY.md               与 APRSlocus / Dire Wolf 的功能对照
```

## 关于 Dire Wolf

Dire Wolf 是功能非常完整的软 TNC。本项目**只把它作为算法与功能设计的参考**：

- 学习其 AFSK / HDLC / CRC / 位同步思路；
- 用 C# 原生重写，不包含、不捆绑、不调用 Dire Wolf；
- 不依赖 Dire Wolf 运行，也不在界面中绑定其名称；
- 保留通用 KISS TCP / 串口接口，可接任何标准 TNC。

内置声卡当前是单 slicer AFSK（1200 / HF300）；FX.25 / IL2P / 9600 G3RUH 通过通用 KISS TNC 接入。

## 官方图标与许可

- 台站图标来自 APRS 符号集（3,571 个 PNG），随本项目一起分发。
- 项目以 **GPL-3.0** 发布，见 [LICENSE](LICENSE)。

## 作者

Darion (BG7LZQ) · APRSlocus
