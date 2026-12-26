# 轻贴 · LightPaste

在两台 Windows 电脑之间复制和粘贴。把截图从笔记本发到台式机，接收方点一下「复制」，就能直接粘贴到聊天窗口或文档，不用先保存图片。

**Windows 10 / 11 x64** · **.NET Framework 4.8** · **[MIT](LICENSE)**

![轻贴主界面，左侧选择设备，右侧分别展示传出区和传入区](docs/images/main.png)

*截图使用模拟设备。轻贴仅在你放入内容并点击发送后传输，收到内容也不会自动覆盖剪贴板。*

## 使用

1. 两台电脑各运行一份 `轻贴.exe`。可使用同一局域网，也可使用能互访的 Tailscale 网络。
2. 在发送端选择在线设备。列表中没有对方时，点击「添加设备」，填写对方左下角的 IPv4 地址。
3. 复制纯文本、截图或文件，切回轻贴按 **Ctrl + V**。核对预览和目标设备后点击「发送」或按 **Ctrl + Enter**。首次配对时，双方核对相同的配对码后再同意。
4. 在接收端点击「复制」，切换到需要的应用按 **Ctrl + V**。粘贴文件时请保持轻贴运行，并在文件资源管理器中粘贴。

轻贴用内存保存收发内容，通过 Windows 虚拟文件接口提供文件数据。退出时清空收发记录。已复制的数据仍可能由系统剪贴板或目标应用保留。详见[使用说明](docs/使用说明.txt)和[数据与安全](SECURITY.md)。

| 内容 | 单次限制 |
| --- | --- |
| 纯文本 | UTF-8 编码后最多 4 MiB |
| 图片 | 最多 3200 万像素，单边不超过 32768 像素，编码后最多 64 MiB |
| 文件 | 最多 64 个，合计 64 MiB，不支持文件夹或同名文件 |

接收区保留最近 10 条、合计最多 96 MiB。自动发现使用 UDP 42836，状态探测与传输使用 TCP 42836。跨子网可手动添加 IPv4 地址。设备只有成功响应轻贴的连接检测后才显示在线。

## 从源码运行

在 Windows 上下载源码并解压，或克隆仓库。在仓库根目录打开 PowerShell，执行以下命令。构建脚本使用系统自带的 C# 编译器，无需还原 NuGet 包。

```powershell
.\scripts\Build.ps1
.\artifacts\Release\轻贴.exe
```

使用 Visual Studio 时，请安装 .NET 桌面开发工具和 .NET Framework 4.8 目标包，打开 [LightPaste.sln](LightPaste.sln)，选择 x64 平台。

## 测试与打包

```powershell
.\scripts\Test.ps1               # 基础测试，不访问剪贴板或网络
.\scripts\Test.ps1 -Interactive  # 加测隔离剪贴板、跨进程传输和桌面界面
.\scripts\Pack.ps1               # 构建便携 ZIP 和 SHA-256 校验文件
```

输出分别位于 `artifacts/tests` 和 `artifacts/packages`。交互测试需要 Windows 桌面、可创建隔离窗口站的权限和可用的本机 TCP 44382 端口。无法隔离剪贴板时会停止测试。

## 参与开发

- [贡献指南](CONTRIBUTING.md)介绍测试范围、代码风格和提交流程。
- [架构说明](docs/architecture.md)解释设备发现、配对、数据传输和剪贴板接口。
- [变更记录](CHANGELOG.md)列出各版本的变化。
- [发布检查清单](docs/releasing.md)说明如何验证和打包版本。

代码、文档和项目图标采用 [MIT 许可证](LICENSE)。
