# 硬件、协议与视觉来源

| 设备 | 官方依据 | 项目内使用 |
|---|---|---|
| Dial v1.1 | [产品、引脚和尺寸图](https://docs.m5stack.com/zh_CN/core/Dial_v1.1) · [驱动](https://github.com/m5stack/M5Dial) | M5Dial 读触摸和旋钮，使用 Sprite 绘制 240×240 UI |
| Chain DualKey | [产品说明](https://docs.m5stack.com/zh_CN/chain/Chain_DualKey) · [官方固件固定提交](https://github.com/m5stack/M5DualKey-UserDemo/tree/6f8e3cca24f2537b3dc5252df8064db9fd9a3264) | 两键 GPIO0/17，两个 UART 分别为 TX48/RX47 与 TX6/RX5 |
| Chain Joystick | [产品、协议与固件](https://docs.m5stack.com/zh_CN/chain/Chain_Joystick) | 使用上述提交的 ChainCommon 与 ChainJoystick 源码，保留组件 MIT 许可证。检测直连第一个节点，读取类型、固件版本、带符号 X/Y 和按压状态。官方组件另有 0xF9 引导程序版本查询；当前引用的读版本 API 不构成摇杆固件写入流程 |
| Unit Fader | [官方照片和端口表](https://docs.m5stack.com/zh_CN/unit/Unit_Fader) | GPIO1 采样电压，GPIO2 输出 14 灯，需人工校准 |
| Unit HEX | [官方端口表](https://docs.m5stack.com/zh_CN/unit/Unit_HEX) · [官方灯号图](https://static-cdn.m5stack.com/resource/docs/products/unit/hex/hex_05.webp) | 正视发光面，平边向上，1 号在左上、37 号在右下。行宽依次为 4、5、6、7、6、5、4，各行均从左向右递增。背面观察会左右翻转。按背面 IN 标签接控制器，OUT 接后续板。按[官方背面斜视照片](https://static-cdn.m5stack.com/resource/docs/products/unit/hex/hex_01.webp)的朝向，IN 在左下，OUT 在右上，右下的 POWER INPUT 是独立电源座。安装方向以逐灯模式 1 和 37 校对 |

设备列表的五个缩略图直接裁自用户提供的定稿效果图，沿用其中的黑白外形、简化的按键和灯位，以及 Dial 中央装饰立方体。移除了效果图中的状态文字和绿勾，显示状态由实际数据提供。未从尺寸图重新生成精密 CAD 线稿。Dial 的四个小图标由固件用线段和圆绘制。GPIO 单向接线无法回读 Fader 或 HEX 身份，人工记录不代表实时在线。

固件型号和编译版本来自握手。硬件修订由用户从实物标签登记。ESP-NOW 使用 USB 配对的对端地址和 16 字节 LMK 加密单播，上行是含会话、启动 ID、序号和按键位图的状态帧，Dial 的信标维持会话。电脑链路用双方随机数建立会话，按方向、序号和原始 JSON 正文计算 HMAC。断链更换会话并等待按键释放。协议版本 1，Windows 配置格式 1，审阅报告格式 1。
