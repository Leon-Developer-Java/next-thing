# 下一件事

Windows 10 / 11 上的桌面提醒和快速记事本。用中文分号 `；` 分隔待办事项，桌面或任务栏只显示第一件。长文字按固定字号滚动，回到句首默认停留 60 秒。

[下载最新版 NextThing.exe](https://github.com/Leon-Developer-Java/next-thing/releases/latest/download/NextThing.exe) · [发布说明](https://github.com/Leon-Developer-Java/next-thing/releases/latest)

需要 .NET Framework 4.8 或更高版本。EXE 尚未签名，Windows 智能应用控制可能阻止启动。升级时请先保存提醒并从托盘退出旧版。若更换了程序路径，请在托盘菜单更新开机自启动项。

## 使用

- 左键单击托盘图标或任务栏左侧的提醒标签，打开快速记事。桌面悬浮提醒保持鼠标穿透。
- 在同一窗口按 Ctrl+1 切回记事，Ctrl+2 打开提醒设置。按 Ctrl+Enter 保存提醒。
- 在记事页按 Ctrl+Shift+V 把剪贴板文字追加为新段落，Ctrl+N 新建笔记，Ctrl+F 搜索全文。历史只显示标题和时间，默认以第一行非空文字为标题。
- 右键托盘图标可切换任务栏显示和开机自启动。

笔记自动保存为本地明文 Markdown，位于 `%LOCALAPPDATA%\NextThing\Notes`。提醒和界面设置保存在 `%LOCALAPPDATA%\NextThing\settings.xml`。详见[使用与构建](src/使用与构建.txt)。

## 构建

在 Windows 中运行 `src\build.cmd`，生成 `src\bin\NextThing.exe`。采用 [MIT 许可证](LICENSE)。
