<p align="center">
  <img src="ReiboMark.png" alt="ReiboType" width="88">
</p>

<h1 align="center">ReiboType</h1>

ReiboType 是一款面向简体中文、英语、日语和韩语的 Windows 打字练习工具。你可以用熟悉的输入法练习整句，也可以跟着原文下方的提示练键位。

**[下载 Windows 便携版 v0.1.0](https://github.com/YuqiPlus/ReiboType/releases/download/v0.1.0/ReiboType-v0.1.0-windows.zip)** · [发布说明](https://github.com/YuqiPlus/ReiboType/releases/tag/v0.1.0) · [素材导入模板](material-template.json)

下载 ZIP，解压后双击 `ReiboType.exe`。从左侧选择语言和素材，就能开始练习。

## 练习方式

- **输入法跟打**。用 Windows 当前的输入法连打、选字，确认上屏后核对正误。中文拼音提示随输入和退格更新。
- **键位练习**。跟着原文下方的键位逐个按键，也可以打开屏幕键盘查看下一键。
- **读音与译文**。日文汉字上方显示假名，韩文显示罗马字读音。素材包含译文时，会和对应句子一起显示。
- **素材库**。按语言、分类和内容浏览，支持整篇或分段练习。可导入 TXT 原文或 JSON 素材包，练习时查看速度和准确率。

## 本地数据

当前版本的练习逻辑在本机运行。导入的素材保存在 `%LOCALAPPDATA%\QiaoZi\articles.json`，屏幕键盘和分段练习偏好也保存在同一目录。本次输入和成绩显示在练习界面。程序没有账户、云同步或遥测功能，系统及第三方输入法的数据处理由各自的设置决定。

## 从源码构建

在 Windows PowerShell 中运行 `.\Build.ps1`。脚本使用系统的 .NET Framework 编译器，在项目目录生成 `ReiboType.exe`。

## 许可与商业授权

ReiboType 的自有程序代码采用 [Sustainable Use License 1.0（SUL-1.0）](LICENSE)。

- **个人和公司内部使用免费**。个人可以免费练字，公司可以免费把 ReiboType 用于员工内部练习，也可以为自己的内部业务使用或修改程序。
- **对外商业分发需另行授权**。把 ReiboType 或基于它修改的版本作为收费软件出售，或将其代码集成到对外销售的产品中，须事先联系 [YuqiPlus](https://github.com/YuqiPlus) 获取单独的付费商业授权。
- **免费非商业分享**。可按协议免费分享原版或改版，须保留原版权和许可声明，分发改版时须注明修改。

中文拼音和日语假名词表沿用各自的第三方许可，详见 [拼音词表许可](Pinyin.LICENSE.txt) 和 [日语词表许可](JapaneseReadings.LICENSE.txt)。

便携版附带日常练习和导入模板。分享自备练习文本时，请确认拥有相应的使用权限。
