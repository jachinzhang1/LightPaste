# 发布检查清单

1. 更新 `Properties/AssemblyInfo.cs`、`Properties/app.manifest`、`docs/使用说明.txt` 和 `CHANGELOG.md`。两个 Properties 文件位于 `src/LightPaste`。
2. 在干净的 Windows 工作目录验证解决方案，运行 `.\scripts\Test.ps1 -Interactive`。用两台已授权的电脑核对发现、配对和文件粘贴。记录未验证的环境。
3. 从根目录运行 `.\scripts\Pack.ps1`。脚本读取 EXE 的版本号，在 `artifacts/packages` 生成版本化 ZIP 和对应的 SHA-256 校验文件。
4. 确认便携包只包含 `轻贴.exe`、`使用说明.txt` 和 `LICENSE`。解压运行，在 PowerShell 中用 `Get-FileHash -Algorithm SHA256` 计算 ZIP 摘要并与校验文件比对。
5. 发布前检查授权署名、私密安全报告入口、提交历史和待上传的附件。不要上传整个构建目录。需要独立源码包时使用 `git archive --format=zip --prefix=LightPaste/ -o LightPaste-source.zip HEAD`。
6. 由维护者决定何时创建版本标签和发布页面。仓库内的 Windows 工作流只生成构建产物，不会自动发布版本。
