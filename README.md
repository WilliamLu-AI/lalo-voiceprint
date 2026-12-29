# Lalo 声纹录制 · WebRTC 版

Windows 上的独立麦克风录音工具。可在浏览器、文档或其他普通窗口上方悬浮操作。录音直接保存到当前用户的 Windows 桌面。

当前分支提供可选的 WebRTC 降噪。首次使用请先[下载此分支源码](https://github.com/WilliamLu-AI/lalo-voiceprint/archive/refs/heads/codex/webrtc.zip)，解压后按下方的[构建步骤](#从源码构建)生成程序。

## 使用

1. 双击 `lalo-voiceprint-webrtc.exe`。默认使用系统麦克风，也可以从「录音设备」中选择其他输入。插入新设备后，点列表旁的刷新按钮。
2. 直接点「开始录音」，或先点「悬浮录音」切换到置顶小窗。进入小窗不会自动开麦。
3. 在小窗点「开始录音」，计时开始后讲话。拖动左侧计时区可移动小窗。点展开图标可回到完整窗口，录音会继续。
4. 点「停止并保存」。出现「已保存到桌面」后，可以点「再录一段」。完整窗口中的「查看文件」可在资源管理器中选中刚保存的录音。

录音中点窗口的关闭按钮会先保存再退出。要停止录音并保留小窗，请点「停止并保存」。

## WebRTC 降噪

在主窗口选择「WebRTC 降噪」，也可以点悬浮条的「降噪」按钮。两处设置同步，录音开始后会锁定，停止后可为下一段换档。

| 档位 | 适用场景 |
| --- | --- |
| 关闭（默认） | 直接保存录音设备提供的音频。采集原始声纹样本时可选用此档。 |
| 6 dB、12 dB | 轻度或中度抑制持续的风扇声、空调声等背景噪声。 |
| 18 dB、21 dB | 更强地抑制持续噪声，也可能损失轻声和句尾细节。 |

dB 数值表示目标衰减，实际效果随声音变化。启用后只保存处理过的 WAV，不另存原音。程序不区分说话人，不启用回声消除或自动增益。Windows 或设备自身的音频增强仍可能生效。

设置保存在当前用户的 `%LOCALAPPDATA%\LaloVoiceprint\noise-suppression.txt`。删除此文件后，下次启动将恢复默认值。

## 文件和隐私

- 录音为 WAV（PCM，16 kHz，16 位，单声道）。文件名示例为 `lalo-voiceprint_20261201_093000.wav`。同名时自动追加数字序号。
- 程序仅录制所选输入设备，不做声纹提取、身份识别、转写或上传，也不依赖 Lalo 主程序。若 Windows 桌面由 OneDrive 等软件同步，录音会遵循该目录的同步设置。
- 录制过程中，程序在桌面写入临时文件，停止时生成 WAV。请等待保存完成，避免强制结束进程。
- 无法录音时，检查 Windows 麦克风隐私设置是否允许桌面应用访问麦克风，并确认所选输入设备没有静音。

## 从源码构建

使用带有 .NET Framework 4.8 或更高 4.x 版本的 Windows 10 / 11。下载源码后，在项目根目录打开 PowerShell 执行以下命令。构建使用系统自带的 C# 编译器，无需下载第三方依赖。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\dist\lalo-voiceprint-webrtc.exe
```

可单独复制生成的 EXE 到桌面使用。

## 许可证

本项目采用 [Apache License 2.0](LICENSE) 开源。

降噪部分是 [WebRTC Noise Suppressor](https://webrtc.googlesource.com/src/+/583872978b9d0d2e8ce3f144eaa91cdf4c90e8df/modules/audio_processing/ns/) 的 C# 移植版，适配 16 kHz 单声道输入。相关代码保留 WebRTC 的 [BSD 许可](third_party/webrtc/LICENSE)和[专利授权](third_party/webrtc/PATENTS)。在程序中点「第三方许可」可查看全文。
