# Ronaldo Codex Pet

适用于 Windows 端codex的 C 罗悬浮桌宠。打开 Codex 的思考强度菜单即可看到桌宠按档位换图。开启 1.5 倍速会显示 2 秒庆祝照。听写时静音循环播放视频，结束后恢复。

- 单击播放 SIU。
- 双击切回 ChatGPT 桌面端。
- 按住左键拖动时，桌宠会换成滑跪照，脸朝移动方向。
- 右键可以切换自动跟随、预览档位或退出。

## 构建和运行

在 Windows PowerShell 中运行：

    .\build.ps1

双击生成的 RonaldoPet.exe。八张 PNG、MP4 和 M4A 请与程序放在同一目录。可选运行 PetLauncher.exe，让桌宠跟随 ChatGPT 桌面端打开和关闭。联动通过 Windows 无障碍控件读取 Codex 状态，未来版本若调整控件可能需要更新。

## 许可

源码、构建脚本和文档采用 [MIT](LICENSE)。图片、音频和视频采用 [CC BY-NC 4.0](ASSET-LICENSE.md)。
