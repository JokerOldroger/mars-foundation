# Dial Console

用 M5Stack Dial v1.1、Chain DualKey、Chain Joystick、Unit Fader 和 Unit HEX 控制 Windows。Windows 客户端为英文 WinForms 托盘程序。Dial 首页显示计时、天气或行情；推子默认控制电脑音量。设备可离线绘画。

桌面端支持两种日常连接。Devices → **Connect via USB** 使用数据线传输输入、心跳与状态；首次配对在 Dial 屏幕确认，电脑会记住端口。Devices → **Use Wi-Fi** 切回已配置的无线网络。首次使用手机热点时选择 2.4 GHz，电脑和 Dial 接入同一个可互访的局域网，再用 **Set up Wi-Fi / pair accessory** 设置电脑的局域网地址。USB 控制需要支持 `usb_control` 的 Dial 固件。旧版可继续用 Wi-Fi。若从 0.1.0 升级后先前绑定的地址为全零，请用数据线重新配对一次；0.2.0 在无线尚未连接时也能读取芯片的 STA 地址。

## 开始使用

1. 从同一次成功的 [Build and test Dial Console](https://github.com/JokerOldroger/mars-foundation/actions/workflows/build.yml) 下载 `Dial-Console-win-x64`。解压后运行 `DialConsole.exe`。需要 x64 .NET 10 Windows Desktop Runtime 和 x64 ASP.NET Core 10 Runtime。运行 Git 操作还需本机 Git，文稿定位需要已激活的桌面版 Microsoft Word。
2. 将 Fader 接 Dial PORT.B，黄线 GPIO2 控灯，白线 GPIO1 读电压。将 Dial PORT.A 接 HEX 背面标记的 IN，黄线 GPIO13 输出，OUT 留给后续灯板。Chain Joystick 用 Chain Bridge 接 DualKey 任一侧的第一个节点，底面箭头离开 DualKey。下文的硬件验收适用于这套接法。
3. 已预刷的设备可直接配对。原厂固件需要分别烧录，先 Dial，后 DualKey。两个固件均需协议 1。烧录说明见下节。
4. 打开 Devices → Set up Wi-Fi / pair accessory。USB 数据线接 Dial。客户端从 Windows 设备信息筛选乐鑫串口，并发送 hello 识别固件。多个候选时选择端口，再检查显示的型号、版本和 MAC。COM19 是历史枚举值。
5. 选择由 Dial 扫描到的 2.4 GHz SSID，或输入隐藏 SSID。填写密码及当前电脑可从局域网访问的 IPv4 地址。以太网连接的电脑同样支持。点触 Dial 屏幕确认写入配对；已有绑定时屏幕提示替换。Wi-Fi 密码只在向导内存和设备 NVS 中使用。
6. 观察 USB 识别、加入 Wi-Fi、无线认证三个阶段。Windows 防火墙应允许当前程序在受信任的专用网络接收 TCP 8765。两端要能互访。完成后，给 Dial 单独供电，上电观察 Wi-Fi 自动重连。
7. 接上 DualKey 的 USB，在同一入口选 DualKey，写入 Dial 地址和 ESP-NOW 密钥。根据提示重新接 Dial，选 Update DualKey pairing，点触圆屏确认即可，无需重新输入 Wi-Fi 密码。首次配对需要两台板都与同一份电脑配置交换身份。DualKey 在没有收到 Dial 心跳时轮询信道，收到加密信标后跟随 Dial 所在 AP 信道。Dial 有配对数据时也可以在没有电脑的情况下接收双键。
8. 打开 Test inputs 检查推子读数、按键和摇杆，分别在推子两端捕获最小和最大值，再记录人工检查结果。HEX 在绘画页点 Test 后转动旋钮逐灯核对；回到 Windows 记录验证日期。Fader 和 HEX 的日期指上次人工检查。教程中的设备缩略图请见 [视觉来源](docs/hardware.md)。

关窗口后后台继续运行。在托盘选择 Open 重新打开，选择 Exit 退出。Windows 设置、仓库允许清单和复核进度保存在当前用户的 `%LOCALAPPDATA%\DialConsole`。配对凭据保存在该用户的本地配置中，请勿共享该目录。协议使用双向 HMAC-SHA256 验证局域网 WebSocket 消息，应用数据在网络上以明文传输。适用范围为受信任的局域网。

## 烧录

下载同一次构建的独立 `Dial-Console-Flash-Kit`，解压到单独目录。包含 Windows esptool、脚本、两个固件的分段镜像和各自 manifest。普通使用者不需要安装 Arduino 或 ESP-IDF。客户端 Firmware 页选择目标板并打开套件中的脚本，与下面入口共用识别、校验和写入逻辑。

```powershell
.\Flash-Dial.ps1 -Device Dial
.\Flash-Dial.ps1 -Device DualKey
```

按屏幕指示选择真实端口。写入前核对板型、当前及目标版本，输入板型确认。原厂固件或 ROM 模式无法握手时，只连接目标板并人工确认外壳标签。脚本会拒绝握手识别为另一型号的设备。若需手动进入下载模式，按相应产品官方说明操作。Dial 可按住 Stamp-S3A 的 G0 再接 USB。正常升级写入指定分段，保留 NVS；仅在明确要清空配对和配置时另加 `-FactoryReset`。重启后版本须与 manifest 匹配。USB 重新枚举为另一端口会报告“已写入、版本未核实”，不要因这条提示重复擦除。

## 操作

| 页面 | Dial / 摇杆 | DualKey 左键 | 右键短按 | Fader |
|---|---|---|---|---|
| 首页 | 转旋钮展开下缘四图标菜单，触摸图标也可进入；点中央时间开始或暂停 25 分钟计时 | 进入选中模式 | 静音 | 系统音量 |
| 绘画 | 旋钮选色，摇杆选点，手指连画；顶端选择爱心、小花或逐灯测试 | 当前灯点上色 | 撤销一笔，最多 12 笔 | HEX 亮度 |
| Pointer | 摇杆移动，旋钮滚动，点屏切换推子用途 | 按住拖动，松开释放 | 鼠标右击 | 默认音量，可切指针速度 |
| Git | 旋钮切换已配置的仓库 | Fetch | Push 当前分支到预览的上游 | 系统音量 |
| Review | 旋钮浏览待审阅标记，Word 选中原文 | 查看报告依据，再按返回 | 记为已复核并前进 | 系统音量 |

子模式长按右键一秒回首页。退出动作消费这次按压。推子在切换用途后到达或跨过目标值才开始接管。关闭无线、失去 DualKey 心跳或退出鼠标页会释放程序按下的鼠标键。

## 配置资料

- Preferences 可选 Timer、Weather、Stocks，并配置位置、代码与 HTTPS 数据源模板。模板里的 `{value}` 会替换为经过转义的地点或代码。数据源需返回 `{"display":"18 C","asOf":"2026-12-10T08:00:00Z"}` 这种 JSON。查询间隔 5 分钟，超过 30 分钟显示 Stale，缺少必要配置会提示设置，请求失败显示 Unavailable。自选源需保留原始数据时间。留空源地址时，天气用 Open-Meteo 地名搜索与当前天气接口，输入城市即可；行情用 Alpha Vantage GLOBAL_QUOTE，需在启动客户端前设置用户环境变量 DIAL_ALPHA_VANTAGE_KEY。价格按其最近交易日展示，超过一天标 Stale。服务可能有额度或延迟。
- Git & Review → Add Git repository 登记本机工作树。Git 页显示本地分支和上游。凭据使用本机已配置的 Git 凭据管理器。没有单一远端上游、目标变化、分离 HEAD、合并或变基中均会回显。客户端通过参数列表执行预定义操作。不会代为暂存、提交、拉取或强制更新。
- Git & Review → Import review report and manuscript 先选 [示例报告](samples/review.json)，再选 [合成 Word 稿](samples/bench-notes.docx)。JSON 顶层包含 version、manuscriptId、reportId 和 marks。每个标记有稳定 id、type、section、quote、before、after、match、source、hint。按报告和文稿标识保存进度。重复原句优先用前后文消歧，仍有多个匹配时在电脑上选择。找不到显示 Text not found。支持 Word 正文范围。实际检测平台的解析器需要该平台的脱敏逐句报告。
- Firmware 页人工登记板上标注的硬件修订。软件版本与通信协议通过握手或遥测获取，配置版本另存。摇杆由官方 Chain 协议读取版本，本工具的升级对象是 Dial 和 DualKey。

## 构建和测试

完整、可重放的环境命令见 [.github/workflows/build.yml](.github/workflows/build.yml)。Windows 构建使用 .NET SDK 10.0.405；Dial 使用 Arduino CLI 1.3.1、Arduino-ESP32 3.3.7、M5Dial 1.0.3、M5Unified/M5GFX 0.3.1、ArduinoJson 7.3.2、WebSockets 2.7.2、Adafruit NeoPixel 1.15.6；DualKey 使用 ESP-IDF 5.5.1，见 [组件来源](docs/hardware.md)。

```powershell
dotnet run --project tests/GitTests.csproj
dotnet publish desktop -c Release -r win-x64 --self-contained false -o dist/client
.\dist\client\DialConsole.exe
```

安装上述 Arduino 平台及库后：

```powershell
arduino-cli compile --fqbn 'esp32:esp32:esp32s3:FlashSize=8M,PartitionScheme=default_8MB,CDCOnBoot=cdc,USBMode=hwcdc' --output-dir build/dial firmware/Dial
```

进入 ESP-IDF 5.5.1 的开发终端：

```sh
idf.py -C firmware/DualKey build
g++ -std=c++17 tests/controls.cpp -o /tmp/dial-controls && /tmp/dial-controls
```

Git 测试在随机临时目录内新建 bare remote 和两个克隆。WebSocket 测试在本机回环使用临时端口和随机密钥。固件清单生成器读取分区表并检查镜像不覆盖 NVS。已运行项目与设备验收步骤见 [验收记录](docs/acceptance.md)。
