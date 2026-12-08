# LibreTV Portable

LibreTV 的 Windows 10 / 11 x64 单文件便携版。EXE 内置 LibreTV 和 Node.js，可以拷到另一台电脑直接运行。

## 下载和使用

1. 从 [Releases](https://github.com/gcdxuzhiwei/libretv-portable/releases/latest) 的 **Assets** 下载 `LibreTV-Portable.exe`。
2. 双击启动。程序就绪后会自动打开 [http://127.0.0.1:8080](http://127.0.0.1:8080)，无需输入密码。
3. 关闭时右键托盘图标，选择「停止项目并退出」。图标可能位于任务栏的隐藏图标区。

首次运行会把内置程序解包到 `%LOCALAPPDATA%\LibreTVPortable`。LibreTV 只监听本机回环地址。自定义设置和观看历史由浏览器保存，预设源随 EXE 一起分发。

## 修改和构建

- [config/sources.json](config/sources.json) 保存默认点播源。
- [src/LibreTVLauncher.cs](src/LibreTVLauncher.cs) 负责托盘菜单和打开网页。
- [src/LibreTVStandalone.cs](src/LibreTVStandalone.cs) 负责解包、启动和停止进程。
- [src/local-login.mjs](src/local-login.mjs) 使用本地服务端密码自动建立 LibreTV 会话。

在 Windows 上安装 Python 3.12 或更新版本，然后从仓库根目录运行以下命令。构建脚本使用 Windows 的 .NET Framework C# 编译器，并核对下载包的 SHA‑256。

```powershell
python -m pip install -r scripts/requirements.txt
powershell -NoProfile -File .\scripts\build.ps1
```

生成文件位于 `dist/LibreTV-Portable.exe`。执行 EXE 的电脑只需要兼容的 Windows 系统，构建工具仅用于重新打包。

本版本打包了 LibreTV 2.24.3 和 Node.js 22.23.1。运行包包含上游许可及 LibreTV 对应版本的源码归档。 [LibreTV 上游发布](https://github.com/LibreSpark/LibreTV/releases/tag/v2.24.3) · [Node.js 上游发布](https://nodejs.org/en/blog/release/v22.23.1)
