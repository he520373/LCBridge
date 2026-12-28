# AGENTS.md — LCBridge 工程说明与协作笔记

> 工作区: `E:\Work\C#\LCBridge\` ｜ 状态: 已完工（2026-12-28）
> 一句话: Windows 服务，把 CPU 温度写进 64 字节 HID 报告的 `frame[2]`，推给 VID_5131&PID_2007 数显水冷屏。

## 一、当前状态（已实测）

| 项 | 值 |
|---|---|
| 构建 | `powershell -NoProfile -ExecutionPolicy Bypass -File E:\Work\C#\LCBridge\build.ps1` → `dist\LCBridge.exe`(23KB) + `dist\LCBridgeSetup.exe`(4.5MB) |
| 安装 | `LCBridgeSetup.exe` → `C:\ProgramData\LCBridge\` + 服务 `LCBridge`（Automatic，LocalSystem，`LCBridge.exe --service`） |
| 运行 | 服务 Running；拉起 `sensor\SystemInfos.exe`；`bridge.log` 每 5s 记 `temp=xx (raw ...)`；屏实时显示 CPU 温度（Tctl/Tdie） |
| 卸载 | `LCBridgeSetup.exe /uninstall`（静默加 `/silent`） |
| 桌面副本 | `D:\桌面\LCBridgeSetup.exe` |

## 二、关键逆向结论（证据）

- **设备**：USB HID `VID_5131&PID_2007`（20785 / 8199），usage page 0xFF00 usage 1，In=65 / Out=65 / Feature=0。
  HIDClass 设备，Windows 自带 hidusb 驱动 → 即插即用，无需装驱动。
- **温度字节 = `frame[2]`（关键，反直觉）**：
  - 实测：64 字节报告里把 `frame[2]` 设成 17/28/39/46/58/63/53 → 屏依次原样显示（用户目视确认）。
  - 65 字节 `[0x00]+frame` 的写法会整体偏移（显示的是 `frame[1]`）；我们按 64 字节报告写 `frame[2]` 正确。
  - 原厂 `LOVINGCOOL Display 1.0.16`（东莞虹泰）的 JS `ledLcdHidProtocol.js` 把 `frame[2]=2` 当"协议版本号"写死，
    段码区 `[24..39]` / `[40..55]` 编码复杂；但**本屏固件只把 `frame[2]` 当温度显示**，所以原厂软件推的屏只显示 2/1/0。
- **为什么原来停在 22°**：屏不自己读温度（读输入报告：软件不跑时全空），出厂兜底值 22；配套软件从未安装。
- **原厂软件链路已拆解**：`SystemInfos.exe`（读 HWiNFO64.dll，写共享内存 `[u32 len][JSON]`）→ `bridge`（取 `cpuLayout.temperature_list` 中 Tctl/Tdie）→ HID。
- **白牌生态**：虹泰 `APP_MAP` 白名单里 8199 = "公版，通天晓数显"；同 VID 的 8200+ 是各家白牌；8199 走 `ledLcdHidProtocol`(SendData2/TM1721)。
- 曾走弯路（不要再走）：
  - `node.exe`(95MB) + node-hid 的旧版桥接已被 C# 替代；旧计划任务/旧目录均被安装器清除。
  - 曾给原厂 asar 打过 noWait/catch 补丁试图让原厂软件推温度 —— **无用**（即使连上，它的帧也只含 f[2]=2），已回滚为原始 asar。
  - 原厂软件认不出设备的 501 超时（`getDeviceInfo`）与本题无关。

## 三、代码地图

| 文件 | 内容 |
|---|---|
| `src\LCBridge\Frame.cs` | `Frame.BuildReport(seq,cpuTemp,cpuUtil,memUtil,cpuFreq,gpuTemp,gpuUtil,nowShowMode,showMode)`：64 字节帧 + TM1721 段码表（从原厂 JS 逐行移植，已与 JS 逐字节比对一致） |
| `src\LCBridge\Program.cs` | `Bridge`(SetupAPI 找 HID → `WriteFile` 65B；读 `si.bin` JSON；拉起/重启 `SystemInfos.exe`；500ms tick 把 `f[2]=temp`)、`BridgeService`(ServiceBase，服务名 LCBridge)、`Program`(参数 `--service` / `--console` / `--selftest`) |
| `src\LCBridge.Setup\Setup.cs` | 安装器：杀旧进程/删旧任务/删旧目录 → 解压内嵌 `payload.zip` 到 `C:\ProgramData\LCBridge` → `sc create ... binPath= "\"<dir>\LCBridge.exe\" --service" start= auto` → `sc start` → 写卸载注册表；`/uninstall` 反做；从安装目录卸载时先把自己拷到 TEMP 再执行 |
| `vendor\sensor\*` | 原厂传感器读取器（SystemInfos.exe + HWiNFO64/32.dll + Newtonsoft.Json.dll），**不要改** |
| `build.ps1` | 唯一正式构建入口（csc 编译 → 组装 payload → zip → 编 Setup 内嵌 resource） |

## 四、构建/测试要点（坑）

- 机器**没有** .NET SDK / Go / Rust；构建只用 `C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe`（**C# 5 语法**：
  不能用字符串插值、`?.`、`out var`、`nameof`、表达式体成员等）。
- `build.ps1` 必须用**纯 ASCII 注释**（无 BOM 的 UTF-8 脚本在 Windows PowerShell 5.1 的 `-File` 下按 GBK 解码，中文注释会吞下一行，
  表现：`-out:` 缺文件规范 / `$setupExe` 为空）。别再往里加中文。
- `Setup.cs` 里有中文，csc 要加 `-codepage:65001`；`LCBridge.exe` 编译时要 `-r:System.ServiceProcess.dll` 和 `-r:vendor\Newtonsoft.Json.dll`。
- `Newtonsoft.Json.dll` 必须同时放在 exe 同目录（`C:\ProgramData\LCBridge\`）和 `sensor\` 目录（SystemInfos 自己用）。
- git-bash 里调 `csc.exe` 要用 `MSYS_NO_PATHCONV=1`。
- 测试方法：
  - 构帧：`dist\LCBridge.exe --selftest 1 55 7 80 5300 36 1` 输出 128 hex 与旧 JS `build.js` 对比（已 MATCH）。
  - 装：`dist\LCBridgeSetup.exe /silent` → `Get-Service LCBridge` 应为 Running；`bridge.log` 出 `HID opened` + `temp=`。
  - 停启：`Restart-Service LCBridge` 验证自恢复（已测）。
  - 卸：`LCBridgeSetup.exe /uninstall /silent`（应无服务、无目录）→ 再装回来。
- 同一时刻只允许一个程序写 HID（服务 vs 探针会抢）。调试时先 `sc stop LCBridge` 并杀掉 SystemInfos。
- 安装器会整个删除 `C:\ProgramData\LCBridge` 再解压 —— 别把要保留的东西放那。
- 不要手动开厂家的 `LOVINGCOOL Display` / `PC_Monitor.exe`（抢 HID，且显示不出温度）。

## 五、待办/可扩展（可选）

- 想让屏幕显示其他字段（GPU 温度/频率等）：目前只写 `frame[2]`；其余段码区的真实映射未验证。
- 若换到别的白牌（同 VID 不同 PID）需重新核对 `frame[2]` 是否仍是温度字节。
- 目前是轮询 500ms；可加开机自检/托盘（非必须）。
