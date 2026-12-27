# 发布 Windows 版本

## 构建

1. 更新 `src/LightPaste/Properties/AssemblyInfo.cs` 和 `src/LightPaste/Properties/app.manifest` 的版本号，同时更新 `docs/使用说明.txt` 和 `CHANGELOG.md`。程序集版本使用 `主版本.次版本.修订号.0`。
2. 在干净的 Windows x64 工作目录中执行下方命令。构建主程序需要 .NET Framework 4.8，打包 MSI 还需要 .NET 8 或更新的 x64 运行时以及 PowerShell。首次构建需访问 NuGet，后续可复用已校验的缓存。

```powershell
.\scripts\Test.ps1 -Interactive
.\scripts\Pack.ps1 -WithInstaller
```

只需要便携版时执行 `.\scripts\Pack.ps1`。打包脚本读取 EXE 版本，在 `artifacts/packages` 生成以下文件。

| 文件名 | 内容 |
| --- | --- |
| `LightPaste-<版本>-win-x64.msi` | 内嵌文件的简体中文安装包，面向当前用户 |
| `LightPaste-<版本>-win-x64.zip` | 免安装程序、使用说明和 MIT 许可证 |
| `*.msi.sha256` 和 `*.zip.sha256` | 对应安装包和便携包的 SHA-256 摘要 |

## 安装与升级

[安装定义](../installer/LightPaste.wxs)使用 [WiX](https://docs.firegiant.com/wix/) 的 `WixUI_InstallDir` 向导。所有版本共用 UpgradeCode，每个三段版本都有稳定的 ProductCode。不要更改产品标识前缀、UpgradeCode 或组件 GUID，也不要对同一公开版本替换包。Windows Installer 使用[前三段产品版本](https://learn.microsoft.com/en-us/windows/win32/msi/productversion)判断更新。

默认安装目录为 `%LOCALAPPDATA%\Programs\LightPaste`。用户可在「目标文件夹」页选择可写的专用文件夹，静默安装可传入 `INSTALLFOLDER="D:\Apps\LightPaste"`。从 1.0.4 起，安装程序在 `HKCU\Software\LightPaste\Installer` 记录所选位置，升级时优先采用用户明确指定的新目录。

安装程序管理安装目录中的程序文件、桌面和开始菜单快捷方式及安装记录。卸载会保留 `%LOCALAPPDATA%\LightPaste` 中的身份和配对记录。安装程序不自动启动应用，也不修改防火墙。程序路径改变后，请检查对应路径的网络权限。

[构建脚本](../installer/Build.ps1)从 NuGet 下载 WiX CLI 和 UI 扩展，核对固定的 SHA-256 后解包到构建目录，不执行全局安装。升级工具时应同时核查版本、许可、来源和两份哈希。校验仅排除针对每用户目录的 [ICE91](https://learn.microsoft.com/en-us/windows/win32/msi/ice91)，安装定义禁止按机器安装。

## 测试与发布

- Windows 工作流构建解决方案，运行基础测试，生成 MSI 和 ZIP，在临时 Windows 账户中运行安装测试。测试以合成的 0.0.1 MSI 作为旧版，覆盖默认安装、自选中文路径、升级时迁移和保留路径、两个快捷方式的目标、阻止降级、修复、卸载和保留配对数据。测试包不进入发布目录。
- 本地复测时，只在干净的一次性 Windows 虚拟机中执行 `.\tests\Installer.ps1 -DisposableEnvironment`。该脚本调用系统安装服务，发现已有轻贴目录或快捷方式会退出。
- 发布前在两台已授权设备上验证发现、配对和粘贴，记录未验证的环境。检查 GitHub Actions 的 Windows 作业，并取出该次构建的 `LightPaste-win-x64` 产物。若使用代码签名，须在签名后重新计算对应摘要。
- 在 GitHub Releases 新建匹配提交的 `v<版本>` 标签和 Release。上传该版本的两种包和两份校验文件，勿上传测试包、构建日志或整个构建目录。工作流只生成产物，不自动公开发布。
- Release 正文只写下载入口、更新内容和使用提示。校验文件作为独立附件提供，正文不写校验值、命令或校验提示。
- 发布后检查[最新版本](https://github.com/jachinzhang1/LightPaste/releases/latest)的匿名下载。下载对应的 `.sha256` 后，可用以下命令核对文件是否一致。

```powershell
$file = 'LightPaste-1.0.4-win-x64.msi'  # 换成下载的文件名
$expected = (Get-Content -LiteralPath "$file.sha256" -Raw).Split(' ')[0]
if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $expected) {
    throw 'SHA-256 不一致'
}
```
