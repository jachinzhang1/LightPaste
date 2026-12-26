# 轻贴的工作方式

## 组件

| 路径 | 职责 |
| --- | --- |
| `src/LightPaste/UI` | WPF 主窗口、设备选择、帮助和配对对话框 |
| `src/LightPaste/Network` | IPv4 发现、设备身份、TLS 连接、传输协议和防火墙规则 |
| `src/LightPaste/Clipboard` | 传输对象、内容校验、Windows 剪贴板和虚拟文件 |
| `tests` | 基础校验、隔离剪贴板、跨进程测试以及界面渲染 |
| `scripts` | 从同一项目清单构建、测试并按白名单打包 |

主程序在 STA 线程上创建 WPF 窗口。XAML 和图标分别使用资源名 `Main` 和 `Logo`，以嵌入资源随单个 EXE 分发。修改项目清单时注意保留这两个逻辑名。

## 从选择设备到送达

1. `Discovery` 发送 IPv4 子网广播，读取本机 Tailscale CLI 的设备列表，并接受手动地址。广播和 CLI 结果只提供候选项。程序不会扫描每个网段中的全部主机。
2. `Roster` 定期调用 `Transport.Contact`。对方必须完成 TLS 握手并响应轻贴的协议探测，才会显示在线。同一身份的多个地址在界面中合并。
3. 用户主动放入内容时，`ClipboardBridge.Capture` 读取当前剪贴板，`Parcel` 检查类型、文件名、尺寸和大小。发送时使用已选设备的身份，不自动改投其他设备。
4. `Wire` 建立双向证书连接。任一端没有配对记录时，双方都要确认同一组配对码。拒绝或超时不会发送正文。
5. 接收端验证数据后，在 UI 线程更新历史记录并发回送达确认。确认代表内容进入传入区，不表示对方已经粘贴。确认丢失时，重发前先检查接收区。

## 剪贴板格式

- 文字在网络中用 UTF-8 传输，发布时使用 Windows Unicode 文本。
- 图片以 PNG 传输，发布时同时提供 PNG 和 DIB 以兼容不同应用。
- 接收文件时，`VirtualFiles` 实现 COM 数据对象。通过 `FileGroupDescriptorW` 描述文件名和长度，粘贴时按索引从 `FileContents` 读取流。文件在用户粘贴到目标文件夹时才由目标程序写出。粘贴前必须保持轻贴运行。

参考 [Windows Shell 剪贴板格式](https://learn.microsoft.com/en-us/windows/win32/shell/clipboard)、[OleSetClipboard](https://learn.microsoft.com/en-us/windows/win32/api/ole2/nf-ole2-olesetclipboard) 和 [Tailscale CLI](https://tailscale.com/kb/1080/cli)。
