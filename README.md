# War3 微软原生输入法修复

让经典版《魔兽争霸 III》的玩家直接在游戏聊天框里使用 Windows 自带的微软拼音，解决输入法显示“×”、只能打出英文字母的问题。

**[下载 War3IME.exe](https://github.com/chengnb/war3-microsoft-ime-fix/releases/latest/download/War3IME.exe)**　·　[版本说明](https://github.com/chengnb/war3-microsoft-ime-fix/releases/latest)

## 使用方法

退出游戏，把 `War3IME.exe` 移到游戏目录，和原来的 `War3.exe` 放在一起，双击 **`War3IME.exe`** 即可。请保留原来的 `War3.exe`。

在单机对局按回车，或点击局域网房间左下角的聊天框。选中微软拼音后输入 `nihao`，按空格或数字选词。如果显示“英 拼”，轻按 Shift 切到中文。

- 每次从启动器进入游戏。可以给它创建桌面快捷方式，启动器本身留在游戏目录。
- 双击默认使用窗口模式。可选参数 `--fullscreen` 使用游戏原有的全屏模式。
- 想停用修复时直接运行原来的 `War3.exe`。删除启动器即可卸载。

## 兼容性

启动器只查找与自身同目录的 `War3.exe`，并将该目录设为游戏工作目录。它不查注册表、不搜索其他安装位置，也不限定游戏文件版本。请只在可信的游戏目录里使用。

**能否修复取决于游戏启动后设置的进程访问规则。** 如果其他版本存在相同限制，启动器会应用相同修复。如果提示“未检测到已知的输入法限制”，游戏进程的权限会保持原样。

已在主菜单版本为 1.24.4.6387 的游戏中验证窗口模式下的单机与局域网房间聊天，覆盖候选词、中文上屏、Shift 中英文切换及重开聊天框。测试时保留了原有的微软拼音兼容设置。其他版本、全屏模式及第三方对战平台尚未逐一验证。

## 为什么以管理员身份运行游戏也可能无效？

以管理员身份运行会提升游戏自身的权限。Windows 文本服务能否查询游戏，还取决于游戏进程的访问控制列表。提升游戏权限不会自动给输入法增加查询权限。详见微软的 [UAC 工作原理](https://learn.microsoft.com/zh-cn/windows/security/application-security/application-control/user-account-control/how-it-works) 和 [进程访问权限](https://learn.microsoft.com/zh-cn/windows/win32/procthread/process-security-and-access-rights)。

实测版本启动时设置了一条访问规则，连查询游戏进程基本信息的请求也被拒绝。在独立的 32 位测试窗口中，禁止查询进程基本信息时，微软拼音也无法组词。恢复有限查询权限后，组词功能恢复。

启动器只处理自己启动的游戏进程。检测到已知限制时，它会为当前 Windows 登录会话添加 `PROCESS_QUERY_LIMITED_INFORMATION` 权限，回读确认后退出。**同一登录会话中的其他程序也能查询这次游戏进程的基本信息**。进程内存读写、终止进程等其他权限仍受原规则限制。游戏退出后，本次调整随之失效。

启动器不修改游戏文件和系统输入法设置，不注入 DLL，也不使用剪贴板或记录按键。

## 从源码构建

在安装了 .NET Framework 4.x 编译器的 Windows 上，打开项目目录，在 PowerShell 中运行 `.\build.ps1`。

[构建脚本](build.ps1) 先运行[自动化测试](tests/War3ImeTests.cs)，通过后编译[启动器源码](src/War3Ime.cs)，生成 `War3微软拼音.exe`。将它移到游戏目录即可使用。Release 中的同一个程序取名为 `War3IME.exe`。
