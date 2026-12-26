# 参与轻贴开发

## 开始前

先查看相关 Issue。修改网络协议、剪贴板读取时机或数据保留方式时，请说明对另一端旧版本和用户隐私的影响。涉及安全问题请参考 [SECURITY.md](SECURITY.md)。

## 开发环境

- Windows x64，.NET Framework 4.8，Windows PowerShell 5.1 或 PowerShell 7。
- 从仓库根目录运行 `.\scripts\Build.ps1`。也可用 Visual Studio 打开解决方案。
- 保持对 Windows 内置 C# 5 编译器的兼容。新增源文件请加入 `src/LightPaste/LightPaste.csproj`，脚本也从该项目读取文件清单和资源名。
- 按 `.editorconfig` 设置缩进和编码。用户可见文案使用简体中文。包含中文的 PowerShell 脚本和 C# 文件保存为 UTF-8 BOM。
- 图标生成器位于 `tools/IconBuilder.cs`。单独编译后从仓库根目录运行会重写 `src/LightPaste/Assets/App.ico`，常规构建直接使用已提交的图标。

## 测试矩阵

| 改动 | 至少验证 |
| --- | --- |
| 序列化、大小限制、文件名、地址 | 运行 `.\scripts\Test.ps1`，在 `tests/Core.cs` 中覆盖新增边界 |
| 剪贴板、连接、UI | 运行 `.\scripts\Test.ps1 -Interactive`，检查默认和最小尺寸的渲染结果 |
| 发现或路由 | 两台电脑分别检查局域网、手动 IP 和实际可用的 Tailscale 路径 |
| 配对 | 首次同意、拒绝、重新连接和右键解除配对 |
| 文件粘贴 | 在文件资源管理器中粘贴多文件，核对内容和文件名，确认退出提示 |

交互测试使用回环连接和独立窗口站。测试数据写入 `artifacts/tests`，请勿发送整个目录。不要并行运行多套交互测试。界面测试使用模拟设备，若界面更改，请检查 `artifacts/tests/peers.png` 后更新 `docs/images/main.png`。

## 提交变更

请让一个 PR 聚焦一个问题，说明改动、测试结果和未验证的平台。提交前运行 `git diff --check`，检查暂存区是否混入真实剪贴板内容、地址、配对信息或编译产物。
