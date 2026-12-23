# War3 微软原生输入法修复

修复经典版《魔兽争霸 III》聊天框中微软拼音显示“×”、只能输入英文字母、没有中文候选词的问题。使用游戏原有的输入框和 Windows 自带的微软拼音。

**[下载启动器 War3IME.exe](https://github.com/chengnb/war3-microsoft-ime-fix/releases/latest/download/War3IME.exe)**　·　[版本说明与 SHA-256 校验文件](https://github.com/chengnb/war3-microsoft-ime-fix/releases/latest)

> **兼容性限制**　v1.0.0 仅支持下表中两份游戏文件的组合。即使版本号相同，文件的 SHA-256 不同也不会启动。下载前建议先核对文件。仓库不含游戏本体。

## 使用方法

1. 退出已运行的 War3。将下载的 `War3IME.exe` 放到 `War3.exe` 和 `Game.dll` 所在的游戏目录，保留原文件。
2. 双击 `War3IME.exe`。它默认以窗口模式启动游戏，应用修复后自动退出。以后每次想使用修复都从这个入口启动。
3. 在单机对局中按回车，或点击局域网房间左下角的信息输入框。按 Win + 空格选择微软拼音，若显示“英 拼”，轻按 Shift 切到“中 拼”。
4. 输入 `nihao`，看到候选词后按空格或数字选词。“你好”会直接出现在游戏输入框里。

直接运行原来的 `War3.exe` 即可停用修复。卸载时删除新增的启动器即可。

## 支持范围

| 文件 | 实测文件版本 | SHA-256 |
| --- | --- | --- |
| `War3.exe` | 1.27.0.52240 | `EA8F5192EFEDE23F84BC60140C2D4A0085EA68B86F430C1D60C354A555922DEF` |
| `Game.dll` | 1.24.4.6387 | `7FC80921CA832B08CC1629477A37D9AA986F9462D145FF610A8DE1D49838456B` |

在游戏目录打开 PowerShell，执行以下命令核对文件。前两项与上表比对，第三项与 Release 中的 `SHA256SUMS.txt` 比对。

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath '.\War3.exe', '.\Game.dll', '.\War3IME.exe' | Format-List Path, Hash
```

实测环境为 Windows 内部版本 26300.10251，游戏主菜单显示 1.24.4.6387。单机聊天和局域网房内聊天均通过候选词与中文上屏测试，另验证了 Shift 中英切换、数字选词和关闭后重新打开聊天框。

测试时保留了原有的微软拼音兼容设置（`EnableLegacyIME=1`）。尚未验证关闭该设置、全屏模式（`--fullscreen`）、其他游戏版本或第三方对战平台。启动器不接管已经运行的进程。

## 修复原理和权限范围

在实测版本中，游戏启动时设置了拒绝所有人访问该进程的规则。Windows 文本服务能选中微软拼音配置，但无法激活前台输入服务。独立的 32 位窗口在禁止进程信息查询时复现了这个现象，恢复有限查询后又能正常组词。

启动器校验游戏文件，使用自己创建的子进程句柄，在检测到与实测完全匹配的访问控制列表时，仅为本次 Windows 登录会话添加 `PROCESS_QUERY_LIMITED_INFORMATION` 权限。写入后会回读确认，遇到未知规则则保持原样。

**同一登录会话中的其他程序也能查询这次游戏进程的基本信息。** 读写进程内存、终止进程等权限仍受原规则限制。游戏退出后，这次进程的权限调整随之消失。

启动器不修改游戏文件或系统输入法设置，不注入 DLL，不使用剪贴板，也不记录按键。Windows 接口说明见 [文本服务激活标志](https://learn.microsoft.com/en-us/windows/win32/api/msctf/nf-msctf-itfthreadmgrex-getactiveflags) 和 [进程安全与访问权限](https://learn.microsoft.com/zh-cn/windows/win32/procthread/process-security-and-access-rights)。

## 从源码构建

在带有 .NET Framework 4.x 编译器的 Windows 系统上，进入仓库根目录，在 PowerShell 中执行以下命令。

```powershell
.\build.ps1
```

[构建脚本](build.ps1) 先运行 [14 项测试](tests/War3ImeTests.cs)，通过后编译[启动器源码](src/War3Ime.cs)，生成 `War3微软拼音.exe`。Release 使用英文文件名 `War3IME.exe`。测试只使用内存中的模拟权限数据，不启动游戏。自行编译的文件可能因编译时间和模块标识不同而具有不同的 SHA-256。
