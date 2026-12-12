<p align="center">
  <img src="assets/ReiboMark.png" alt="ReiboType" width="88">
</p>

<h1 align="center">ReiboType</h1>

ReiboType 是一款支持 Android、Windows、macOS 和浏览器的打字练习工具。你可以用熟悉的输入法练习简体中文、英语、日语和韩语，也可以跟着原文下方的提示练键位。

**[下载 Windows 安装版 v0.2.0](https://github.com/YuqiPlus/ReiboType/releases/download/v0.2.0/ReiboType-v0.2.0-windows-setup.exe)** · [Windows 便携版](https://github.com/YuqiPlus/ReiboType/releases/download/v0.2.0/ReiboType-v0.2.0-windows.zip) · [下载 macOS 版 v0.2.0（Apple 芯片）](https://github.com/YuqiPlus/ReiboType/releases/download/v0.2.0/ReiboType-v0.2.0-macos-arm64.zip) · [下载 Android 版 v0.2.0（APK）](https://github.com/YuqiPlus/ReiboType/releases/download/v0.2.0/ReiboType-v0.2.0-android.apk) · [发布说明](https://github.com/YuqiPlus/ReiboType/releases/tag/v0.2.0) · [素材导入模板](material-template.json)

Windows 用户双击下载的安装程序后按向导操作，安装完成后可从开始菜单启动。便携版解压 ZIP 后双击 `ReiboType.exe`。打开软件后，从左侧选择语言和素材即可开始练习。

## 练习方式

- **输入法跟打**。用系统当前的输入法连打、选字，确认上屏后核对正误。中文拼音提示随输入和退格更新。
- **键位练习**。跟着原文下方的键位逐个按键，也可以打开屏幕键盘查看下一键。
- **读音与译文**。日文汉字上方显示假名，韩文显示罗马字读音。素材包含译文时，会和对应句子一起显示。
- **素材库**。按语言、分类和内容浏览，支持整篇或分段练习。可导入 TXT 原文或 JSON 素材包，练习时查看速度和准确率。
- **在线素材库**。在素材页切换到「在线素材库」，从 GitHub 读取分类和标题，点开一篇后下载正文。已下载的练习可以离线打开，点「刷新目录」查看新内容。选择语言后进入「漫威」，可以按电影练习 38 部影片的简中、英语、日语或韩语素材。

在线素材页的「备用地址」可设置 GHProxy 的 HTTPS 前缀，默认使用 `https://gh-proxy.com/`。GitHub 直连失败时，程序会用该前缀重试公开素材请求。设置留空可以关闭备用地址。

## 本地数据

练习逻辑在本机运行。Windows 版将导入素材保存在 `%LOCALAPPDATA%\QiaoZi\articles.json`，屏幕键盘和分段练习偏好也保存在同一目录。在线素材功能读取 [GitHub 上的目录和练习](materials)，并将下载结果存到 `%LOCALAPPDATA%\QiaoZi\OnlineMaterials`。macOS 版使用应用专属的 WebKit 存储保存导入素材、在线缓存和偏好。应用不会上传本地素材、跟打内容或练习成绩。系统及第三方输入法的数据处理由各自的设置决定。

## Android 手机版

支持 Android 8.0 及以上版本，请保持 Android System WebView 或提供 WebView 的 Chrome 为较新版本。首次启动即可离线练习四种语言的内置素材。跟打时使用手机输入法，选字上屏后核对原文。切到键位练习后，可以用英文键盘输入提示的按键。点「导入素材」可从系统文件选择器打开 TXT 或 JSON。导入素材、已下载的在线练习和偏好保存在应用本地，清除应用数据会移除这些内容。

从源码构建需要 JDK 17 或更高版本、Android SDK Platform 37，以及 Node.js 22.18 及以上的 22.x 或 24.12 及以上版本。用 Android Studio 打开 [android/](android/)，或在仓库根目录运行以下命令。Gradle 会通过 npm 安装依赖，并将练习页面、词表和内置素材一起打包。

```sh
cd android
./gradlew assembleDebug
```

Windows 上使用 `gradlew.bat assembleDebug`。可安装的调试包在 `android/app/build/outputs/apk/debug/app-debug.apk`。连接已启用 USB 调试的手机后，在 `android/` 中运行 `./gradlew installDebug` 即可安装。

## macOS 版（Apple 芯片）

支持 M 系列芯片和 macOS 14 及以上版本。应用内置四种语言的日常练习和读音词表，可离线使用。

从源码构建需要 Xcode 命令行工具和 Node.js（22.18 及以上的 22.x，或 24.12 及以上版本）。在仓库根目录运行 `./macos/build.sh`，应用和 ZIP 会生成在 `macos/build/`。

## 从源码构建 Windows 版

在仓库根目录运行 `powershell -NoProfile -ExecutionPolicy RemoteSigned -File .\windows\Build.ps1`。脚本使用系统的 .NET Framework 编译器，在 `windows/` 生成 `ReiboType.exe`。共用的图标、词表和词表许可位于 `assets/`。

构建安装包时，在编译程序后用 `ISCC.exe .\windows\Installer.iss` 生成安装包，产物在 `windows/releases/`。若编译器的 `Languages` 目录没有 `ChineseSimplified.isl`，可下载对应的简体中文文件。[Inno Setup 编译器](https://jrsoftware.org/inno-setup/downloads) · [Inno Setup 6.7.4 简体中文语言文件](https://raw.githubusercontent.com/jrsoftware/issrc/is-6_7_4/Files/Languages/Unofficial/ChineseSimplified.isl)

## 网页版

Vue 版本在 `web/`。使用 [Node.js](https://nodejs.org/) 22.18 以上的 22.x 版本，或 24.12 及以上版本。从仓库根目录运行以下命令。

```sh
cd web
npm ci
npm run dev
```

`npm run build` 生成 `web/dist/`，可部署到 HTTPS 静态站点。用 `npm run preview` 可在本机检查构建和离线功能。网页版共用 `materials/` 目录格式和素材源。导入素材、下载缓存和偏好保存在当前浏览器，清除站点数据会清除本地副本。

## 许可与商业授权

ReiboType 的自有程序代码采用 [Sustainable Use License 1.0（SUL-1.0）](LICENSE)。

- **个人和公司内部使用免费**。个人可以免费练字，公司可以免费把 ReiboType 用于员工内部练习，也可以为自己的内部业务使用或修改程序。
- **对外商业分发需另行授权**。把 ReiboType 或基于它修改的版本作为收费软件出售，或将其代码集成到对外销售的产品中，须事先联系 [YuqiPlus](https://github.com/YuqiPlus) 获取单独的付费商业授权。
- **免费非商业分享**。可按协议免费分享原版或改版，须保留原版权和许可声明，分发改版时须注明修改。

中文拼音和日语假名词表沿用各自的第三方许可。[拼音词表许可](assets/Pinyin.LICENSE.txt) · [日语词表许可](assets/JapaneseReadings.LICENSE.txt)

安装版和便携版均附带日常练习和导入模板。分享自备练习文本时，请确认拥有相应的使用权限。
