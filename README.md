# LCBridge — 暴冷先锋 / Mute Cooler 数显水冷屏 温度桥接服务

一个 Windows 服务 + 一键安装包，用来让 **VID_5131&PID_2007（"公版 通天晓数显"方案）** 的水冷头数显屏
显示 **实时 CPU 温度**（Tctl/Tdie）。

## 背景（为什么原来卡在 22°）

- 这块屏（暴冷先锋/Mute Cooler 等东莞白牌 AIO 共用）是个纯显示端，**自己不读温度**，出厂固件只显示一个默认值（实测长期停在 22°）。
- 原厂配套软件 `LOVINGCOOL Display 1.0.16`（东莞虹泰 / Dongguan Hongtai）把它的 64 字节 HID 报告当成
  "段码协议（SendData2/TM1721）"来发，但**这块屏的固件只认第 3 个字节**：
  把 `frame[2]` 的原始数值直接当温度显示（实测 17/28/39/46/58/63/53 全部原样显示）。
  原厂软件把 `frame[2]=2` 当协议版本号写死 → 所以它推出来的屏只显示 2/1/0，不显示真温度。
- 本工程直接按实测协议，每 500ms 把 CPU 温度写进 `frame[2]` 推给屏。

## 架构

```
HWiNFO64.dll ──(传感器)── SystemInfos.exe ──> si.bin (共享内存: [u32 len][JSON])
                                                   │
                                                   ▼
                                          LCBridge.exe (Windows 服务)
                                                   │  64 字节 HID 报告, frame[2] = 温度
                                                   ▼
                                          VID_5131&PID_2007 数显屏
```

- 传感器读取：复用原厂安装包里的 `SystemInfos.exe` + `HWiNFO64.dll`（`vendor/sensor/`）。
- HID：Windows 自带 HID 类驱动（即插即用，无需安装驱动）。
- `LCBridge.exe` 用 SetupAPI 按 VID/PID 动态查找设备，写失败自动重连。

## 目录结构

```
E:\Work\C#\LCBridge\
├─ AGENTS.md                 # 给 Agent 的工程说明/踩坑/结论（先看这个）
├─ README.md
├─ LCBridge.sln              # VS / .NET SDK 可打开（net48）
├─ build.ps1                 # 正式构建脚本（只用 Windows 自带 csc.exe，无需任何 SDK/依赖）
├─ src\
│  ├─ LCBridge\
│  │  ├─ LCBridge.csproj
│  │  ├─ Frame.cs            # 64 字节报告构帧（从原厂 JS 逻辑移植，已逐字节验证）
│  │  └─ Program.cs          # HID 写入 / 共享内存读取 / SystemInfos 拉起 / Windows 服务
│  └─ LCBridge.Setup\
│     ├─ LCBridgeSetup.csproj
│     ├─ Setup.cs            # 一键安装器（解压 + 注册服务 + 卸载）
│     └─ app.manifest        # requireAdministrator
├─ vendor\
│  ├─ Newtonsoft.Json.dll    # 编译引用
│  └─ sensor\                # 来自 LOVINGCOOL Display 1.0.16：SystemInfos.exe + HWiNFO DLL
└─ dist\                     # build.ps1 产物
   ├─ LCBridge.exe
   ├─ LCBridgeSetup.exe      # ★ 一键安装包（单文件 4.5MB）
   └─ payload.zip
```

