# 在线素材库

客户端读取 `index.json` 显示目录，用户点选后读取对应的练习文件。练习支持分句与可选译文，正文格式沿用 [素材导入模板](../material-template.json)，每个在线文件的 `items` 有一篇练习。

添加文章时，在 `zh`、`en`、`ja` 或 `ko` 目录放一份 UTF-8 JSON。以 `en/morning-market.json` 为例，目录项的 `language` 填 `en`，`id` 填 `morning-market`，`title` 与 `category` 和文件中的内容一致。编号可用小写英文字母、数字和连字符。

目录项的 `sha256` 来自单篇 JSON 的文件内容。使用 LF 换行保存后，可以在 PowerShell 运行 `(Get-FileHash .\materials\en\morning-market.json).Hash.ToLowerInvariant()`。修改正文后同时更新目录中的校验值。客户端刷新目录后会在下次打开该篇时尝试取新版，已有的本地副本仍可离线使用。
