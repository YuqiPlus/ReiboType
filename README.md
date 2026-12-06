# ReiboType

ReiboType 是一款 Windows 打字练习软件，支持简体中文、英语、日语和韩语。可用系统输入法跟打，也可按原文下方的键位练习。

## 下载

下载 [Windows 便携包 v0.1.0](releases/ReiboType-v0.1.0-windows.zip)，解压后运行 `ReiboType.exe`。软件自带日常练习，并支持从 TXT 或 JSON 导入自己的素材。

## 从源码构建

在 Windows PowerShell 中运行 `.\Build.ps1`。脚本使用系统的 .NET Framework 编译器，在项目目录生成 `ReiboType.exe`。

拼音和日语读音数据的第三方许可分别见 [Pinyin.LICENSE.txt](Pinyin.LICENSE.txt) 和 [JapaneseReadings.LICENSE.txt](JapaneseReadings.LICENSE.txt)。