## 构建

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File E:\Work\C#\LCBridge\build.ps1
```

- **不需要** .NET SDK / Visual Studio / npm / 任何第三方包：只用 Windows 自带
  `C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe`（.NET Framework 4.x）。
- 产物：`dist\LCBridge.exe`（~23KB）、`dist\LCBridgeSetup.exe`（~4.5MB 单文件安装包）。
- 也可以用 Visual Studio / 装过 .NET SDK 的机器打开 `LCBridge.sln`（需先生成 `dist\payload.zip` 才能编 Setup 工程；通常用 `build.ps1` 即可）。

## 安装 / 卸载

**一键安装**：双击 `dist\LCBridgeSetup.exe`（自动弹 UAC）。

- 解压到 `C:\ProgramData\LCBridge\`
- 注册 **Windows 服务 `LCBridge`**：`StartType=Automatic`（开机在登录前自启，LocalSystem）
- 启动服务；清掉同名旧计划任务 `LCBridge`、禁用厂家的 `LOVINGCOOL_Display` 自启任务
- 写入"应用和功能"卸载项 `LCBridge Water Cooler Display`

| 操作 | 命令 |
|---|---|
| 静默安装 | `LCBridgeSetup.exe /silent` |
| 卸载 | `LCBridgeSetup.exe /uninstall`（或"应用和功能"里卸载） |
| 静默卸载 | `LCBridgeSetup.exe /uninstall /silent` |

**换电脑 / 重装系统**：只要把 `LCBridgeSetup.exe` 拷过去双击即可。
要求：Windows 10/11（自带 .NET Framework 4.x）+ 管理员权限；**无需装任何驱动或运行时**。

## 运行时

安装后 `C:\ProgramData\LCBridge\`：

| 文件 | 说明 |
|---|---|
| `LCBridge.exe` | 服务本体（`LCBridge.exe --service`）；`--console` 前台调试；`--selftest` 输出构帧 hex |
| `sensor\SystemInfos.exe` 等 | 传感器子进程（由服务拉起，退出后 3 秒自动重启） |
| `bridge.log` | 桥接日志（`HID opened` / `temp=...`） |
| `si.log` / `si.bin` | SystemInfos 日志与共享内存帧 |

服务管理：`sc query LCBridge` / `sc stop LCBridge` / `sc start LCBridge`。

## 协议（实测结论）

| 项 | 值 |
|---|---|
| 设备 | USB HID, VID `0x5131` (20785) / PID `0x2007` (8199)；usage page `0xFF00`, usage `0x0001` |
| 报告 | In=65 / Out=65 / Feature=0；写入方式：`WriteFile(h, [64 字节帧][0x00], 65)` |
| 帧布局 | `[0]` 序号；`[2]` **温度原值 0..99（固件直接显示）**；`[4..19]` 拆位数字区；`[24..39]` LCD(TM1721) 段码；`[40..55]` LED 段码；其余 0 |
| 备注 | 原厂 JS（`ledLcdHidProtocol.js`）把 `[2]` 当协议版本=2；本屏固件把它当温度——这是原厂软件不显示温度的原因 |

`Frame.cs` 完整移植了原厂构帧逻辑（LCD/LED 段码表），`--selftest` 可与原厂 JS 的 `buildLedLcdHidReport` 逐字节对拍。

## 来源与说明

- `sensor\SystemInfos.exe`、`HWiNFO64.dll`、`HWiNFO32.dll`、`Newtonsoft.Json.dll`：抽自
  `LOVINGCOOL Display 1.0.16`（Publisher: Dongguan Hongtai Technology Co., Ltd.，DigiCert 有效签名）。
- 屏是标准 USB HID 设备，Windows 自带 hidusb 驱动，**即插即用**，不需要额外驱动。
- 不要手动启动厂家的 `LOVINGCOOL Display` / `PC_Monitor.exe`——会和本服务抢 HID 句柄（而且它本来也显示不了温度）。
  厂家应用可以卸载，本服务不依赖它（vendor 文件已随包内置）。

## 故障排查

1. 看 `C:\ProgramData\LCBridge\bridge.log`：应有 `HID opened ...` 与 `temp=xx (raw ...)`。
2. 看 `si.log`：应有 `HWInfo.Init ... ret=0`、`first SHM frame written`。
3. `sc query LCBridge` 不是 RUNNING → `sc start LCBridge`，再看日志。
4. 屏不显示温度：设备管理器确认存在 `VID_5131&PID_2007`（如有"未知 USB 设备(设备描述符请求失败)"是主板 USB 口硬件问题，换口/换线）。
5. 修复/重装：再跑一遍 `LCBridgeSetup.exe` 即可。

## 已知限制

- 只驱动温度字节（`frame[2]`）；其余段码字段虽然按原厂格式填了，但本屏实测只对温度有反应。
- 温度取 `cpuLayout.temperature_list` 中 sensorname 含 `Tctl`/`Tdie` 的项，没有则取第一项。
- 刷新 500ms。
